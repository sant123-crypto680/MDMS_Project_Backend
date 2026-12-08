using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Dynamic reading-derived analytics endpoints (Day 24h, Week 7d, Month Week 1-5, Year 12m, and Enterprise Heat-Map).
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class AnalyticsController : ControllerBase
{
    private readonly IAnalyticsService _analytics;

    public AnalyticsController(IAnalyticsService analytics)
    {
        _analytics = analytics;
    }

    /// <summary>
    /// Aggregates live MeterReadings into Day (24h), Week (7d), Month (Week 1-5), or Year (12m) buckets
    /// filtered by user, zone, or enterprise scope.
    /// </summary>
    // GET /api/Analytics/consumption?scope=user|zone|enterprise&scopeId=&range=day|week|month|year&date=
    [HttpGet("consumption")]
    public async Task<IActionResult> GetConsumption(
        [FromQuery] string scope = "user",
        [FromQuery] string? scopeId = null,
        [FromQuery] string range = "month",
        [FromQuery] DateTime? date = null)
    {
        return Ok(await _analytics.GetConsumptionChartAsync(User, scope, scopeId, range, date));
    }

    /// <summary>
    /// Returns reading-derived time-series consumption metrics for a specific meter after checking owner/zone access.
    /// </summary>
    // GET /api/Analytics/meter/{meterId}?range=day|week|month|year&date=
    [HttpGet("meter/{meterId}")]
    public async Task<IActionResult> GetMeterConsumption(
        string meterId,
        [FromQuery] string range = "month",
        [FromQuery] DateTime? date = null)
    {
        return Ok(await _analytics.GetMeterChartAsync(User, meterId, range, date));
    }

    /// <summary>
    /// Computes organization-wide zone consumption totals and normalized heat-map intensity percentages (Enterprise only).
    /// </summary>
    // GET /api/Analytics/enterprise-heatmap?period=month|year
    [Authorize(Roles = "enterprise")]
    [HttpGet("enterprise-heatmap")]
    public async Task<IActionResult> GetEnterpriseHeatMap([FromQuery] string period = "month")
    {
        return Ok(await _analytics.GetEnterpriseHeatMapAsync(period));
    }
}
