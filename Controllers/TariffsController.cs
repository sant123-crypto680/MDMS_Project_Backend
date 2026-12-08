using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Tariff schedule and slab reference endpoints. Readable by authenticated users; modifications restricted to Enterprise Admin.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class TariffsController : ControllerBase
{
    private readonly ITariffService _tariffs;

    public TariffsController(ITariffService tariffs)
    {
        _tariffs = tariffs;
    }

    /// <summary>
    /// Lists all tariff categories along with their rate slabs.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<TariffDto>>> GetTariffs()
    {
        return Ok(await _tariffs.GetTariffsAsync());
    }

    /// <summary>
    /// Returns a specific tariff schedule and its slabs by ID.
    /// </summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<TariffDto>> GetTariff(string id)
    {
        return Ok(await _tariffs.GetTariffByIdAsync(id));
    }

    /// <summary>
    /// Creates a new tariff category (Enterprise Admin only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPost]
    public async Task<ActionResult<TariffDto>> CreateTariff([FromBody] CreateTariffRequest request)
    {
        var created = await _tariffs.CreateTariffAsync(User, request);
        return CreatedAtAction(nameof(GetTariff), new { id = created.Id }, created);
    }

    /// <summary>
    /// Updates tariff category details (Enterprise Admin only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateTariff(string id, [FromBody] CreateTariffRequest request)
    {
        await _tariffs.UpdateTariffAsync(User, id, request);
        return NoContent();
    }

    /// <summary>
    /// Deletes a tariff category (Enterprise Admin only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteTariff(string id)
    {
        await _tariffs.DeleteTariffAsync(User, id);
        return NoContent();
    }
}
