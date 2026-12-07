using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Downloadable PDF, CSV, and JSON report endpoints (Zone Consumption, Meter-Specific, Enterprise Comparison, Audit Logs).
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ReportsController : ControllerBase
{
    private readonly IReportPdfService _reports;

    public ReportsController(IReportPdfService reports)
    {
        _reports = reports;
    }

    /// <summary>
    /// Returns a monthly zone-by-zone consumption and revenue summary from billed usage within zone scope.
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpGet("consumption")]
    public async Task<IActionResult> GetConsumptionReport([FromQuery] string? zoneId, [FromQuery] string? billingMonth)
    {
        return Ok(await _reports.GetConsumptionSummaryAsync(User, zoneId, billingMonth));
    }

    /// <summary>
    /// Generates a Zone Consumption report in PDF, CSV, or JSON across selected meters and date range within zone scope.
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpGet("zone-consumption")]
    public async Task<IActionResult> GetZoneConsumptionReport(
        [FromQuery] string? zoneId,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] List<string>? meterIds,
        [FromQuery] string format = "pdf")
    {
        var payload = await _reports.GenerateZoneConsumptionReportAsync(User, zoneId, from, to, meterIds, format);
        return payload.FileBytes != null
            ? File(payload.FileBytes, payload.ContentType, payload.FileName)
            : Ok(payload.JsonData);
    }

    /// <summary>
    /// Generates a Meter-Specific readings and consumption report in PDF, CSV, or JSON after checking ownership/zone access.
    /// </summary>
    [HttpGet("meter/{meterId}")]
    public async Task<IActionResult> GetMeterReport(
        string meterId,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string format = "pdf")
    {
        var payload = await _reports.GenerateMeterReportAsync(User, meterId, from, to, format);
        return payload.FileBytes != null
            ? File(payload.FileBytes, payload.ContentType, payload.FileName)
            : Ok(payload.JsonData);
    }

    /// <summary>
    /// Generates an organization-wide cross-zone comparison report in PDF, CSV, or JSON (Enterprise Admin only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpGet("enterprise-comparison")]
    public async Task<IActionResult> GetEnterpriseComparison(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string format = "pdf")
    {
        var payload = await _reports.GenerateEnterpriseComparisonReportAsync(from, to, format);
        return payload.FileBytes != null
            ? File(payload.FileBytes, payload.ContentType, payload.FileName)
            : Ok(payload.JsonData);
    }

    /// <summary>
    /// Exports filtered audit logs as downloadable CSV or PDF (Enterprise Admin only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpGet("audit-logs")]
    public async Task<IActionResult> ExportAuditLogs(
        [FromQuery] string? userId,
        [FromQuery] string? action,
        [FromQuery] string? resource,
        [FromQuery] string? status,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string format = "csv")
    {
        var payload = await _reports.GenerateAuditLogsReportAsync(userId, action, resource, status, from, to, format);
        return File(payload.FileBytes!, payload.ContentType, payload.FileName);
    }
}
