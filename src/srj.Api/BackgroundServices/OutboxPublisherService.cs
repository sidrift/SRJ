using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using srj.Application.Messaging;
using srj.Domain.Models;
using srj.Infrastructure.DbContext;
using System.Text.Json;
using TheSRJProject.Hubs;

namespace TheSRJProject.BackgroundServices;

public sealed class OutboxPublisherService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OutboxPublisherService> _logger;
    private readonly OutboxNotifier _notifier;
    private readonly IHubContext<PrintJobHub> _hubContext;

    public OutboxPublisherService(
        IServiceScopeFactory scopeFactory,
        IHubContext<PrintJobHub> hubContext,
        OutboxNotifier notifier,
        ILogger<OutboxPublisherService> logger
    )
    {
        _scopeFactory = scopeFactory;
        _hubContext = hubContext;
        _notifier = notifier;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Outbox Publisher started.");

        while (!stoppingToken.IsCancellationRequested)
            try
            {
                // Process pending messages on startup or after notification.
                await PublishPendingMessagesAsync(stoppingToken);

                // Find the next scheduled retry.
                var nextRetryAt = await GetNextRetryAtAsync(stoppingToken);

                // Wait for notification or scheduled retry.
                await WaitForNotificationOrRetryAsync(nextRetryAt, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Outbox Publisher encountered an error.");

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }

        _logger.LogInformation("Outbox Publisher stopped.");
    }

    private async Task PublishPendingMessagesAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<JewelryDbContext>();

        while (!cancellationToken.IsCancellationRequested)
        {
            var now = DateTime.UtcNow;

            var messages = await db.OutboxMessages
    .Where(x =>
        x.Type == nameof(PrintJobRequested) &&
        x.ProcessedAt == null &&
        (x.NextAttemptAt == null || x.NextAttemptAt <= now))
    .OrderBy(x => x.CreatedAt)
    .Take(20)
    .ToListAsync(cancellationToken);


            if (messages.Count == 0)
                return;

            foreach (var message in messages)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    await PublishMessageAsync(message, cancellationToken);

                    // Mark notification as dispatched.
                    message.ProcessedAt = DateTime.UtcNow;
                    message.ErrorMessage = null;
                    message.NextAttemptAt = null;

                    _logger.LogInformation("Dispatched outbox message {MessageId}", message.Id);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    message.RetryCount++;
                    message.ErrorMessage = ex.Message;

                    message.NextAttemptAt = DateTime.UtcNow.Add(GetRetryDelay(message.RetryCount));

                    _logger.LogError(
                        ex,
                        "Failed to dispatch outbox message {MessageId}. "
                            + "Retry count: {RetryCount}. Next retry: {NextAttemptAt}",
                        message.Id,
                        message.RetryCount,
                        message.NextAttemptAt
                    );
                }

                // Persist successful dispatch or retry schedule.
                await db.SaveChangesAsync(cancellationToken);
            }
        }
    }

    private async Task PublishMessageAsync(
        OutboxMessage message,
        CancellationToken cancellationToken
    )
    {
        if (message.Type != nameof(PrintJobRequested))
            throw new InvalidOperationException($"Unsupported outbox message type: {message.Type}");

        var request = JsonSerializer.Deserialize<PrintJobRequested>(message.Payload);

        if (request is null || request.PrintJobId == Guid.Empty)
            throw new InvalidOperationException("Invalid PrintJobRequested payload.");

        // Send the PrintJob ID to the connected PrintAgent.
        await _hubContext
            .Clients.Group(PrintJobHub.AgentGroup)
            .SendAsync("PrintJobAvailable", request.PrintJobId, cancellationToken);

        _logger.LogInformation(
            "Sent PrintJobAvailable notification for job {PrintJobId}",
            request.PrintJobId
        );
    }

    private async Task<DateTime?> GetNextRetryAtAsync(
     CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<JewelryDbContext>();

        return await db.OutboxMessages
            .Where(x =>
                x.Type == nameof(PrintJobRequested) &&
                x.ProcessedAt == null &&
                x.NextAttemptAt != null)
            .MinAsync(x => (DateTime?)x.NextAttemptAt, cancellationToken);
    }

    private async Task WaitForNotificationOrRetryAsync(
        DateTime? nextRetryAt,
        CancellationToken stoppingToken
    )
    {
        if (nextRetryAt == null)
        {
            await _notifier.Reader.ReadAsync(stoppingToken);
            return;
        }

        var delay = nextRetryAt.Value - DateTime.UtcNow;

        if (delay <= TimeSpan.Zero)
            return;

        using var waitCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);

        var notificationTask = _notifier.Reader.ReadAsync(waitCts.Token).AsTask();

        var retryTask = Task.Delay(delay, waitCts.Token);

        var completedTask = await Task.WhenAny(notificationTask, retryTask);

        waitCts.Cancel();

        if (completedTask == notificationTask)
        {
            await notificationTask;

            _logger.LogDebug("Outbox publisher received a notification.");
        }
        else
        {
            await retryTask;

            _logger.LogInformation("Scheduled outbox retry time reached.");
        }
    }

    private static TimeSpan GetRetryDelay(int retryCount)
    {
        var seconds = Math.Min(300, Math.Pow(2, Math.Min(retryCount, 8)));

        return TimeSpan.FromSeconds(seconds);
    }
}