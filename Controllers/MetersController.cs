using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.Common;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Manages smart meter records enforcing unique Meter IDs, single owner, single same-zone assignment, and bulk deactivation.
/// </summary>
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

    /// <summary>
    /// Searches, filters, sorts, and paginates meters on the server scoped by End-User ownership or Zone Admin zone.
    /// </summary>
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

    /// <summary>
    /// Retrieves a meter DTO by ID after validating customer ownership or zone scope.
    /// </summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> GetMeter(string id)
    {
        return Ok(await _meters.GetMeterByIdAsync(User, id));
    }

    /// <summary>
    /// Registers a new meter with a unique ID and one active owner in the matching zone; increments meter counts and logs audit.
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPost]
    public async Task<IActionResult> CreateMeter([FromBody] CreateMeterRequest request)
    {
        var meter = await _meters.CreateMeterAsync(User, request);
        return CreatedAtAction(nameof(GetMeter), new { id = meter.Id }, meter);
    }

    /// <summary>
    /// Updates meter assignment, tariff, or details inside a transaction and adjusts owner/zone counts if reassigned.
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateMeter(string id, [FromBody] UpdateMeterRequest request)
    {
        await _meters.UpdateMeterAsync(User, id, request);
        return NoContent();
    }

    /// <summary>
    /// Activates, deactivates, or updates operational status of a meter within permitted zone scope.
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPatch("{id}/status")]
    public async Task<IActionResult> UpdateMeterStatus(string id, [FromBody] StatusUpdateRequest request)
    {
        return Ok(await _meters.UpdateStatusAsync(User, id, request.Status));
    }

    /// <summary>
    /// Bulk-deactivates meters within caller zone scope inside a transaction and reports per-meter outcomes.
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPost("bulk-deactivate")]
    public async Task<IActionResult> BulkDeactivateMeters([FromBody] BulkIdsRequest request)
    {
        return Ok(await _meters.BulkDeactivateAsync(User, request.Ids));
    }


    /// <summary>
    /// Permanently removes a meter record (Enterprise Admin only) and decrements related meter counts.
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteMeter(string id)
    {
        await _meters.DeleteMeterAsync(User, id);
        return NoContent();
    [Authorize(Roles = "zone_admin,enterprise")] // Zone Admin (own zone) or Enterprise Admin can delete meters
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteMeter(string id)
    {
        var meter = await _context.Meters.FindAsync(id);
        if (meter == null) return NotFound(new { message = "Meter not found." });

        // Zone Admin can only delete meters in their own assigned zone
        if (User.IsInRole("zone_admin") && meter.ZoneId != User.FindFirstValue("ZoneId"))
            return Forbid();

        // Delete child records in foreign-key order so the meter can be deleted cleanly
        var billIds = await _context.Bills.Where(b => b.MeterId == id).Select(b => b.Id).ToListAsync();
        if (billIds.Count > 0)
        {
            await _context.Payments.Where(p => billIds.Contains(p.BillId)).ExecuteDeleteAsync();
            await _context.Bills.Where(b => b.MeterId == id).ExecuteDeleteAsync();
        }
        await _context.MeterReadings.Where(r => r.MeterId == id).ExecuteDeleteAsync();

        _context.Meters.Remove(meter);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(User, "Deleted meter", $"Meter {meter.Id}");
        return Ok(new { message = "Meter deleted successfully." });
    }
}
