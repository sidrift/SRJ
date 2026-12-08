using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using srj.Application.Interface.Services;
using srj.Application.Messaging;
using srj.Infrastructure.DbContext;
using srj.PrintAgent.Interface;
using srj.PrintAgent.Service;
using System.Text.Json;

namespace srj.PrintAgent.Worker;

public sealed class BackgroundWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<BackgroundWorker> _logger;
    private readonly IPrinterStatusService _printerStatusService;

    private static readonly TimeSpan RecoveryScanInterval =
        TimeSpan.FromSeconds(30);

    private static readonly TimeSpan ProcessingTimeout =
        TimeSpan.FromMinutes(5);

    private static readonly TimeSpan StatusInterval =
        TimeSpan.FromSeconds(15);

    private static readonly TimeSpan DeletionLease =
        TimeSpan.FromMinutes(5);

    private readonly SemaphoreSlim _scanLock = new(1, 1);

    private HubConnection? _connection;

    public BackgroundWorker(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<BackgroundWorker> logger,
        IPrinterStatusService printerStatusService)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
        _printerStatusService = printerStatusService;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        var lastRecoveryScan = DateTimeOffset.MinValue;
        var lastStatusReport = DateTimeOffset.MinValue;

        var hubUrl = _configuration["SignalR:HubUrl"];
        var apiKey = _configuration["PrintAgent:ApiKey"];

        if (string.IsNullOrWhiteSpace(hubUrl))
        {
            throw new InvalidOperationException(
                "SignalR:HubUrl configuration is missing.");
        }

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException(
                "PrintAgent:ApiKey configuration is missing.");
        }

        _connection = new HubConnectionBuilder()
            .WithUrl(hubUrl, options =>
            {
                options.Headers.Add(
                    "X-Print-Agent-Key",
                    apiKey);
            })
            .WithAutomaticReconnect()
            .Build();

        // Handle new print-job notifications.
        _connection.On<Guid>(
            "PrintJobAvailable",
            async printJobId =>
            {
                await ProcessJobAsync(
                    printJobId,
                    stoppingToken);
            });

        // Handle automatic SignalR reconnections.
        _connection.Reconnected += async _ =>
        {
            _logger.LogInformation(
                "Reconnected to PrintJobHub.");

            await ReportPrinterStatusAsync(stoppingToken);

            lastStatusReport = DateTimeOffset.UtcNow;

            await ScanPendingJobsAsync(stoppingToken);

            lastRecoveryScan = DateTimeOffset.UtcNow;
        };

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var now = DateTimeOffset.UtcNow;

                // Run recovery scans every 30 seconds.
                // Barcode deletion scanning does not depend on SignalR.
                if (now - lastRecoveryScan >= RecoveryScanInterval)
                {
                    await ScanPendingJobsAsync(stoppingToken);

                    await ScanPendingBarcodeDeletionsAsync(
                        stoppingToken);

                    lastRecoveryScan = DateTimeOffset.UtcNow;
                }

                // Establish SignalR connection.
                if (_connection.State == HubConnectionState.Disconnected)
                {
                    await _connection.StartAsync(stoppingToken);

                    _logger.LogInformation(
                        "Connected to PrintJobHub.");

                    await ReportPrinterStatusAsync(stoppingToken);

                    lastStatusReport = DateTimeOffset.UtcNow;

                    // Recover print jobs immediately after connecting.
                    await ScanPendingJobsAsync(stoppingToken);
                }

                if (_connection.State == HubConnectionState.Connected)
                {
                    now = DateTimeOffset.UtcNow;

                    // Report printer status every 15 seconds.
                    if (now - lastStatusReport >= StatusInterval)
                    {
                        await ReportPrinterStatusAsync(stoppingToken);

                        lastStatusReport = DateTimeOffset.UtcNow;
                    }
                }

                await Task.Delay(
                    TimeSpan.FromSeconds(5),
                    stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "PrintAgent background worker error. Retrying...");

                await Task.Delay(
                    TimeSpan.FromSeconds(5),
                    stoppingToken);
            }
        }
    }

    private async Task ReportPrinterStatusAsync(
        CancellationToken cancellationToken)
    {
        if (_connection?.State != HubConnectionState.Connected)
            return;

        var result = await _printerStatusService.CheckAsync(
            cancellationToken);

        await _connection.InvokeAsync(
            "ReportPrinterStatus",
            result.PrinterName,
            result.IsReady,
            result.Status,
            result.Details,
            result.RawStatus,
            cancellationToken);

        _logger.LogInformation(
            "Printer status reported. Ready: {IsReady}, Status: {Status}",
            result.IsReady,
            result.Status);
    }

    private async Task ProcessJobAsync(
        Guid printJobId,
        CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();

            var processor = scope.ServiceProvider
                .GetRequiredService<PrintJobProcessor>();

            await processor.ProcessAsync(
                printJobId,
                cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to process print job {JobId}",
                printJobId);
        }
    }

    private async Task ScanPendingJobsAsync(
        CancellationToken cancellationToken)
    {
        if (_connection?.State != HubConnectionState.Connected)
            return;

        // Prevent overlapping recovery scans.
        if (!await _scanLock.WaitAsync(0, cancellationToken))
            return;

        try
        {
            using var scope = _scopeFactory.CreateScope();

            var db = scope.ServiceProvider
                .GetRequiredService<JewelryDbContext>();

            var now = DateTime.UtcNow;
            var staleBefore = now - ProcessingTimeout;

            var pendingJobIds = await db.PrintJobs
                .AsNoTracking()
                .Where(x =>
                    x.Status == "Pending" ||

                    (x.Status == "Failed" &&
                     x.RetryCount < 3 &&
                     (x.NextAttemptAt == null ||
                      x.NextAttemptAt <= now)) ||

                    (x.Status == "Processing" &&
                     x.RetryCount < 3 &&
                     x.StartedAt != null &&
                     x.StartedAt <= staleBefore)
                )
                .OrderBy(x => x.CreatedAt)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);

            if (pendingJobIds.Count == 0)
                return;

            _logger.LogInformation(
                "Recovery scan found {Count} eligible print jobs.",
                pendingJobIds.Count);

            foreach (var printJobId in pendingJobIds)
            {
                cancellationToken.ThrowIfCancellationRequested();

                await ProcessJobAsync(
                    printJobId,
                    cancellationToken);
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to scan pending print jobs.");
        }
        finally
        {
            _scanLock.Release();
        }
    }

    private async Task ScanPendingBarcodeDeletionsAsync(
        CancellationToken cancellationToken)
    {
        // Use the same lock as the print-job recovery scan.
        if (!await _scanLock.WaitAsync(0, cancellationToken))
            return;

        try
        {
            using var scope = _scopeFactory.CreateScope();

            var db = scope.ServiceProvider
                .GetRequiredService<JewelryDbContext>();

            var fileStorage = scope.ServiceProvider
                .GetRequiredService<IFileStorageService>();

            var now = DateTime.UtcNow;

            var messages = await db.OutboxMessages
                .Where(x =>
                    x.Type == nameof(BarcodeDeleteRequested) &&
                    x.ProcessedAt == null &&
                    (x.NextAttemptAt == null ||
                     x.NextAttemptAt <= now))
                .OrderBy(x => x.CreatedAt)
                .Take(20)
                .ToListAsync(cancellationToken);

            if (messages.Count == 0)
                return;

            _logger.LogInformation(
                "Found {Count} pending barcode deletion requests.",
                messages.Count);

            foreach (var message in messages)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var request =
                        JsonSerializer.Deserialize<BarcodeDeleteRequested>(
                            message.Payload);

                    if (request == null ||
                        string.IsNullOrWhiteSpace(request.BlobPath))
                    {
                        throw new InvalidOperationException(
                            "Invalid BarcodeDeleteRequested payload.");
                    }

                    // Lease the message before attempting deletion.
                    message.NextAttemptAt =
                        DateTime.UtcNow.Add(DeletionLease);

                    await db.SaveChangesAsync(cancellationToken);

                    // Delete the Azure Blob.
                    await fileStorage.DeleteAsync(request.BlobPath);

                    // Mark as processed only after successful deletion.
                    message.ProcessedAt = DateTime.UtcNow;
                    message.ErrorMessage = null;
                    message.NextAttemptAt = null;

                    await db.SaveChangesAsync(cancellationToken);

                    _logger.LogInformation(
                        "Successfully deleted barcode blob {BlobPath}. Message: {MessageId}",
                        request.BlobPath,
                        message.Id);
                }
                catch (OperationCanceledException)
                    when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    message.RetryCount++;
                    message.ErrorMessage = ex.Message;

                    var retrySeconds = Math.Min(
                        300,
                        Math.Pow(2, Math.Min(message.RetryCount, 8)));

                    message.NextAttemptAt =
                        DateTime.UtcNow.AddSeconds(retrySeconds);

                    await db.SaveChangesAsync(cancellationToken);

                    _logger.LogError(
                        ex,
                        "Failed to delete barcode for message {MessageId}. Retry count: {RetryCount}",
                        message.Id,
                        message.RetryCount);
                }
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to scan pending barcode deletion requests.");
        }
        finally
        {
            _scanLock.Release();
        }
    }

    public override async Task StopAsync(
        CancellationToken cancellationToken)
    {
        if (_connection != null)
        {
            await _connection.DisposeAsync();
        }

        await base.StopAsync(cancellationToken);
    }
}
