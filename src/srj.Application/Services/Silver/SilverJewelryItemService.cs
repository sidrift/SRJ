using srj.Application.Dtos.Request.Silver;
using srj.Application.Interface.Repository;
using srj.Application.Interface.Services;
using srj.Application.Interface.Services.Silver;
using srj.Domain.Enums;
using srj.Domain.Models;

namespace srj.Application.Services.Silver;

public class SilverJewelryItemService : JewelryServiceBase, ISilverJewelryItemService
{
    private readonly IPrinterOperationGuard _printerOperationGuard;

    public SilverJewelryItemService(IJewelryItemRepository repository, IItemCategoryRepository categoryRepository, ISkuGenerator skuGenerator, IOutboxNotifier outboxNotifier, IPrinterOperationGuard printerOperationGuard)
     : base(repository, categoryRepository, skuGenerator, outboxNotifier)
    {
        _printerOperationGuard = printerOperationGuard;
    }
    public async Task<JewelryItem> CreateAsync(CreateSilverJewelryRequest request)
    {
        await EnsurePrinterIsReadyAsync();

        ValidatePurity(request.Purity);

        if (request.WeightInGrams <= 0)
            throw new ArgumentException("Weight must be greater than zero.");

        var (category, sku) = await PrepareNewItemAsync(request.CategoryId);

        if (category.Metal != Metal.Silver)
            throw new InvalidOperationException("Selected category is not a Silver category.");

        var item = new JewelryItem
        {
            Id = Guid.NewGuid(),
            CategoryId = category.Id,
            Sku = sku,
            WeightInGrams = request.WeightInGrams,
            PurityInPercentage = request.Purity,
            SilverMakingChargePerGram = request.SilverMakingChargePerGram,
            HasStones = false,
            StoneWeight = null,
            StoneType = null,
            StonePrice = null,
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

    public async Task<JewelryItem> UpdateAsync(UpdateSilverJewelryRequest request)
    {
        ValidatePurity(request.Purity);

        if (request.WeightInGrams <= 0)
            throw new ArgumentException("Weight must be greater than zero.");

        var item = await GetBySkuAsync(request.Sku);
        var category = await GetCategoryAsync(request.CategoryId);

        if (category.Metal != Metal.Silver)
            throw new InvalidOperationException("The selected category does not belong to Silver.");

        var weightChanged = item.WeightInGrams != request.WeightInGrams;

        item.CategoryId = category.Id;
        item.WeightInGrams = request.WeightInGrams;
        item.PurityInPercentage = request.Purity;
        item.SilverMakingChargePerGram = request.SilverMakingChargePerGram;
        item.WorkerName = request.WorkerName;
        item.HasStones = false;
        item.StoneWeight = null;
        item.StoneType = null;
        item.StonePrice = null;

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

        if (weightChanged)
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

    public async Task<Guid> ReprintAsync(string sku)
    {
        await EnsurePrinterIsReadyAsync();

        if (string.IsNullOrWhiteSpace(sku))
            throw new ArgumentException("SKU is required.", nameof(sku));

        var item = await GetBySkuAsync(sku);

        if (item.Category.Metal != Metal.Silver)
            throw new InvalidOperationException("The selected item is not Silver.");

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