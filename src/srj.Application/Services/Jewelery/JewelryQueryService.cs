using srj.Application.Dtos.Commons;
using srj.Application.Dtos.Request.Jewelery;
using srj.Application.Dtos.Response.Silver;
using srj.Application.Interface.Repository;
using srj.Application.Interface.Services;
using srj.Application.Interface.Services.Jewelery;

namespace srj.Application.Services.Jewelery;

public class JewelryQueryService : IJewelryQueryService
{
    private readonly IIndiaDateTimeService _indiaDateTimeService;
    private readonly IJewelryItemRepository _jewelryItemRepository;

    public JewelryQueryService(IJewelryItemRepository jewelryItemRepository, IIndiaDateTimeService indiaDateTimeService)
    {
        _jewelryItemRepository = jewelryItemRepository;
        _indiaDateTimeService = indiaDateTimeService;
    }

    public async Task<PagedResponse<JewelryListResponse>> GetAllAsync(JewelrySearchRequest request)
    {
        if (request.DateOfSale.HasValue && DateOnly.FromDateTime(request.DateOfSale.Value) > _indiaDateTimeService.Today)
        {
            throw new ArgumentException("Date of Sale cannot be in the future.");
        }

        var result = await _jewelryItemRepository.SearchAsync(request);

        foreach (var item in result.Items)
        {
            item.CreatedAt = _indiaDateTimeService.ConvertFromUtc(item.CreatedAt);

            if (item.DateOfSale.HasValue)
            {
                item.DateOfSale = _indiaDateTimeService.ConvertFromUtc(item.DateOfSale.Value);
            }
        }

        return result;
    }
}