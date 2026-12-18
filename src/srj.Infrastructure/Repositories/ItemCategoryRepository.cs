using Microsoft.EntityFrameworkCore;
using srj.Application.Dtos.Request.Items;
using srj.Application.Interface.Repository;
using srj.Domain.Enums;
using srj.Domain.Models;
using srj.Infrastructure.DbContext;

namespace srj.Infrastructure.Repositories;

public class ItemCategoryRepository : IItemCategoryRepository
{
    private readonly JewelryDbContext _repo;

    public ItemCategoryRepository(JewelryDbContext repo)
    {
        _repo = repo;
    }

    public async Task<ItemCategory?> GetByIdAsync(long id)
    {
        return await _repo.ItemCategories.Include(i => i.MiscSettings).FirstOrDefaultAsync(i => i.Id == id);
    }

    public async Task<List<ItemCategory>> GetAllAsync(Metal? metal = null, string? name = null, bool? isMisc = null)
    {
        var query = _repo.ItemCategories.AsQueryable();

        if (metal.HasValue)
            query = query.Where(x => x.Metal == metal.Value);

        if (!string.IsNullOrWhiteSpace(name))
        {
            name = name.Trim();
            query = query.Where(x => x.Name.ToLower().Contains(name.ToLower()));
        }

        if (isMisc.HasValue)
        {
            query = query.Where(x => x.IsMisc == isMisc.Value);
        }

        return await query
            .OrderBy(x => x.Metal)
            .ThenBy(x => x.Name)
            .Include(x => x.MiscSettings)
            .ToListAsync();
    }
    public async Task<ItemCategory> CreateAsync(ItemCategory item)
    {
        if (string.IsNullOrWhiteSpace(item.Name))
            throw new ArgumentException("Item category name cannot be empty.", nameof(item.Name));

        var normalizedName = NormalizeCategoryName(item.Name);

        var prefix = item.Metal == Metal.Gold ? "G-" : "S-";

        var fullName = prefix + normalizedName;

        var exists = await _repo.ItemCategories.AnyAsync(x =>
            x.Metal == item.Metal &&
            x.IsMisc == item.IsMisc &&
            x.Name.ToLower() == fullName.ToLower());

        if (exists)
            throw new InvalidOperationException("Category already exists for this metal and category type.");

        item.Name = fullName;

        _repo.ItemCategories.Add(item);

        await _repo.SaveChangesAsync();

        return item;
    }

    public async Task UpdateAsync(ItemCategory item)
    {
        if (string.IsNullOrWhiteSpace(item.Name))
            throw new ArgumentException("Item category name cannot be empty.", nameof(item.Name));

        var existingItem = await _repo.ItemCategories.FindAsync(item.Id);

        if (existingItem == null)
            throw new KeyNotFoundException($"Item category with ID {item.Id} was not found.");

        var prefix = existingItem.Metal == Metal.Gold ? "G-" : "S-";

        existingItem.Name = prefix + NormalizeCategoryName(item.Name);

        await _repo.SaveChangesAsync();
    }

    public async Task DeleteAsync(long id)
    {
        var item = await _repo.ItemCategories.FindAsync(id);

        if (item == null)
            throw new KeyNotFoundException($"Item category with ID {id} was not found.");

        _repo.ItemCategories.Remove(item);

        await _repo.SaveChangesAsync();
    }

    public async Task UpdateMiscSettingsAsync(long categoryId, UpdateMiscItemCategorySettingsRequest settings)
    {
        var category = await _repo.ItemCategories.Include(x => x.MiscSettings).FirstOrDefaultAsync(x => x.Id == categoryId);

        if (category == null)
            throw new KeyNotFoundException("Category not found.");

        if (!category.IsMisc)
            throw new InvalidOperationException("Settings can only be updated for miscellaneous categories.");

        if (category.MiscSettings == null)
        {
            category.MiscSettings = new MiscItemCategorySettings
            {
                ItemCategoryId = category.Id
            };
        }

        var miscSettings = category.MiscSettings;
        miscSettings.PurityInPercentage = settings.PurityInPercentage;

        if (category.Metal == Metal.Gold)
        {
            miscSettings.MakingChargeType = settings.MakingChargeType;
            miscSettings.MakingChargePercentage = settings.MakingChargePercentage;
            miscSettings.MakingChargeWeight = settings.MakingChargeWeight;
            miscSettings.HallMarkCharge = settings.HallMarkCharge;
            miscSettings.SilverMakingChargePerGram = null;
        }
        else if (category.Metal == Metal.Silver)
        {
            miscSettings.MakingChargeType = null;
            miscSettings.MakingChargePercentage = null;
            miscSettings.MakingChargeWeight = null;
            miscSettings.HallMarkCharge = 0;
            miscSettings.SilverMakingChargePerGram = settings.SilverMakingChargePerGram;
        }

        await _repo.SaveChangesAsync();
    }

    private static string NormalizeCategoryName(string name)
    {
        name = name.Trim();

        if (name.StartsWith("G-", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("S-", StringComparison.OrdinalIgnoreCase))
        {
            name = name[2..].TrimStart();
        }

        return name;
    }
}