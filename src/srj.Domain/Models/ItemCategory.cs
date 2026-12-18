using srj.Domain.Enums;

namespace srj.Domain.Models;

public class ItemCategory
{
    public long Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public Metal Metal { get; set; }

    public bool IsMisc { get; set; }

    public MiscItemCategorySettings? MiscSettings { get; set; }
}