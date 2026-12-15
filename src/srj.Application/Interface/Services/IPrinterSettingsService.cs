using srj.Domain.Models;

namespace srj.Application.Interface.Services;

public interface IPrinterSettingsService
{
    Task<PrinterSettings?> GetSettingsAsync();

    Task<PrinterSettings?> UpdateSettingsAsync(bool isEnabled);
}