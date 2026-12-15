using srj.Application.Interface.Repository;
using srj.Application.Interface.Services;
using srj.Domain.Models;

namespace srj.Application.Services;

public class PrinterSettingsService : IPrinterSettingsService
{
    private readonly IPrinterSettingsRepository _printerSettingsRepository;

    public PrinterSettingsService(IPrinterSettingsRepository printerSettingsRepository)
    {
        _printerSettingsRepository = printerSettingsRepository;
    }

    public async Task<PrinterSettings?> GetSettingsAsync()
    {
        return await _printerSettingsRepository.GetAsync();
    }

    public async Task<PrinterSettings?> UpdateSettingsAsync(bool isEnabled)
    {
        return await _printerSettingsRepository.UpdateAsync(isEnabled);
    }
}