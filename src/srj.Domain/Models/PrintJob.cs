namespace srj.Domain.Models;

public class PrintJob
{
    public Guid Id { get; set; }

    public Guid JewelryItemId { get; set; }

    public string Sku { get; set; } = string.Empty;

    public string Status { get; set; } = "Pending";

    public int RetryCount { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? StartedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public DateTime? PrintedAt { get; set; }

    public DateTime? NextAttemptAt { get; set; }
}