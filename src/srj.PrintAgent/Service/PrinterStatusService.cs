
using srj.PrintAgent.Interface;
using srj.PrintAgent.Model;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace srj.PrintAgent.Service;

public sealed class PrinterStatusService : IPrinterStatusService
{
    private const string DefaultPrinterName = "ZDesigner GC420t";
    private const string ZebraUsbInstancePrefix = @"USB\VID_0A5F&PID_00D3";
    private static readonly TimeSpan UsbDetectionTimeout = TimeSpan.FromSeconds(5);

    private readonly IConfiguration _configuration;
    private readonly ILogger<PrinterStatusService> _logger;

    public PrinterStatusService(
        IConfiguration configuration,
        ILogger<PrinterStatusService> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<PrinterStatusResult> CheckAsync(
        CancellationToken cancellationToken = default)
    {
        var printerName =
            _configuration["Printer:PrinterName"]
            ?? DefaultPrinterName;

        if (!OperatingSystem.IsWindows())
        {
            return CreateUnavailableResult(
                printerName,
                "Unsupported",
                "Printer monitoring is supported only on Windows."
            );
        }

        try
        {
            // 1. Check physical Zebra USB connection.
            var usbConnected = await IsZebraUsbConnectedAsync(
                cancellationToken
            );

            if (!usbConnected)
            {
                return CreateUnavailableResult(
                    printerName,
                    "USB Disconnected",
                    "The Zebra GC420t USB device was not detected."
                );
            }

            // 2. Check Windows printer queue.
            return CheckPrinterQueue(printerName);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to check printer availability."
            );

            return CreateUnavailableResult(
                printerName,
                "Check Failed",
                ex.Message
            );
        }
    }

    private async Task<bool> IsZebraUsbConnectedAsync(
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        startInfo.ArgumentList.Add("-Command");

        startInfo.ArgumentList.Add(
            "Get-PnpDevice -PresentOnly | " +
            $"Where-Object {{ $_.InstanceId -like '{ZebraUsbInstancePrefix}*' }} | " +
            "Select-Object -First 1 -ExpandProperty Status"
        );

        using var process = new Process
        {
            StartInfo = startInfo
        };

        using var timeout = CancellationTokenSource
            .CreateLinkedTokenSource(cancellationToken);

        timeout.CancelAfter(UsbDetectionTimeout);

        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException(
                    "Could not start PowerShell for USB detection."
                );
            }

            // Start reading both streams immediately to avoid deadlocks.
            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();

            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                TryKillProcess(process);

                if (cancellationToken.IsCancellationRequested)
                    throw;

                throw new TimeoutException(
                    "Zebra USB detection exceeded five seconds."
                );
            }

            var output = await outputTask;
            var error = await errorTask;

            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    $"USB detection failed: {error}"
                );
            }

            var deviceStatus = output.Trim();

            _logger.LogInformation(
                "Zebra USB device detection result: {Status}",
                string.IsNullOrWhiteSpace(deviceStatus)
                    ? "Not detected"
                    : deviceStatus
            );

            return deviceStatus.Equals(
                "OK",
                StringComparison.OrdinalIgnoreCase
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Zebra USB device detection failed."
            );

            throw;
        }
    }

    private static void TryKillProcess(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }

    private PrinterStatusResult CheckPrinterQueue(string printerName)
    {
        if (!OpenPrinter(
                printerName,
                out var printerHandle,
                IntPtr.Zero))
        {
            var error = Marshal.GetLastWin32Error();

            return CreateUnavailableResult(
                printerName,
                "Unavailable",
                new Win32Exception(error).Message
            );
        }

        try
        {
            GetPrinter(
                printerHandle,
                2,
                IntPtr.Zero,
                0,
                out var requiredSize
            );

            if (requiredSize == 0)
            {
                var error = Marshal.GetLastWin32Error();

                return CreateUnavailableResult(
                    printerName,
                    "Error",
                    new Win32Exception(error).Message
                );
            }

            var buffer = Marshal.AllocHGlobal((int)requiredSize);

            try
            {
                if (!GetPrinter(
                        printerHandle,
                        2,
                        buffer,
                        requiredSize,
                        out _))
                {
                    var error = Marshal.GetLastWin32Error();

                    return CreateUnavailableResult(
                        printerName,
                        "Error",
                        new Win32Exception(error).Message
                    );
                }

                var info = Marshal.PtrToStructure<PrinterInfo2>(
                    buffer
                );

                var status = (PrinterFlags)info.Status;
                var issues = GetPrinterIssues(status);
                var ready = issues.Count == 0;

                return new PrinterStatusResult
                {
                    PrinterName =
                        Marshal.PtrToStringUni(info.pPrinterName)
                        ?? printerName,

                    IsReady = ready,

                    Status = ready ? "Ready" : "Error",

                    Details = ready
                        ? "USB device and Windows printer queue are available."
                        : string.Join(", ", issues),

                    RawStatus = info.Status
                };
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            ClosePrinter(printerHandle);
        }
    }

    private static PrinterStatusResult CreateUnavailableResult(
        string printerName,
        string status,
        string details)
    {
        return new PrinterStatusResult
        {
            PrinterName = printerName,
            IsReady = false,
            Status = status,
            Details = details
        };
    }

    private static List<string> GetPrinterIssues(PrinterFlags status)
    {
        var issues = new List<string>();

        if (status.HasFlag(PrinterFlags.Paused))
            issues.Add("Printer is paused");

        if (status.HasFlag(PrinterFlags.Error))
            issues.Add("Printer error");

        if (status.HasFlag(PrinterFlags.PendingDeletion))
            issues.Add("Printer is pending deletion");

        if (status.HasFlag(PrinterFlags.PaperJam))
            issues.Add("Paper jam");

        if (status.HasFlag(PrinterFlags.PaperOut))
            issues.Add("Paper out");

        if (status.HasFlag(PrinterFlags.ManualFeed))
            issues.Add("Manual feed required");

        if (status.HasFlag(PrinterFlags.PaperProblem))
            issues.Add("Paper problem");

        if (status.HasFlag(PrinterFlags.Offline))
            issues.Add("Printer is offline");

        if (status.HasFlag(PrinterFlags.OutputBinFull))
            issues.Add("Output bin is full");

        if (status.HasFlag(PrinterFlags.NotAvailable))
            issues.Add("Printer is not available");

        if (status.HasFlag(PrinterFlags.UserIntervention))
            issues.Add("User intervention required");

        if (status.HasFlag(PrinterFlags.OutOfMemory))
            issues.Add("Printer out of memory");

        if (status.HasFlag(PrinterFlags.DoorOpen))
            issues.Add("Printer door is open");

        if (status.HasFlag(PrinterFlags.ServerUnknown))
            issues.Add("Printer server unknown");

        return issues;
    }

    [Flags]
    private enum PrinterFlags : uint
    {
        Paused = 0x00000001,
        Error = 0x00000002,
        PendingDeletion = 0x00000004,
        PaperJam = 0x00000008,
        PaperOut = 0x00000010,
        ManualFeed = 0x00000020,
        PaperProblem = 0x00000040,
        Offline = 0x00000080,
        OutputBinFull = 0x00000800,
        NotAvailable = 0x00001000,
        UserIntervention = 0x00100000,
        OutOfMemory = 0x00200000,
        DoorOpen = 0x00400000,
        ServerUnknown = 0x00800000
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PrinterInfo2
    {
        public IntPtr pServerName;
        public IntPtr pPrinterName;
        public IntPtr pShareName;
        public IntPtr pPortName;
        public IntPtr pDriverName;
        public IntPtr pComment;
        public IntPtr pLocation;
        public IntPtr pDevMode;
        public IntPtr pSepFile;
        public IntPtr pPrintProcessor;
        public IntPtr pDatatype;
        public IntPtr pParameters;
        public IntPtr pSecurityDescriptor;

        public uint Attributes;
        public uint Priority;
        public uint DefaultPriority;
        public uint StartTime;
        public uint UntilTime;
        public uint Status;
        public uint cJobs;
        public uint AveragePPM;
    }

    [DllImport(
        "winspool.drv",
        SetLastError = true,
        CharSet = CharSet.Unicode)]
    private static extern bool OpenPrinter(
        string printerName,
        out IntPtr printerHandle,
        IntPtr defaults);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool ClosePrinter(IntPtr printerHandle);

    [DllImport(
        "winspool.drv",
        SetLastError = true,
        CharSet = CharSet.Unicode)]
    private static extern bool GetPrinter(
        IntPtr printerHandle,
        uint level,
        IntPtr printer,
        uint bufferSize,
        out uint needed);
}
