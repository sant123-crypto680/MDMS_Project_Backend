using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.Common;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Manages geographical zones, Zone Admin assignments, deactivation impact previews, and zone-scoped customer lists.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "zone_admin,enterprise")]
public class ZonesController : ControllerBase
{
    private readonly IZoneService _zones;

    public ZonesController(IZoneService zones)
    {
        _zones = zones;
    }

    /// <summary>
    /// Searches, filters, sorts, and paginates zones on the server (Zone Admins see only their assigned zone).
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetZones(
        [FromQuery] string? status,
        [FromQuery] string? search,
        [FromQuery] string? sortBy = "name_asc",
        [FromQuery] int? page = null,
        [FromQuery] int pageSize = 10)
    {
        return Ok(await _zones.GetZonesAsync(User, status, search, sortBy, page, pageSize));
    }

    /// <summary>
    /// Returns a zone DTO by ID after verifying caller access to the zone.
    /// </summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> GetZone(string id)
    {
        return Ok(await _zones.GetZoneByIdAsync(User, id));
    }

    /// <summary>
    /// Previews active meter and customer counts affected before an Enterprise Admin deactivates a zone.
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpGet("{id}/deactivation-impact")]
    public async Task<IActionResult> GetDeactivationImpact(string id)
    {
        return Ok(await _zones.GetDeactivationImpactAsync(id));
    }

    /// <summary>
    /// Lists customers belonging to the specified zone after checking zone access.
    /// </summary>
    [HttpGet("{zoneId}/customers")]
    public async Task<IActionResult> GetZoneCustomers(string zoneId)
    {
        return Ok(await _zones.GetZoneCustomersAsync(User, zoneId));
    }

    /// <summary>
    /// Creates a zone, optionally assigns or onboards a Zone Admin, initializes ZoneSettings, and logs an audit entry (Enterprise only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPost]
    public async Task<IActionResult> CreateZone([FromBody] CreateZoneRequest request)
    {
        var zone = await _zones.CreateZoneAsync(User, request);
        return CreatedAtAction(nameof(GetZone), new { id = zone.Id }, zone);
    }

    /// <summary>
    /// Updates zone details and administrator assignment after validating role and uniqueness rules (Enterprise only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateZone(string id, [FromBody] UpdateZoneRequest request)
    {
        await _zones.UpdateZoneAsync(User, id, request);
        return NoContent();
    }

    /// <summary>
    /// Activates or deactivates a zone and returns affected active meter count (Enterprise only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPatch("{id}/status")]
    public async Task<IActionResult> UpdateZoneStatus(string id, [FromBody] StatusUpdateRequest request)
    {
        return Ok(await _zones.UpdateStatusAsync(User, id, request.Status));
    }

    /// <summary>
    /// Hard-deletes an empty zone with no meters (Enterprise only; zones with meters must be soft-deactivated).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteZone(string id)
    {
        await _zones.DeleteZoneAsync(User, id);
        return NoContent();
    }
}
