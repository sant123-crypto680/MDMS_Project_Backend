using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Enterprise-wide configuration and retention settings API (Enterprise Admin only).
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "enterprise")]
public class EnterpriseSettingsController : ControllerBase
{
    private readonly ISettingsService _settings;

    public EnterpriseSettingsController(ISettingsService settings)
    {
        _settings = settings;
    }

    /// <summary>
    /// Retrieves organization-level retention, auto-logout, localization, and notification defaults.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<EnterpriseSettingsDto>> GetEnterpriseSettings()
    {
        return Ok(await _settings.GetEnterpriseSettingsAsync());
    }

    /// <summary>
    /// Updates organization-wide policies/defaults and records an audit entry.
    /// </summary>
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateEnterpriseSettings(string id, [FromBody] UpdateEnterpriseSettingsRequest request)
    {
        await _settings.UpdateEnterpriseSettingsAsync(User, request, id);
        return NoContent();
    }
}
