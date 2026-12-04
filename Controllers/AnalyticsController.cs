using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Dynamic reading-derived analytics endpoints (Day 24h, Week 7d, Month Week 1-5, Year 12m, and Heat-Map).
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

    // GET /api/Analytics/meter/{meterId}?range=day|week|month|year&date=
    [HttpGet("meter/{meterId}")]
    public async Task<IActionResult> GetMeterConsumption(
        string meterId,
        [FromQuery] string range = "month",
        [FromQuery] DateTime? date = null)
    {
        return Ok(await _analytics.GetMeterChartAsync(User, meterId, range, date));
    }

    // Extra (PDF 1 §3.13): GET /api/Analytics/enterprise-heatmap?period=month|year
    [Authorize(Roles = "enterprise")]
    [HttpGet("enterprise-heatmap")]
    public async Task<IActionResult> GetEnterpriseHeatMap([FromQuery] string period = "month")
    {
        return Ok(await _analytics.GetEnterpriseHeatMapAsync(period));
    }
}
