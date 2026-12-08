using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Tariff unit slab management endpoints. Readable by authenticated users; writes restricted to Enterprise Admin.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class TariffSlabsController : ControllerBase
{
    private readonly ITariffService _tariffs;

    public TariffSlabsController(ITariffService tariffs)
    {
        _tariffs = tariffs;
    }

    /// <summary>
    /// Lists tariff slabs ordered by starting unit, optionally filtered by parent tariffId.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<TariffSlabDto>>> GetTariffSlabs([FromQuery] string? tariffId)
    {
        return Ok(await _tariffs.GetTariffSlabsAsync(tariffId));
    }

    /// <summary>
    /// Returns a specific tariff slab DTO by ID.
    /// </summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<TariffSlabDto>> GetTariffSlab(string id)
    {
        return Ok(await _tariffs.GetTariffSlabByIdAsync(id));
    }

    /// <summary>
    /// Creates a new tariff slab (Enterprise Admin only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPost]
    public async Task<ActionResult<TariffSlabDto>> CreateTariffSlab([FromBody] CreateTariffSlabRequest request)
    {
        var created = await _tariffs.CreateTariffSlabAsync(User, request);
        return CreatedAtAction(nameof(GetTariffSlab), new { id = created.Id }, created);
    }

    /// <summary>
    /// Updates an existing tariff slab (Enterprise Admin only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateTariffSlab(string id, [FromBody] CreateTariffSlabRequest request)
    {
        await _tariffs.UpdateTariffSlabAsync(User, id, request);
        return NoContent();
    }

    /// <summary>
    /// Deletes a tariff slab (Enterprise Admin only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteTariffSlab(string id)
    {
        await _tariffs.DeleteTariffSlabAsync(User, id);
        return NoContent();
    }
}
