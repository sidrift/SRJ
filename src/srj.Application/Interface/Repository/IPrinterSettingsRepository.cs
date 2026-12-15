using srj.Domain.Models;

namespace srj.Application.Interface.Repository;

public interface IPrinterSettingsRepository
{
    Task<PrinterSettings?> GetAsync();

    Task<PrinterSettings?> UpdateAsync(bool isEnabled);
}