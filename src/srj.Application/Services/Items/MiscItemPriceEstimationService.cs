using srj.Application.Dtos.Request.Items;
using srj.Application.Dtos.Response.Items;
using srj.Application.Interface.Repository;
using srj.Application.Interface.Services;
using srj.Application.Interface.Services.Items;
using srj.Domain.Enums;

namespace srj.Application.Services.Items;

public class MiscItemPriceEstimationService : IMiscItemPriceEstimationService
{
    private const decimal GstRate = 0.03m;
    private readonly IItemCategoryRepository _categoryRepository;
    private readonly IGoldRateRepository _goldRateRepository;
    private readonly ISilverRateRepository _silverRateRepository;
    private readonly IIndiaDateTimeService _dateTimeService;

    public MiscItemPriceEstimationService(
        IItemCategoryRepository categoryRepository,
        IGoldRateRepository goldRateRepository,
        ISilverRateRepository silverRateRepository,
        IIndiaDateTimeService dateTimeService)
    {
        _categoryRepository = categoryRepository;
        _goldRateRepository = goldRateRepository;
        _silverRateRepository = silverRateRepository;
        _dateTimeService = dateTimeService;
    }

    public async Task<MiscItemPriceEstimateResponse> EstimateAsync(MiscItemPriceEstimateRequest request)
    {
        if (request.WeightInGrams <= 0)
            throw new ArgumentException("Weight must be greater than zero.");

        var category = await _categoryRepository.GetByIdAsync(request.CategoryId);

        if (category == null)
            throw new KeyNotFoundException("Item category not found.");

        if (!category.IsMisc)
            throw new InvalidOperationException("Price estimation is only available for miscellaneous item categories.");

        var settings = category.MiscSettings;

        if (settings == null)
            throw new InvalidOperationException("Miscellaneous item pricing settings have not been configured for this category.");

        var today = _dateTimeService.Today;

        return category.Metal switch
        {
            Metal.Gold => await EstimateGoldAsync(
                category.Id,
                category.Name,
                request.WeightInGrams,
                settings,
                today),

            Metal.Silver => await EstimateSilverAsync(
                category.Id,
                category.Name,
                request.WeightInGrams,
                settings,
                today),

            _ => throw new InvalidOperationException(
                "Unsupported metal for miscellaneous item estimation.")
        };
    }

    private async Task<MiscItemPriceEstimateResponse> EstimateGoldAsync(
        long categoryId,
        string categoryName,
        decimal weight,
        Domain.Models.MiscItemCategorySettings settings,
        DateOnly today)
    {
        var goldPrice = await _goldRateRepository.GetByDateAsync(today);

        if (goldPrice == null)
            throw new InvalidOperationException("Today's gold price is not available.");

        var purity = settings.PurityInPercentage;

        // Keep consistent with the existing gold calculation service.
        if (purity == 91.60m)
            purity = 92.00m;

        var baseRate = goldPrice.SellPrice24KImp;

        var purityAdjustedRate = Math.Round(baseRate * (purity / 100m), 2);

        var metalAmount = Math.Round(weight * purityAdjustedRate, 2);

        decimal makingChargeAmount = 0m;
        decimal? makingChargePercentage = null;
        decimal? makingChargePerGram = null;

        switch (settings.MakingChargeType)
        {
            case MakingChargeType.Percentage:

                if (!settings.MakingChargePercentage.HasValue)
                    throw new InvalidOperationException("Making charge percentage is not configured for this category.");

                makingChargePercentage = settings.MakingChargePercentage.Value;

                var percentageChargeWeight = weight * (makingChargePercentage.Value / 100m);

                makingChargeAmount = Math.Round(percentageChargeWeight * purityAdjustedRate, 2);

                break;

            case MakingChargeType.Weight:

                if (!settings.MakingChargeWeight.HasValue)
                    throw new InvalidOperationException("Making charge weight is not configured for this category.");

                makingChargePerGram = settings.MakingChargeWeight.Value;

                makingChargeAmount = Math.Round(settings.MakingChargeWeight.Value * purityAdjustedRate, 2);

                break;

            default:

                throw new InvalidOperationException("Making charge type is not configured for this category.");
        }

        var hallmarkCharge = settings.HallMarkCharge ?? 0m;

        var estimateWithoutGst = Math.Round(metalAmount + makingChargeAmount + hallmarkCharge, 2);

        var gstAmount = Math.Round(estimateWithoutGst * GstRate, 2);

        var estimateWithGst = estimateWithoutGst + gstAmount;

        return new MiscItemPriceEstimateResponse
        {
            CategoryId = categoryId,
            CategoryName = categoryName,
            Metal = Metal.Gold,
            PriceDate = today,
            WeightInGrams = weight,
            PurityInPercentage = purity,
            BaseMetalRatePerGram = baseRate,
            PurityAdjustedRatePerGram = purityAdjustedRate,
            MetalAmount = metalAmount,
            MakingChargeType = settings.MakingChargeType,
            MakingChargePercentage = makingChargePercentage,
            MakingChargePerGram = makingChargePerGram,
            MakingChargeAmount = makingChargeAmount,
            HallMarkCharge = hallmarkCharge,
            EstimateWithoutGst = estimateWithoutGst,
            GstPercentage = 3m,
            GstAmount = gstAmount,
            EstimateWithGst = estimateWithGst
        };
    }

    private async Task<MiscItemPriceEstimateResponse> EstimateSilverAsync(
        long categoryId,
        string categoryName,
        decimal weight,
        Domain.Models.MiscItemCategorySettings settings,
        DateOnly today)
    {
        var silverPrice = await _silverRateRepository.GetByDateAsync(today);

        if (silverPrice == null)
            throw new InvalidOperationException("Today's silver price is not available.");

        var baseRate = silverPrice.SellPriceSilly;

        // Consistent with the existing silver calculation service:
        // silver rate is used directly without a purity adjustment.
        var purityAdjustedRate = baseRate;

        var metalAmount = Math.Round(weight * purityAdjustedRate, 2);

        if (!settings.SilverMakingChargePerGram.HasValue)
            throw new InvalidOperationException("Silver making charge per gram is not configured for this category.");

        var makingChargePerGram = settings.SilverMakingChargePerGram.Value;

        var makingChargeAmount = Math.Round(weight * makingChargePerGram, 2);

        var estimateWithoutGst = Math.Round(metalAmount + makingChargeAmount, 2);

        var gstAmount = Math.Round(estimateWithoutGst * GstRate, 2);

        var estimateWithGst = estimateWithoutGst + gstAmount;

        return new MiscItemPriceEstimateResponse
        {
            CategoryId = categoryId,
            CategoryName = categoryName,
            Metal = Metal.Silver,
            PriceDate = today,
            WeightInGrams = weight,
            PurityInPercentage = settings.PurityInPercentage,
            BaseMetalRatePerGram = baseRate,
            PurityAdjustedRatePerGram = purityAdjustedRate,
            MetalAmount = metalAmount,
            MakingChargeType = null,
            MakingChargePercentage = null,
            MakingChargePerGram = makingChargePerGram,
            MakingChargeAmount = makingChargeAmount,
            HallMarkCharge = 0m,
            EstimateWithoutGst = estimateWithoutGst,
            GstPercentage = 3m,
            GstAmount = gstAmount,
            EstimateWithGst = estimateWithGst
        };
    }
}