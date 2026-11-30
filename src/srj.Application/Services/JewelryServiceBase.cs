using srj.Application.Interface.Repository;
using srj.Application.Interface.Services;
using srj.Domain.Models;

namespace srj.Application.Services;

public abstract class JewelryServiceBase
{
    protected readonly IJewelryItemRepository Repository;
    protected readonly IItemCategoryRepository CategoryRepository;
    protected readonly ISkuGenerator SkuGenerator;

    protected JewelryServiceBase(
        IJewelryItemRepository repository,
        IItemCategoryRepository categoryRepository,
        ISkuGenerator skuGenerator
    )
    {
        Repository = repository;
        CategoryRepository = categoryRepository;
        SkuGenerator = skuGenerator;
    }

    protected async Task<ItemCategory> GetCategoryAsync(long categoryId)
    {
        var category = await CategoryRepository.GetByIdAsync(categoryId);

        if (category == null)
            throw new KeyNotFoundException("Category not found.");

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
        // Keep deletion of the database item in the repository.
        // Barcode file cleanup can be handled separately.
        await Repository.DeleteBySkuAsync(sku);
    }
}