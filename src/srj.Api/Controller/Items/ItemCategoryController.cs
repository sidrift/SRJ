using Microsoft.AspNetCore.Mvc;
using srj.Application.Dtos.Request.Items;
using srj.Application.Dtos.Response.Items;
using srj.Application.Interface.Services.Items;
using srj.Domain.Enums;
using srj.Domain.Models;

namespace TheSRJProject.Controller.Items;

[ApiController]
[Route("api/item-categories")]
public class ItemCategoryController : ControllerBase
{
    private readonly IItemCategoryService _service;

    private readonly IMiscItemPriceEstimationService _miscService;

    public ItemCategoryController(IItemCategoryService service, IMiscItemPriceEstimationService miscService)
    {
        _service = service;
        _miscService = miscService;
    }

    private static ItemCategoryResponse MapResponse(ItemCategory item)
    {
        return new ItemCategoryResponse
        {
            Id = item.Id,
            Name = item.Name,
            Metal = item.Metal,
            IsMisc = item.IsMisc,
            MiscSettings = MapMiscSettings(item.MiscSettings)
        };
    }

    [HttpGet]
    public async Task<ActionResult<List<ItemCategoryResponse>>> GetAll([FromQuery] Metal? metal, [FromQuery] string? name, [FromQuery] bool? isMisc)
    {
        var items = await _service.GetAllAsync(metal, name, isMisc);

        var response = items.Select(MapResponse).ToList();

        return Ok(response);
    }

    [HttpGet("{id:long}")]
    public async Task<ActionResult<ItemCategoryResponse>> GetById(long id)
    {
        var item = await _service.GetByIdAsync(id);

        if (item == null)
            return NotFound();

        return Ok(MapResponse(item));
    }

    [HttpPost]
    public async Task<ActionResult<ItemCategoryResponse>> Create(CreateItemCategoryRequest request)
    {
        try
        {
            var item = new ItemCategory
            {
                Name = request.Name,
                Metal = request.Metal,
                IsMisc = request.IsMisc,
                MiscSettings = null
            };

            if (request.IsMisc)
            {
                item.MiscSettings = new MiscItemCategorySettings
                {
                    PurityInPercentage = request.Metal == Metal.Gold ? 91.6m : 92.0m,
                    MakingChargeType = null,
                    MakingChargePercentage = null,
                    MakingChargeWeight = null,
                    HallMarkCharge = 0m,
                    SilverMakingChargePerGram = null
                };
            }

            var created = await _service.CreateAsync(item);

            var response = MapResponse(created);

            return CreatedAtAction(
                nameof(GetById),
                new { id = response.Id },
                response);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new
            {
                message = ex.Message
            });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new
            {
                message = ex.Message
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                message = "An unexpected error occurred.",
                detail = ex.Message
            });
        }
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, UpdateItemCategoryRequest request)
    {
        var item = new ItemCategory
        {
            Id = id,
            Name = request.Name
        };

        await _service.UpdateAsync(item);

        return Ok();
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        try
        {
            await _service.DeleteAsync(id);

            return Ok();
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new
            {
                message = ex.Message
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new
            {
                message = ex.Message
            });
        }
    }

    [HttpGet("{id:long}/misc-settings")]
    public async Task<IActionResult> GetMiscSettings(long id)
    {
        var settings = await _service.GetMiscSettingsAsync(id);

        if (settings == null)
            return NotFound("Misc category settings not found.");

        return Ok(settings);
    }

    [HttpPut("{id:long}/misc-settings")]
    public async Task<IActionResult> UpdateMiscSettings(long id, [FromBody] UpdateMiscItemCategorySettingsRequest request)
    {
        var updated = await _service.SaveMiscSettingsAsync(id, request);

        if (!updated)
            return NotFound("Misc category not found.");

        return Ok(new
        {
            message = "Misc category settings saved successfully."
        });
    }

    [HttpPost("misc-price-estimate")]
    public async Task<IActionResult> EstimateMiscItemPrice([FromBody] MiscItemPriceEstimateRequest request)
    {
        try
        {
            var result = await _miscService.EstimateAsync(request);

            return Ok(result);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    private static MiscItemCategorySettingResponse? MapMiscSettings(MiscItemCategorySettings? settings)
    {
        if (settings == null)
            return null;

        return new MiscItemCategorySettingResponse
        {
            Id = settings.Id,
            ItemCategoryId = settings.ItemCategoryId,
            PurityInPercentage = settings.PurityInPercentage,
            MakingChargeType = settings.MakingChargeType,
            MakingChargePercentage = settings.MakingChargePercentage,
            MakingChargeWeight = settings.MakingChargeWeight,
            HallMarkCharge = settings.HallMarkCharge,
            SilverMakingChargePerGram = settings.SilverMakingChargePerGram
        };
    }
}
