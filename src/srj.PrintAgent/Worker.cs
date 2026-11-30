using Microsoft.AspNetCore.SignalR.Client;

namespace srj.PrintAgent;

public sealed class Worker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<Worker> _logger;

    private HubConnection? _connection;

    public Worker(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<Worker> logger
    )
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hubUrl = _configuration["SignalR:HubUrl"];

        _connection = new HubConnectionBuilder().WithUrl(hubUrl!).WithAutomaticReconnect().Build();

        _connection.On<Guid>(
            "PrintJobAvailable",
            async printJobId =>
            {
                await ProcessJobAsync(printJobId, stoppingToken);
            }
        );

        _connection.Reconnected += async _ =>
        {
            _logger.LogInformation("Reconnected to SignalR.");

            await ScanPendingJobsAsync(stoppingToken);
        };

        while (!stoppingToken.IsCancellationRequested)
            try
            {
                if (_connection.State == HubConnectionState.Disconnected)
                {
                    await _connection.StartAsync(stoppingToken);

                    _logger.LogInformation("Connected to PrintJobHub.");

                    // Recover jobs missed while disconnected.
                    await ScanPendingJobsAsync(stoppingToken);
                }

                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "SignalR connection failed. Retrying...");

                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
    }

    private async Task ProcessJobAsync(Guid printJobId, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();

            var processor = scope.ServiceProvider.GetRequiredService<PrintJobProcessor>();

            await processor.ProcessAsync(printJobId, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to process print job {JobId}", printJobId);
        }
    }

    private async Task ScanPendingJobsAsync(CancellationToken cancellationToken)
    {
        // Reuse your existing ScanPendingJobsAsync
        // implementation from the RabbitMQ Worker.
        // Query Pending PrintJob IDs and process them.
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_connection != null)
            await _connection.DisposeAsync();

        await base.StopAsync(cancellationToken);
    }
}