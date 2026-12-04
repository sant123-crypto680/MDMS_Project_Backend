using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.Common;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class MetersController : ControllerBase
{
    private readonly IMeterService _meters;

    public MetersController(IMeterService meters)
    {
        _meters = meters;
    }

    [HttpGet]
    public async Task<IActionResult> GetMeters(
        [FromQuery] string? ownerId,
        [FromQuery] string? zoneId,
        [FromQuery] string? status,
        [FromQuery] bool? isPrimary,
        [FromQuery] string? search,
        [FromQuery] string? sortBy = "installed_desc",
        [FromQuery] int? page = null,
        [FromQuery] int pageSize = 10)
    {
        return Ok(await _meters.GetMetersAsync(User, ownerId, zoneId, status, isPrimary, search, sortBy, page, pageSize));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetMeter(string id)
    {
        return Ok(await _meters.GetMeterByIdAsync(User, id));
    }

    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPost]
    public async Task<IActionResult> CreateMeter([FromBody] CreateMeterRequest request)
    {
        var meter = await _meters.CreateMeterAsync(User, request);
        return CreatedAtAction(nameof(GetMeter), new { id = meter.Id }, meter);
    }

    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateMeter(string id, [FromBody] UpdateMeterRequest request)
    {
        await _meters.UpdateMeterAsync(User, id, request);
        return NoContent();
    }

    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPatch("{id}/status")]
    public async Task<IActionResult> UpdateMeterStatus(string id, [FromBody] StatusUpdateRequest request)
    {
        return Ok(await _meters.UpdateStatusAsync(User, id, request.Status));
    }

    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPost("bulk-deactivate")]
    public async Task<IActionResult> BulkDeactivateMeters([FromBody] BulkIdsRequest request)
    {
        return Ok(await _meters.BulkDeactivateAsync(User, request.Ids));
    }

    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteMeter(string id)
    {
        await _meters.DeleteMeterAsync(User, id);
        return NoContent();
    }
}
