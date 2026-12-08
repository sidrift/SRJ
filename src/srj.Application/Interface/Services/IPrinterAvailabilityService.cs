namespace srj.Application.Interface.Services
{
    public interface IPrinterAvailabilityService
    {
        // Returns null when the PrintAgent and printer are ready.
        // Otherwise, returns the reason they are unavailable.
        string? GetUnavailableReason();
    }
}
