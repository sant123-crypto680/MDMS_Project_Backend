using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.Common;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Manages operational meter/zone alerts with role- and zone-scoped read/write access.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class AlertsController : ControllerBase
{
    private readonly IAlertService _alerts;

    public AlertsController(IAlertService alerts)
    {
        _alerts = alerts;
    }

    /// <summary>
    /// Searches, filters, sorts, and paginates alerts on the server within the caller's permitted scope
    /// (End-user: own meters/zone; Zone Admin: assigned zone; Enterprise: all zones).
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAlerts(
        [FromQuery] string? zoneId,
        [FromQuery] string? meterId,
        [FromQuery] string? severity,
        [FromQuery] string? status,
        [FromQuery] string? search,
        [FromQuery] string? sortBy = "date_desc",
        [FromQuery] int? page = null,
        [FromQuery] int pageSize = 15)
    {
        return Ok(await _alerts.GetAlertsAsync(User, zoneId, meterId, severity, status, search, sortBy, page, pageSize));
    }

    /// <summary>
    /// Returns a single alert by ID after verifying the caller owns the meter or manages its zone.
    /// </summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<AlertDto>> GetAlert(string id)
    {
        return Ok(await _alerts.GetAlertByIdAsync(User, id));
    }

    /// <summary>
    /// Creates a new alert record within the Zone Admin's assigned zone (or any zone for Enterprise) and writes an audit entry.
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPost]
    public async Task<ActionResult<AlertDto>> CreateAlert([FromBody] CreateAlertRequest request)
    {
        var created = await _alerts.CreateAlertAsync(User, request);
        return CreatedAtAction(nameof(GetAlert), new { id = created.Id }, created);
    }

    /// <summary>
    /// Updates an existing alert after validating zone scope and meter-zone ownership; logs change to audit trail.
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateAlert(string id, [FromBody] UpdateAlertRequest request)
    {
        await _alerts.UpdateAlertAsync(User, id, request);
        return NoContent();
    }

    /// <summary>
    /// Updates alert lifecycle status (Pending, Acknowledged, Resolved) within permitted zone scope and audits the transition.
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPatch("{id}/status")]
    public async Task<IActionResult> UpdateAlertStatus(string id, [FromBody] StatusUpdateRequest request)
    {
        return Ok(await _alerts.UpdateAlertStatusAsync(User, id, request.Status));
    }

    /// <summary>
    /// Permanently deletes an alert record (Enterprise Admin only) and logs the deletion.
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteAlert(string id)
    {
        await _alerts.DeleteAlertAsync(User, id);
        return NoContent();
    }
}
