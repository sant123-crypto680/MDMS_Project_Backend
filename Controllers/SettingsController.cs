using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

// PHASE 2: Unified Settings API (/api/Settings/profile, /zone, /enterprise)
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

    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile()
    {
        return Ok(await _settings.GetProfileAsync(User));
    }

    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileSettingsRequest request)
    {
        await _settings.UpdateProfileAsync(User, request);
        return Ok(new { message = "Profile updated successfully." });
    }

    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpGet("zone")]
    public async Task<IActionResult> GetZoneSettings([FromQuery] string? zoneId)
    {
        return Ok(await _settings.GetZoneSettingsAsync(User, zoneId));
    }

    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPut("zone")]
    public async Task<IActionResult> UpdateZoneSettings([FromBody] UpdateZoneSettingsRequest request)
    {
        return Ok(await _settings.UpdateZoneSettingsAsync(User, request));
    }

    [Authorize(Roles = "enterprise")]
    [HttpGet("enterprise")]
    public async Task<IActionResult> GetEnterpriseSettings()
    {
        return Ok(await _settings.GetEnterpriseSettingsAsync());
    }

    [Authorize(Roles = "enterprise")]
    [HttpPut("enterprise")]
    public async Task<IActionResult> UpdateEnterpriseSettings([FromBody] UpdateEnterpriseSettingsRequest request)
    {
        return Ok(await _settings.UpdateEnterpriseSettingsAsync(User, request));
    }
}
