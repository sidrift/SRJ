
using srj.Application.Interface.Services;

namespace TheSRJProject.Services;

public sealed class PrintAgentStatusStore : IPrinterAvailabilityService
{
    private static readonly TimeSpan HeartbeatTimeout = TimeSpan.FromSeconds(45);

    private readonly object _lock = new();

    private bool _isConnected;
    private bool _isReady;
    private string _printerName = "ZDesigner GC420t";
    private string _status = "Disconnected";
    private string? _details = "PrintAgent is not connected.";
    private uint _rawStatus;
    private DateTimeOffset? _lastHeartbeat;

    public void MarkConnected()
    {
        lock (_lock)
        {
            _isConnected = true;
            _isReady = false;
            _status = "Checking";
            _details = "Waiting for the first printer status report.";
            _lastHeartbeat = null;
        }
    }

    public void MarkDisconnected()
    {
        lock (_lock)
        {
            _isConnected = false;
            _isReady = false;
            _status = "Disconnected";
            _details = "PrintAgent disconnected.";
        }
    }

    public void UpdatePrinterStatus(
        string printerName,
        bool isReady,
        string status,
        string? details,
        uint rawStatus)
    {
        lock (_lock)
        {
            _isConnected = true;
            _printerName = printerName;
            _isReady = isReady;
            _status = status;
            _details = details;
            _rawStatus = rawStatus;
            _lastHeartbeat = DateTimeOffset.UtcNow;
        }
    }

    public PrintAgentStatusSnapshot GetStatus()
    {
        lock (_lock)
        {
            var heartbeatFresh =
                _lastHeartbeat.HasValue &&
                DateTimeOffset.UtcNow - _lastHeartbeat.Value
                    <= HeartbeatTimeout;

            var isAvailable =
                _isConnected &&
                heartbeatFresh &&
                _isReady;

            var status = _status;
            var details = _details;

            if (!_isConnected)
            {
                status = "Disconnected";
                details = "PrintAgent is not connected.";
            }
            else if (!heartbeatFresh)
            {
                status = "Heartbeat Expired";
                details = "PrintAgent has not reported its status within 45 seconds.";
            }

            return new PrintAgentStatusSnapshot
            {
                IsConnected = _isConnected && heartbeatFresh,
                IsReady = isAvailable,
                PrinterName = _printerName,
                Status = status,
                Details = details,
                RawStatus = _rawStatus,
                LastHeartbeat = _lastHeartbeat
            };
        }
    }

    public string? GetUnavailableReason()
    {
        var status = GetStatus();

        if (status.IsReady)
            return null;

        if (!string.IsNullOrWhiteSpace(status.Details))
            return $"{status.Status}: {status.Details}";

        return $"Printer is unavailable. Current status: {status.Status}.";
    }
}

public sealed class PrintAgentStatusSnapshot
{
    public bool IsConnected { get; init; }
    public bool IsReady { get; init; }
    public string PrinterName { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string? Details { get; init; }
    public uint RawStatus { get; init; }
    public DateTimeOffset? LastHeartbeat { get; init; }
}
