using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Persisted meter reading history endpoints scoped strictly by customer ownership and zone assignment.
/// Continuous telemetry ingestion belongs to Phase 3.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class MeterReadingsController : ControllerBase
{
    private readonly ITariffService _tariffs;

    public MeterReadingsController(ITariffService tariffs)
    {
        _tariffs = tariffs;
    }

    /// <summary>
    /// Filters and paginates persisted meter readings by meter, granularity, and timestamp range within caller scope.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetMeterReadings(
        [FromQuery] string? meterId,
        [FromQuery] string? granularity,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int? page = null,
        [FromQuery] int pageSize = 24)
    {
        return Ok(await _tariffs.GetMeterReadingsAsync(User, meterId, granularity, from, to, page, pageSize));
    }

    /// <summary>
    /// Returns a single meter reading DTO after verifying owner/zone access to its meter.
    /// </summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<MeterReadingDto>> GetMeterReading(string id)
    {
        return Ok(await _tariffs.GetMeterReadingByIdAsync(User, id));
    }

    /// <summary>
    /// Creates a meter reading entry (Enterprise maintenance only; live telemetry ingestion is Phase 3).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPost]
    public async Task<ActionResult<MeterReadingDto>> CreateMeterReading([FromBody] CreateMeterReadingRequest request)
    {
        var created = await _tariffs.CreateMeterReadingAsync(User, request);
        return CreatedAtAction(nameof(GetMeterReading), new { id = created.Id }, created);
    }

    /// <summary>
    /// Updates an existing meter reading entry (Enterprise maintenance only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateMeterReading(string id, [FromBody] CreateMeterReadingRequest request)
    {
        await _tariffs.UpdateMeterReadingAsync(User, id, request);
        return NoContent();
    }

    /// <summary>
    /// Deletes a meter reading entry (Enterprise maintenance only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteMeterReading(string id)
    {
        await _tariffs.DeleteMeterReadingAsync(User, id);
        return NoContent();
    }
}
