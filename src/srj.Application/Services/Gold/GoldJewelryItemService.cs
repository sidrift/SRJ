using srj.Application.Dtos.Request.Gold;
using srj.Application.Interface.Repository;
using srj.Application.Interface.Services;
using srj.Application.Interface.Services.Gold;
using srj.Domain.Enums;
using srj.Domain.Models;

namespace srj.Application.Services.Gold;

public class GoldJewelryItemService : JewelryServiceBase, IGoldJewelryItemService
{
    private readonly IPrinterOperationGuard _printerOperationGuard;

    public GoldJewelryItemService(IJewelryItemRepository repository, IItemCategoryRepository categoryRepository, ISkuGenerator skuGenerator, IOutboxNotifier outboxNotifier, IPrinterOperationGuard printerOperationGuard)
        : base(repository, categoryRepository, skuGenerator, outboxNotifier)
    {
        _printerOperationGuard = printerOperationGuard;
    }

    public async Task<JewelryItem> CreateAsync(CreateGoldJewelryRequest request)
    {
        await EnsurePrinterIsReadyAsync();

        ValidatePurity(request.Purity);

        if (request.WeightInGrams <= 0)
            throw new ArgumentException("Weight must be greater than zero.");

        if (!request.HasStones)
        {
            request.StoneWeight = null;
            request.StoneType = null;
            request.StonePrice = null;
        }

        CalculateNetWeight(request.WeightInGrams, request.HasStones, request.StoneWeight, out var netWeight);

        request.WeightInGrams = netWeight;

        var (category, sku) = await PrepareNewItemAsync(request.CategoryId);

        if (category.Metal != Metal.Gold)
            throw new InvalidOperationException("Selected category is not a Gold category.");

        var makingChargeWeight = CalculateMakingChargeWeight(
            request.WeightInGrams,
            request.MakingChargeType,
            request.MakingChargePercentage,
            request.MakingChargeWeight);

        var item = new JewelryItem
        {
            Id = Guid.NewGuid(),
            CategoryId = category.Id,
            Sku = sku,
            WeightInGrams = request.WeightInGrams,
            HasStones = request.HasStones,
            StoneWeight = request.StoneWeight,
            StoneType = request.StoneType,
            StonePrice = request.StonePrice,
            PurityInPercentage = request.Purity,
            MakingChargeType = request.MakingChargeType,
            MakingChargePercentage = request.MakingChargeType == MakingChargeType.Percentage ? request.MakingChargePercentage : null,
            MakingChargeWeight = makingChargeWeight,
            HallMarkCharge = request.HallMarkCharge,
            BarcodeFilePath = null,
            CreatedAt = DateTime.UtcNow,
            IsSold = false,
            DateOfSale = null,
            WorkerName = request.WorkerName,
        };

        await Repository.CreateWithPrintJobAsync(item);

        OutboxNotifier.Notify();

        return item;
    }

    public async Task<JewelryItem> UpdateAsync(UpdateGoldJewelryRequest request)
    {
        ValidatePurity(request.Purity);

        if (request.WeightInGrams <= 0)
            throw new ArgumentException("Weight must be greater than zero.");

        var item = await GetBySkuAsync(request.Sku);

        var isStoneAdded = !item.HasStones && request.HasStones;

        if (!request.HasStones)
        {
            request.StoneWeight = null;
            request.StoneType = null;
            request.StonePrice = null;
        }

        // Existing stone items already receive net weight.
        // Only subtract stone weight when stones are newly added.
        var netWeight = request.WeightInGrams;

        if (isStoneAdded)
        {
            CalculateNetWeight(
                request.WeightInGrams,
                request.HasStones,
                request.StoneWeight,
                out netWeight);
        }

        var isWeightChanged = item.WeightInGrams != netWeight;

        var isStoneWeightChanged =
            item.HasStones != request.HasStones ||
            item.StoneWeight != request.StoneWeight;

        var makingChargeWeight = CalculateMakingChargeWeight(
            netWeight,
            request.MakingChargeType,
            request.MakingChargePercentage,
            request.MakingChargeWeight);

        item.WeightInGrams = netWeight;
        item.HasStones = request.HasStones;
        item.StoneWeight = request.StoneWeight;
        item.StoneType = request.StoneType;
        item.StonePrice = request.StonePrice;
        item.PurityInPercentage = request.Purity;
        item.MakingChargeType = request.MakingChargeType;
        item.MakingChargePercentage =
            request.MakingChargeType == MakingChargeType.Percentage
                ? request.MakingChargePercentage
                : null;
        item.MakingChargeWeight = makingChargeWeight;
        item.HallMarkCharge = request.HallMarkCharge;
        item.IsSold = false;
        item.DateOfSale = null;

        if (request.IsSold)
        {
            item.IsSold = true;
            item.DateOfSale = DateTime.UtcNow;
        }

        item.WorkerName = request.WorkerName;

        if (isWeightChanged || isStoneWeightChanged)
        {
            await EnsurePrinterIsReadyAsync();

            item.BarcodeFilePath = null;

            await Repository.UpdateWithPrintJobAsync(item);
            OutboxNotifier.Notify();
        }
        else
        {
            await Repository.UpdateAsync(item);
        }

        return item;
    }

    private static void ValidatePurity(decimal purity)
    {
        if (purity <= 0 || purity > 100)
            throw new ArgumentOutOfRangeException(nameof(purity), "Purity must be greater than 0 and cannot exceed 100.");
    }

    private static decimal CalculateMakingChargeWeight(decimal weightInGrams, MakingChargeType makingChargeType, decimal? makingChargePercentage, decimal? makingChargeWeight)
    {
        return makingChargeType switch
        {
            MakingChargeType.Percentage when makingChargePercentage.HasValue => weightInGrams * (makingChargePercentage.Value / 100m),

            MakingChargeType.Weight when makingChargeWeight.HasValue => makingChargeWeight.Value,

            MakingChargeType.Percentage => throw new ArgumentException("Making charge percentage is required."),

            MakingChargeType.Weight => throw new ArgumentException("Making charge weight is required."),

            _ => throw new InvalidOperationException("Invalid making charge type."),
        };
    }

    private static void CalculateNetWeight(decimal grossWeight, bool hasStones, decimal? stoneWeight, out decimal netWeight)
    {
        netWeight = grossWeight;

        if (!hasStones)
            return;

        if (!stoneWeight.HasValue || stoneWeight.Value <= 0)
            throw new ArgumentException("Valid stone weight is required when stones are present.");

        if (stoneWeight.Value >= grossWeight)
            throw new ArgumentException("Stone weight must be less than gross weight.");

        netWeight = grossWeight - stoneWeight.Value;
    }

    public async Task<Guid> ReprintAsync(string sku)
    {
        await EnsurePrinterIsReadyAsync();

        if (string.IsNullOrWhiteSpace(sku))
            throw new ArgumentException("SKU is required.", nameof(sku));

        var item = await GetBySkuAsync(sku);

        if (item.Category.Metal != Metal.Gold)
            throw new InvalidOperationException("The selected item is not Gold.");

        var printJobId = await Repository.CreateReprintJobAsync(item);

        OutboxNotifier.Notify();

        return printJobId;
    }

    private async Task EnsurePrinterIsReadyAsync()
    {
        var reason = await _printerOperationGuard.GetUnavailableReasonAsync();

        if (reason is not null)
        {
            throw new InvalidOperationException(
                $"Cannot add/edit jewellery or reprint tag while the printer is unavailable.\n{reason}");
        }
    }
}