using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using srj.Application.Interface.Services;

namespace TheSRJProject.Controller.Printer;

[ApiController]
[Route("api/printer/settings")]
[Authorize]
public class PrinterSettingsController : ControllerBase
{
    private readonly IPrinterSettingsService _printerSettingsService;

    public PrinterSettingsController(IPrinterSettingsService printerSettingsService)
    {
        _printerSettingsService = printerSettingsService;
    }

    [HttpGet]
    public async Task<IActionResult> GetSettings()
    {
        var settings = await _printerSettingsService.GetSettingsAsync();

        if (settings == null)
        {
            return NotFound(new { message = "Printer settings not found." });
        }

        return Ok(new
        {
            isEnabled = settings.IsEnabled,
            updatedAt = settings.UpdatedAt
        });
    }

    [HttpPut]
    public async Task<IActionResult> UpdateSettings([FromBody] UpdatePrinterSettingsRequest request)
    {
        var settings = await _printerSettingsService.UpdateSettingsAsync(request.IsEnabled);

        if (settings == null)
        {
            return NotFound(new
            {
                message = "Printer settings not found."
            });
        }

        return Ok(new
        {
            isEnabled = settings.IsEnabled,
            updatedAt = settings.UpdatedAt,
            message = settings.IsEnabled
                ? "Printer functionality enabled successfully."
                : "Printer functionality disabled successfully."
        });
    }
}

public class UpdatePrinterSettingsRequest
{
    public bool IsEnabled { get; set; }
}