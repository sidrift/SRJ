using srj.Application.Interface.Repository;
using srj.Application.Interface.Services;

namespace srj.Application.Services;

public class PrinterOperationGuard : IPrinterOperationGuard
{
    private readonly IPrinterSettingsRepository _printerSettingsRepository;
    private readonly IPrinterAvailabilityService _printerAvailabilityService;

    public PrinterOperationGuard(
        IPrinterSettingsRepository printerSettingsRepository,
        IPrinterAvailabilityService printerAvailabilityService)
    {
        _printerSettingsRepository = printerSettingsRepository;
        _printerAvailabilityService = printerAvailabilityService;
    }

    public async Task<string?> GetUnavailableReasonAsync()
    {
        var settings = await _printerSettingsRepository.GetAsync();

        if (settings == null)
        {
            return "Printer settings are not configured.";
        }

        if (!settings.IsEnabled)
        {
            return "Printer functionality is disabled. Enable the printer from Printer Management.";
        }

        return _printerAvailabilityService.GetUnavailableReason();
    }
}