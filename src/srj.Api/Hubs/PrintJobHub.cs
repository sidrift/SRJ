
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using System.Security.Cryptography;
using System.Text;
using TheSRJProject.Services;

namespace TheSRJProject.Hubs;

[AllowAnonymous]
public class PrintJobHub : Hub
{
    public const string AgentGroup = "PrintAgents";

    private const string AgentKeyHeader = "X-Print-Agent-Key";

    private readonly IConfiguration _configuration;
    private readonly PrintAgentStatusStore _statusStore;
    private readonly ILogger<PrintJobHub> _logger;

    public PrintJobHub(
        IConfiguration configuration,
        PrintAgentStatusStore statusStore,
        ILogger<PrintJobHub> logger)
    {
        _configuration = configuration;
        _statusStore = statusStore;
        _logger = logger;
    }

    public override async Task OnConnectedAsync()
    {
        var configuredKey = _configuration["PrintAgent:ApiKey"];

        var suppliedKey = Context
            .GetHttpContext()?
            .Request.Headers[AgentKeyHeader]
            .ToString();

        if (string.IsNullOrWhiteSpace(configuredKey) ||
            string.IsNullOrWhiteSpace(suppliedKey) ||
            !KeysMatch(configuredKey, suppliedKey))
        {
            _logger.LogWarning(
                "Rejected unauthorised PrintJobHub connection: {ConnectionId}",
                Context.ConnectionId
            );

            Context.Abort();
            return;
        }

        Context.Items["IsPrintAgent"] = true;

        await Groups.AddToGroupAsync(
            Context.ConnectionId,
            AgentGroup
        );

        _statusStore.MarkConnected();

        _logger.LogInformation(
            "PrintAgent connected: {ConnectionId}",
            Context.ConnectionId
        );

        await base.OnConnectedAsync();
    }

    public Task ReportPrinterStatus(
        string printerName,
        bool isReady,
        string status,
        string? details,
        uint rawStatus)
    {
        if (!Context.Items.ContainsKey("IsPrintAgent"))
        {
            throw new HubException("Unauthorised connection.");
        }

        _statusStore.UpdatePrinterStatus(
            printerName,
            isReady,
            status,
            details,
            rawStatus
        );

        _logger.LogInformation(
            "Printer status received. Ready: {IsReady}, Status: {Status}",
            isReady,
            status
        );

        return Task.CompletedTask;
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (Context.Items.ContainsKey("IsPrintAgent"))
        {
            await Groups.RemoveFromGroupAsync(
                Context.ConnectionId,
                AgentGroup
            );

            _statusStore.MarkDisconnected();

            _logger.LogWarning(
                exception,
                "PrintAgent disconnected: {ConnectionId}",
                Context.ConnectionId
            );
        }

        await base.OnDisconnectedAsync(exception);
    }

    private static bool KeysMatch(string expected, string supplied)
    {
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var suppliedBytes = Encoding.UTF8.GetBytes(supplied);

        return CryptographicOperations.FixedTimeEquals(
            expectedBytes,
            suppliedBytes
        );
    }
}
