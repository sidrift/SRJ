
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using srj.Infrastructure.DbContext;
using srj.PrintAgent.Interface;
using srj.PrintAgent.Service;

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
                // Establish SignalR connection.
                if (_connection.State == HubConnectionState.Disconnected)
                {
                    await _connection.StartAsync(stoppingToken);

                    _logger.LogInformation(
                        "Connected to PrintJobHub.");

                    await ReportPrinterStatusAsync(stoppingToken);

                    lastStatusReport = DateTimeOffset.UtcNow;

                    // Recover jobs immediately after connecting.
                    await ScanPendingJobsAsync(stoppingToken);

                    lastRecoveryScan = DateTimeOffset.UtcNow;
                }

                if (_connection.State == HubConnectionState.Connected)
                {
                    var now = DateTimeOffset.UtcNow;

                    // Report printer status every 15 seconds.
                    if (now - lastStatusReport >= StatusInterval)
                    {
                        await ReportPrinterStatusAsync(stoppingToken);

                        lastStatusReport = DateTimeOffset.UtcNow;
                    }

                    // Recover pending jobs every 30 seconds.
                    if (DateTimeOffset.UtcNow - lastRecoveryScan >= RecoveryScanInterval)
                    {
                        await ScanPendingJobsAsync(stoppingToken);

                        lastRecoveryScan = DateTimeOffset.UtcNow;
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
                    // New jobs.
                    x.Status == "Pending" ||

                    // Failed jobs whose retry time has arrived.
                    (x.Status == "Failed" &&
                     x.RetryCount < 3 &&
                     (x.NextAttemptAt == null ||
                      x.NextAttemptAt <= now)) ||

                    // Jobs abandoned by a disconnected/crashed agent.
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
