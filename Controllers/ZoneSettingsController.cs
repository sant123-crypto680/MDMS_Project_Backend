using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Manages per-zone alert thresholds and notification defaults scoped strictly to the caller's assigned zone.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "zone_admin,enterprise")]
public class ZoneSettingsController : ControllerBase
{
    private readonly ISettingsService _settings;

    public ZoneSettingsController(ISettingsService settings)
    {
        _settings = settings;
    }

    /// <summary>
    /// Lists zone settings (Zone Admin sees only their assigned zone; Enterprise can filter by zoneId).
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<ZoneSettingsDto>>> GetZoneSettings([FromQuery] string? zoneId)
    {
        return Ok(await _settings.GetAllZoneSettingsAsync(User, zoneId));
    }

    /// <summary>
    /// Returns a specific ZoneSettings DTO after validating zone access.
    /// </summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<ZoneSettingsDto>> GetZoneSettingsById(string id)
    {
        return Ok(await _settings.GetZoneSettingsByIdAsync(User, id));
    }

    /// <summary>
    /// Creates a ZoneSettings configuration record (Enterprise Admin only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPost]
    public async Task<ActionResult<ZoneSettingsDto>> CreateZoneSettings([FromBody] ZoneSettingsDto request)
    {
        var created = await _settings.CreateZoneSettingsAsync(User, request);
        return CreatedAtAction(nameof(GetZoneSettingsById), new { id = created.Id }, created);
    }

    /// <summary>
    /// Updates zone thresholds and notification preferences within the caller's permitted zone and records an audit entry.
    /// </summary>
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateZoneSettings(string id, [FromBody] UpdateZoneSettingsRequest request)
    {
        await _settings.UpdateZoneSettingsByIdAsync(User, id, request);
        return NoContent();
    }

    /// <summary>
    /// Deletes a ZoneSettings configuration record (Enterprise Admin only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteZoneSettings(string id)
    {
        await _settings.DeleteZoneSettingsAsync(User, id);
        return NoContent();
    }
}
