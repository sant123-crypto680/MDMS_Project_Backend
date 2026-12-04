using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.Common;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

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

    [HttpGet("{id}")]
    public async Task<IActionResult> GetZone(string id)
    {
        return Ok(await _zones.GetZoneByIdAsync(User, id));
    }

    [Authorize(Roles = "enterprise")]
    [HttpGet("{id}/deactivation-impact")]
    public async Task<IActionResult> GetDeactivationImpact(string id)
    {
        return Ok(await _zones.GetDeactivationImpactAsync(id));
    }

    [HttpGet("{zoneId}/customers")]
    public async Task<IActionResult> GetZoneCustomers(string zoneId)
    {
        return Ok(await _zones.GetZoneCustomersAsync(User, zoneId));
    }

    [Authorize(Roles = "enterprise")]
    [HttpPost]
    public async Task<IActionResult> CreateZone([FromBody] CreateZoneRequest request)
    {
        var zone = await _zones.CreateZoneAsync(User, request);
        return CreatedAtAction(nameof(GetZone), new { id = zone.Id }, zone);
    }

    [Authorize(Roles = "enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateZone(string id, [FromBody] UpdateZoneRequest request)
    {
        await _zones.UpdateZoneAsync(User, id, request);
        return NoContent();
    }

    [Authorize(Roles = "enterprise")]
    [HttpPatch("{id}/status")]
    public async Task<IActionResult> UpdateZoneStatus(string id, [FromBody] StatusUpdateRequest request)
    {
        return Ok(await _zones.UpdateStatusAsync(User, id, request.Status));
    }

    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteZone(string id)
    {
        await _zones.DeleteZoneAsync(User, id);
        return NoContent();
    }
}
