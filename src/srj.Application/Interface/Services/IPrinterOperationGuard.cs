namespace srj.Application.Interface.Services;

public interface IPrinterOperationGuard
{
    Task<string?> GetUnavailableReasonAsync();
}
