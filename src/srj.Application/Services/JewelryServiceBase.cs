using srj.Application.Interface.Repository;
using srj.Application.Interface.Services;
using srj.Domain.Models;

namespace srj.Application.Services;

public abstract class JewelryServiceBase
{
    protected readonly IJewelryItemRepository Repository;
    protected readonly IItemCategoryRepository CategoryRepository;
    protected readonly ISkuGenerator SkuGenerator;
    protected readonly IOutboxNotifier OutboxNotifier;

    protected JewelryServiceBase(IJewelryItemRepository repository, IItemCategoryRepository categoryRepository, ISkuGenerator skuGenerator, IOutboxNotifier outboxNotifier)
    {
        Repository = repository;
        CategoryRepository = categoryRepository;
        SkuGenerator = skuGenerator;
        OutboxNotifier = outboxNotifier;
    }

    protected async Task<ItemCategory> GetCategoryAsync(long categoryId)
    {
        var category = await CategoryRepository.GetByIdAsync(categoryId);

        if (category == null)
            throw new KeyNotFoundException("Category not found.");

        if (category.IsMisc || category.MiscSettings != null)
            throw new InvalidOperationException("Miscellaneous categories cannot be used for regular jewellery items.");

        return category;
    }

    protected async Task<(ItemCategory Category, string Sku)> PrepareNewItemAsync(long categoryId)
    {
        var category = await GetCategoryAsync(categoryId);

        var sku = await SkuGenerator.GenerateAsync(category.Metal, category);

        return (category, sku);
    }

    public virtual async Task<JewelryItem> GetBySkuAsync(string sku)
    {
        var item = await Repository.GetBySkuAsync(sku);

        if (item == null)
            throw new KeyNotFoundException($"Jewelry item '{sku}' was not found.");

        return item;
    }

    public virtual async Task DeleteBySkuAsync(string sku)
    {
        await Repository.DeleteBySkuAsync(sku);

        OutboxNotifier.Notify();
    }
}