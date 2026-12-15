namespace srj.Domain.Models;

public class PrinterSettings
{
    public int Id { get; set; } = 1;

    public bool IsEnabled { get; set; } = true;

    public DateTime UpdatedAt { get; set; }
}
