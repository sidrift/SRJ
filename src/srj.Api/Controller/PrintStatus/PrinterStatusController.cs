using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TheSRJProject.Service;

namespace TheSRJProject.Controller.PrintStatus;

[ApiController]
[Route("api/printer")]
[Authorize]
public sealed class PrinterStatusController : ControllerBase
{
    private readonly PrintAgentStatusStore _statusStore;

    public PrinterStatusController(PrintAgentStatusStore statusStore)
    {
        _statusStore = statusStore;
    }

    [HttpGet("status")]
    public IActionResult GetStatus()
    {
        var status = _statusStore.GetStatus();

        return Ok(status);
    }
}
