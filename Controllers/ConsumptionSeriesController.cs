using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Provides access to seeded/stored comparative consumption series records within permitted user/zone scope.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ConsumptionSeriesController : ControllerBase
{
    private readonly ITariffService _tariffs;

    public ConsumptionSeriesController(ITariffService tariffs)
    {
        _tariffs = tariffs;
    }

    /// <summary>
    /// Lists stored consumption series records filtered automatically to the caller's permitted scope.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<ConsumptionSeriesDto>>> GetConsumptionSeries(
        [FromQuery] string? scope,
        [FromQuery] string? scopeId,
        [FromQuery] string? range)
    {
        return Ok(await _tariffs.GetConsumptionSeriesAsync(User, scope, scopeId, range));
    }

    /// <summary>
    /// Returns a specific consumption series entry after checking user/zone/enterprise scope.
    /// </summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<ConsumptionSeriesDto>> GetConsumptionSeriesById(string id)
    {
        return Ok(await _tariffs.GetConsumptionSeriesByIdAsync(User, id));
    }

    /// <summary>
    /// Creates a new consumption series entry (Enterprise Admin only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPost]
    public async Task<ActionResult<ConsumptionSeriesDto>> CreateConsumptionSeries([FromBody] CreateConsumptionSeriesRequest request)
    {
        var created = await _tariffs.CreateConsumptionSeriesAsync(User, request);
        return CreatedAtAction(nameof(GetConsumptionSeriesById), new { id = created.Id }, created);
    }

    /// <summary>
    /// Updates an existing consumption series entry (Enterprise Admin only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateConsumptionSeries(string id, [FromBody] CreateConsumptionSeriesRequest request)
    {
        await _tariffs.UpdateConsumptionSeriesAsync(User, id, request);
        return NoContent();
    }

    /// <summary>
    /// Deletes a consumption series entry (Enterprise Admin only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteConsumptionSeries(string id)
    {
        await _tariffs.DeleteConsumptionSeriesAsync(User, id);
        return NoContent();
    }
}
