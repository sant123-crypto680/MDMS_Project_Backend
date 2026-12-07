using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Aggregated single-roundtrip dashboard and geographical map APIs for End-User, Zone Admin, and Enterprise roles.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class DashboardController : ControllerBase
{
    private readonly IDashboardService _dashboard;

    public DashboardController(IDashboardService dashboard)
    {
        _dashboard = dashboard;
    }

    /// <summary>
    /// Returns meters, latest bill, outstanding balance, payment summary, alerts, and reading-derived chart for a customer.
    /// </summary>
    [Authorize(Roles = "end_user,zone_admin,enterprise")]
    [HttpGet("end-user/{userId}")]
    public async Task<ActionResult<EndUserDashboardDto>> GetEndUserDashboard(string userId, [FromQuery] string range = "month")
    {
        return Ok(await _dashboard.GetEndUserDashboardAsync(User, userId, range));
    }

    /// <summary>
    /// Returns zone meter health, financials, alert counts, and live reading trends for the permitted zone.
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpGet("zone/{zoneId}")]
    public async Task<ActionResult<ZoneAdminDashboardDto>> GetZoneAdminDashboard(string zoneId, [FromQuery] string range = "month")
    {
        return Ok(await _dashboard.GetZoneAdminDashboardAsync(User, zoneId, range));
    }

    /// <summary>
    /// Returns organization-wide KPIs, zone performance breakdown, and recent critical alerts (Enterprise only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpGet("enterprise")]
    public async Task<ActionResult<EnterpriseDashboardDto>> GetEnterpriseDashboard()
    {
        return Ok(await _dashboard.GetEnterpriseDashboardAsync());
    }

    /// <summary>
    /// Returns zone coordinates, customer counts, monthly consumption, and critical alerts for Google Maps/Leaflet markers.
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpGet("enterprise-map")]
    public async Task<IActionResult> GetEnterpriseMap()
    {
        return Ok(await _dashboard.GetEnterpriseMapAsync(User));
    }
}
