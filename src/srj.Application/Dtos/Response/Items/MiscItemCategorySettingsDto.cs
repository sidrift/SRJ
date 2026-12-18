namespace srj.Application.Dtos.Response.Items;

public class MiscItemCategorySettingsDto
{
    public int Id { get; set; }

    public int ItemCategoryId { get; set; }

    public decimal PurityInPercentage { get; set; }

    public int? MakingChargeType { get; set; }

    public decimal? MakingChargePercentage { get; set; }

    public decimal? MakingChargeWeight { get; set; }

    public decimal? HallMarkCharge { get; set; }

    public decimal? SilverMakingChargePerGram { get; set; }
}
