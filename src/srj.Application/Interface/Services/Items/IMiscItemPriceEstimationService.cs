using srj.Application.Dtos.Request.Items;
using srj.Application.Dtos.Response.Items;

namespace srj.Application.Interface.Services.Items
{
    public interface IMiscItemPriceEstimationService
    {
        Task<MiscItemPriceEstimateResponse> EstimateAsync(MiscItemPriceEstimateRequest request);
    }
}
