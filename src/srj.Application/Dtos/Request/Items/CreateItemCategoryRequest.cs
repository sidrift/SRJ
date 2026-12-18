using srj.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace srj.Application.Dtos.Request.Items;

public class CreateItemCategoryRequest
{
    [Required]
    public string Name { get; set; } = string.Empty;

    [EnumDataType(typeof(Metal))]
    public Metal Metal { get; set; }

    [Required]
    public bool IsMisc { get; set; } = false;
}