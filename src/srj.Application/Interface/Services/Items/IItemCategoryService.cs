using srj.Application.Dtos.Request.Items;
using srj.Application.Dtos.Response.Items;
using srj.Domain.Enums;
using srj.Domain.Models;

namespace srj.Application.Interface.Services.Items;

public interface IItemCategoryService
{
    Task<ItemCategory?> GetByIdAsync(long id);

    Task<List<ItemCategory>> GetAllAsync(Metal? metal = null, string? name = null, bool? isMisc = null);

    Task<ItemCategory> CreateAsync(ItemCategory item);

    Task UpdateAsync(ItemCategory item);

    Task DeleteAsync(long id);

    Task<MiscItemCategorySettingResponse?> GetMiscSettingsAsync(long categoryId);

    Task<bool> SaveMiscSettingsAsync(long categoryId, UpdateMiscItemCategorySettingsRequest settings);
}