using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Unified Settings API for personal profile/notification preferences, zone alert thresholds, and enterprise policies.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class SettingsController : ControllerBase
{
    private readonly ISettingsService _settings;

    public SettingsController(ISettingsService settings)
    {
        _settings = settings;
    }

    /// <summary>
    /// Returns the authenticated user's profile, language/theme preferences, and persisted email/SMS notification settings.
    /// </summary>
    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile()
    {
        return Ok(await _settings.GetProfileAsync(User));
    }

    /// <summary>
    /// Updates the authenticated user's notification preferences. Contact details are administrator-managed.
    /// </summary>
    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileSettingsRequest request)
    {
        await _settings.UpdateProfileAsync(User, request);
        return Ok(new { message = "Profile updated successfully." });
    }

    /// <summary>
    /// Retrieves threshold and notification settings for the Zone Admin's assigned zone (or selected zone for Enterprise).
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpGet("zone")]
    public async Task<IActionResult> GetZoneSettings([FromQuery] string? zoneId)
    {
        return Ok(await _settings.GetZoneSettingsAsync(User, zoneId));
    }

    /// <summary>
    /// Updates threshold and notification preferences for the permitted zone and writes an audit record.
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPut("zone")]
    public async Task<IActionResult> UpdateZoneSettings([FromBody] UpdateZoneSettingsRequest request)
    {
        return Ok(await _settings.UpdateZoneSettingsAsync(User, request));
    }

    /// <summary>
    /// Retrieves organization-wide Enterprise configuration settings (Enterprise Admin only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpGet("enterprise")]
    public async Task<IActionResult> GetEnterpriseSettings()
    {
        return Ok(await _settings.GetEnterpriseSettingsAsync());
    }

    /// <summary>
    /// Updates organization-wide retention, auto-logout, currency, language, and notification defaults (Enterprise only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPut("enterprise")]
    public async Task<IActionResult> UpdateEnterpriseSettings([FromBody] UpdateEnterpriseSettingsRequest request)
    {
        return Ok(await _settings.UpdateEnterpriseSettingsAsync(User, request));
    }
}
