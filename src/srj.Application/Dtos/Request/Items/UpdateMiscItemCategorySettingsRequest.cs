using srj.Domain.Enums;

namespace srj.Application.Dtos.Request.Items;

public class UpdateMiscItemCategorySettingsRequest
{
    public decimal PurityInPercentage { get; set; }

    public MakingChargeType? MakingChargeType { get; set; }

    public decimal? MakingChargePercentage { get; set; }

    public decimal? MakingChargeWeight { get; set; }

    public decimal? HallMarkCharge { get; set; }

    public decimal? SilverMakingChargePerGram { get; set; }
}
