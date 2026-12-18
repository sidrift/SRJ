
using srj.Domain.Enums;

namespace srj.Application.Dtos.Response.Items;

public class MiscItemCategorySettingResponse
{
    public long Id { get; set; }

    public long ItemCategoryId { get; set; }

    public decimal PurityInPercentage { get; set; }

    public MakingChargeType? MakingChargeType { get; set; }

    public decimal? MakingChargePercentage { get; set; }

    public decimal? MakingChargeWeight { get; set; }

    public decimal? HallMarkCharge { get; set; }

    public decimal? SilverMakingChargePerGram { get; set; }
}
