using srj.Application.Dtos.Response.Gold;
using srj.Application.Interface.Repository;
using srj.Application.Interface.Services;
using srj.Application.Interface.Services.Gold;
using srj.Domain.Enums;
using srj.Domain.Models;

namespace srj.Application.Services.Gold;

public class GoldJewelryCalculationService : IGoldJewelryCalculationService
{
    private readonly IIndiaDateTimeService _dateTimeService;
    private readonly IGoldRateRepository _goldRateRepository;
    private readonly IJewelryItemRepository _jewelryRepository;

    public GoldJewelryCalculationService(IJewelryItemRepository jewelryRepository, IGoldRateRepository goldRateRepository, IIndiaDateTimeService dateTimeService)
    {
        _jewelryRepository = jewelryRepository;
        _goldRateRepository = goldRateRepository;
        _dateTimeService = dateTimeService;
    }

    public async Task<GoldPriceCalculationResponse> CalculateAsync(string sku)
    {
        var item = await _jewelryRepository.GetBySkuAsync(sku);

        if (item == null)
            throw new KeyNotFoundException($"Jewellery item '{sku}' not found.");

        if (item.Category.Metal != Metal.Gold)
            throw new InvalidOperationException("This SKU is not a gold jewellery item.");

        var goldPrice = await _goldRateRepository.GetByDateAsync(_dateTimeService.Today);

        if (goldPrice == null)
            throw new InvalidOperationException("Today's gold price is not available.");

        var purityPercentage = item.PurityInPercentage;

        if (purityPercentage == 91.60m)
            purityPercentage = 92.0m;

        var goldRatePerGram = Math.Round(goldPrice.SellPrice24KImp * (purityPercentage / 100m), 2);

        // Net gold weight excludes stones.
        var netGoldWeight = item.WeightInGrams;

        // Stone weight.
        var stoneWeight = item.HasStones
            ? item.StoneWeight ?? 0m
            : 0m;

        // Gross weight includes gold and stones.
        var grossWeight = netGoldWeight + stoneWeight;

        // Making charges are calculated only on net gold weight.
        var makingChargeWeight = CalculateMakingChargeWeight(item, item.HasStones ? grossWeight : netGoldWeight);

        // Chargeable gold weight.
        var totalChargeableGoldWeight = netGoldWeight + makingChargeWeight;

        var goldAmount = Math.Round(
            totalChargeableGoldWeight * goldRatePerGram, 2);

        var stoneAmount = item.HasStones
            ? item.StonePrice ?? 0m
            : 0m;

        var hallmarkAmount = item.HallMarkCharge ?? 0m;

        var totalAmountExcludingGst = goldAmount + stoneAmount + hallmarkAmount;

        var gstAmount = Math.Round(totalAmountExcludingGst * 0.03m, 2);

        var totalAmountIncludingGst = totalAmountExcludingGst + gstAmount;

        return new GoldPriceCalculationResponse
        {
            Sku = item.Sku,
            GrossWeight = grossWeight,
            StoneWeight = stoneWeight,
            NetGoldWeight = netGoldWeight,
            MakingChargeWeight = makingChargeWeight,
            TotalChargeableGoldWeight = totalChargeableGoldWeight,
            GoldRatePerGram = goldRatePerGram,
            GoldAmount = goldAmount,
            StoneAmount = stoneAmount,
            HallmarkAmount = hallmarkAmount,
            TotalAmountExcludingGst = totalAmountExcludingGst,
            EstimateGstAmount = gstAmount,
            TotalAmountIncludingGst = totalAmountIncludingGst,
            TodaysGoldPricePure = goldPrice.SellPrice24KImp,
            PurityInPercentage = item.PurityInPercentage,
            StoneType = item.StoneType,
            MakingChargePercentage = item.MakingChargePercentage,
            HasStones = item.HasStones
        };
    }

    private static decimal CalculateMakingChargeWeight(JewelryItem item, decimal netWeight)
    {
        if (item.MakingChargeType == MakingChargeType.Percentage)
        {
            if (!item.MakingChargePercentage.HasValue)
                throw new InvalidOperationException("Making charge percentage missing.");

            return Math.Round(netWeight * (item.MakingChargePercentage.Value / 100m), 3);
        }

        if (item.MakingChargeType == MakingChargeType.Weight)
        {
            if (!item.MakingChargeWeight.HasValue)
                throw new InvalidOperationException("Making charge weight missing.");

            return item.MakingChargeWeight.Value;
        }

        return 0m;
    }
}