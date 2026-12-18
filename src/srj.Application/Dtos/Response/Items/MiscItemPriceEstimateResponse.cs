using srj.Domain.Enums;

namespace srj.Application.Dtos.Response.Items;

public class MiscItemPriceEstimateResponse
{
    public long CategoryId { get; set; }

    public string CategoryName { get; set; } = string.Empty;

    public Metal Metal { get; set; }

    public DateOnly PriceDate { get; set; }

    public decimal WeightInGrams { get; set; }

    public decimal PurityInPercentage { get; set; }

    // Daily metal rate before applying category purity.
    public decimal BaseMetalRatePerGram { get; set; }

    // Daily metal rate after applying category purity.
    public decimal PurityAdjustedRatePerGram { get; set; }

    public decimal MetalAmount { get; set; }

    // Gold: Percentage or Weight.
    // Silver: null.
    public MakingChargeType? MakingChargeType { get; set; }

    // Percentage for gold percentage-based charges.
    public decimal? MakingChargePercentage { get; set; }

    // Per-gram charge for gold weight-based or silver.
    public decimal? MakingChargePerGram { get; set; }

    public decimal MakingChargeAmount { get; set; }

    // Gold only.
    public decimal HallMarkCharge { get; set; }

    // Normal estimate, excluding GST.
    public decimal EstimateWithoutGst { get; set; }

    public decimal GstPercentage { get; set; }

    public decimal GstAmount { get; set; }

    // Estimate including GST.
    public decimal EstimateWithGst { get; set; }
}
