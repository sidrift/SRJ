using srj.Application.Dtos.Request.Gold;
using srj.Application.Interface.Repository;
using srj.Application.Interface.Services;
using srj.Application.Interface.Services.Gold;
using srj.Domain.Enums;
using srj.Domain.Models;

namespace srj.Application.Services.Gold;

public class GoldJewelryItemService : JewelryServiceBase, IGoldJewelryItemService
{
    private readonly IPrinterAvailabilityService _printerAvailabilityService;

    public GoldJewelryItemService(
        IJewelryItemRepository repository,
        IItemCategoryRepository categoryRepository,
        ISkuGenerator skuGenerator,
        IOutboxNotifier outboxNotifier,
        IPrinterAvailabilityService printerAvailabilityService

    )
        : base(repository, categoryRepository, skuGenerator, outboxNotifier)
    {
        _printerAvailabilityService = printerAvailabilityService;
    }

    public async Task<JewelryItem> CreateAsync(CreateGoldJewelryRequest request)
    {
        // EnsurePrinterIsReady();

        ValidatePurity(request.Purity);

        if (request.WeightInGrams <= 0)
            throw new ArgumentException("Weight must be greater than zero.");

        if (!request.HasStones)
        {
            request.StoneWeight = null;
            request.StoneType = null;
            request.StonePrice = null;
        }

        var (category, sku) = await PrepareNewItemAsync(request.CategoryId);

        if (category.Metal != Metal.Gold)
            throw new InvalidOperationException("Selected category is not a Gold category.");

        var makingChargeWeight = CalculateMakingChargeWeight(
            request.WeightInGrams,
            request.MakingChargeType,
            request.MakingChargePercentage,
            request.MakingChargeWeight
        );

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

            MakingChargePercentage =
                request.MakingChargeType == MakingChargeType.Percentage
                    ? request.MakingChargePercentage
                    : null,

            MakingChargeWeight = makingChargeWeight,
            HallMarkCharge = request.HallMarkCharge,

            BarcodeFilePath = null,
            CreatedAt = DateTime.UtcNow,
            IsSold = false,
            DateOfSale = null,
            WorkerName = request.WorkerName,
        };

        await Repository.CreateWithPrintJobAsync(item);

        // Notify after the transaction commits.
        OutboxNotifier.Notify();

        return item;
    }

    public async Task<JewelryItem> UpdateAsync(UpdateGoldJewelryRequest request)
    {
        ValidatePurity(request.Purity);

        if (request.WeightInGrams <= 0)
            throw new ArgumentException("Weight must be greater than zero.");

        var item = await GetBySkuAsync(request.Sku);
        var category = await GetCategoryAsync(request.CategoryId);

        if (category.Metal != Metal.Gold)
            throw new InvalidOperationException("The selected category does not belong to Gold.");

        if (!request.HasStones)
        {
            request.StoneWeight = null;
            request.StoneType = null;
            request.StonePrice = null;
        }

        var weightChanged = item.WeightInGrams != request.WeightInGrams;

        var makingChargeWeight = CalculateMakingChargeWeight(
            request.WeightInGrams,
            request.MakingChargeType,
            request.MakingChargePercentage,
            request.MakingChargeWeight
        );

        item.CategoryId = category.Id;
        item.WeightInGrams = request.WeightInGrams;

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

        if (request.IsSold)
        {
            item.IsSold = true;
            item.DateOfSale = DateTime.UtcNow;
        }
        else
        {
            item.IsSold = false;
            item.DateOfSale = null;
        }

        item.WorkerName = request.WorkerName;

        if (weightChanged)
        {
            EnsurePrinterIsReady();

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
            throw new ArgumentOutOfRangeException(
                nameof(purity),
                "Purity must be greater than 0 and cannot exceed 100."
            );
    }

    private static decimal CalculateMakingChargeWeight(
        decimal weightInGrams,
        MakingChargeType makingChargeType,
        decimal? makingChargePercentage,
        decimal? makingChargeWeight
    )
    {
        return makingChargeType switch
        {
            MakingChargeType.Percentage when makingChargePercentage.HasValue => weightInGrams
                * (makingChargePercentage.Value / 100m),

            MakingChargeType.Weight when makingChargeWeight.HasValue => makingChargeWeight.Value,

            MakingChargeType.Percentage => throw new ArgumentException(
                "Making charge percentage is required."
            ),

            MakingChargeType.Weight => throw new ArgumentException(
                "Making charge weight is required."
            ),

            _ => throw new InvalidOperationException("Invalid making charge type."),
        };
    }

    public async Task<Guid> ReprintAsync(string sku)
    {
        if (string.IsNullOrWhiteSpace(sku))
            throw new ArgumentException("SKU is required.", nameof(sku));

        var item = await GetBySkuAsync(sku);

        if (item.Category.Metal != Metal.Gold)
            throw new InvalidOperationException("The selected item is not Gold.");

        var printJobId = await Repository.CreateReprintJobAsync(item);

        // Notify PrintAgent after the database operation.
        OutboxNotifier.Notify();

        return printJobId;
    }

    private void EnsurePrinterIsReady()
    {
        var reason = _printerAvailabilityService.GetUnavailableReason();

        if (reason is not null)
        {
            throw new InvalidOperationException(
                $"Cannot add or edit jewellery while the printer is unavailable. {reason}"
            );
        }
    }
}