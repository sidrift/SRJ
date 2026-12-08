using srj.PrintAgent.Model;

namespace srj.PrintAgent.Interface
{
    public interface IPrinterStatusService
    {
        Task<PrinterStatusResult> CheckAsync(CancellationToken cancellationToken = default);
    }
}
