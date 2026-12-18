using srj.Application.Dtos.Request.Items;
using srj.Application.Dtos.Response.Items;
using srj.Application.Interface.Repository;
using srj.Application.Interface.Services.Items;
using srj.Domain.Enums;
using srj.Domain.Models;

namespace srj.Application.Services.Items;

public class ItemCategoryService : IItemCategoryService
{
    private readonly IItemCategoryRepository _categoryRepository;
    private readonly IJewelryItemRepository _itemRepository;

    public ItemCategoryService(IItemCategoryRepository categoryRepository, IJewelryItemRepository itemRepository)
    {
        _categoryRepository = categoryRepository;
        _itemRepository = itemRepository;
    }

    public async Task<ItemCategory?> GetByIdAsync(long id)
    {
        return await _categoryRepository.GetByIdAsync(id);
    }

    public async Task<List<ItemCategory>> GetAllAsync(Metal? metal = null, string? name = null, bool? isMisc = null)
    {
        return await _categoryRepository.GetAllAsync(metal, name, isMisc);
    }

    public async Task<ItemCategory> CreateAsync(ItemCategory item)
    {
        if (string.IsNullOrWhiteSpace(item.Name))
        {
            throw new ArgumentException("Category name is required.");
        }

        if (item.IsMisc && item.MiscSettings == null)
            throw new ArgumentException("Miscellaneous settings are required.");

        if (!item.IsMisc)
            item.MiscSettings = null;

        return await _categoryRepository.CreateAsync(item);
    }

    public async Task UpdateAsync(ItemCategory item)
    {
        if (string.IsNullOrWhiteSpace(item.Name))
            throw new ArgumentException("Category name is required.");

        await _categoryRepository.UpdateAsync(item);
    }

    public async Task DeleteAsync(long id)
    {
        var category = await _categoryRepository.GetByIdAsync(id);

        if (category == null)
            throw new KeyNotFoundException("Category not found.");

        var hasJewelryItems = await _itemRepository.HasItemsByCategoryIdAsync(id);

        if (hasJewelryItems)
            throw new InvalidOperationException("Cannot delete category because jewellery items exist under this category.");

        await _categoryRepository.DeleteAsync(id);
    }

    public async Task<MiscItemCategorySettingResponse?> GetMiscSettingsAsync(long categoryId)
    {
        var category = await _categoryRepository.GetByIdAsync(categoryId);

        if (category == null || !category.IsMisc || category.MiscSettings == null)
        {
            return null;
        }

        return new MiscItemCategorySettingResponse
        {
            ItemCategoryId = category.MiscSettings.ItemCategoryId,
            PurityInPercentage = category.MiscSettings.PurityInPercentage,
            MakingChargeType = category.MiscSettings.MakingChargeType,
            MakingChargePercentage = category.MiscSettings.MakingChargePercentage,
            MakingChargeWeight = category.MiscSettings.MakingChargeWeight,
            SilverMakingChargePerGram = category.MiscSettings.SilverMakingChargePerGram,
            HallMarkCharge = category.MiscSettings.HallMarkCharge
        };
    }

    public async Task<bool> SaveMiscSettingsAsync(long categoryId, UpdateMiscItemCategorySettingsRequest settings)
    {
        var category = await _categoryRepository.GetByIdAsync(categoryId);

        if (category == null)
        {
            return false;
        }

        if (!category.IsMisc)
        {
            throw new InvalidOperationException("Settings can only be configured for miscellaneous categories.");
        }

        if (settings.PurityInPercentage <= 0 || settings.PurityInPercentage > 100)
        {
            throw new ArgumentException("Purity must be greater than 0 and cannot exceed 100.");
        }

        // ==========================================
        // GOLD VALIDATION
        // ==========================================
        if (category.Metal == Metal.Gold)
        {
            if (!settings.MakingChargeType.HasValue)
            {
                throw new ArgumentException("Making charge type is required for Gold.");
            }

            if (settings.HallMarkCharge.HasValue && settings.HallMarkCharge.Value < 0)
            {
                throw new ArgumentException("Hallmark charge cannot be negative.");
            }

            if (settings.MakingChargeType.Value == MakingChargeType.Percentage)
            {
                if (!settings.MakingChargePercentage.HasValue)
                    throw new ArgumentException("Making charge percentage is required.");

                if (settings.MakingChargePercentage.Value < 0)
                    throw new ArgumentException("Making charge percentage cannot be negative.");

                if (settings.MakingChargeWeight.HasValue)
                    throw new ArgumentException("Making charge per gram must not be provided for percentage type.");
            }
            else if (settings.MakingChargeType.Value == MakingChargeType.Weight)
            {
                if (!settings.MakingChargeWeight.HasValue)
                    throw new ArgumentException("Making charge per gram is required.");

                if (settings.MakingChargeWeight.Value < 0)
                    throw new ArgumentException("Making charge per gram cannot be negative.");

                if (settings.MakingChargePercentage.HasValue)
                    throw new ArgumentException("Making charge percentage must not be provided for per-gram type.");
            }
            else
            {
                throw new ArgumentException("Invalid Gold making charge type.");
            }

            if (settings.SilverMakingChargePerGram.HasValue)
                throw new ArgumentException("Silver making charge cannot be configured for Gold.");
        }

        // ==========================================
        // SILVER VALIDATION
        // ==========================================
        else if (category.Metal == Metal.Silver)
        {
            if (settings.MakingChargeType.HasValue ||
                settings.MakingChargePercentage.HasValue ||
                settings.MakingChargeWeight.HasValue ||
                settings.HallMarkCharge.HasValue)
            {
                throw new ArgumentException("Gold-specific settings cannot be configured for Silver.");
            }

            if (!settings.SilverMakingChargePerGram.HasValue)
                throw new ArgumentException("Silver making charge per gram is required.");

            if (settings.SilverMakingChargePerGram.Value < 0)
                throw new ArgumentException("Silver making charge per gram cannot be negative.");
        }
        else
        {
            throw new InvalidOperationException("Unsupported metal for miscellaneous settings.");
        }

        await _categoryRepository.UpdateMiscSettingsAsync(categoryId, settings);

        return true;
    }
}