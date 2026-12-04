using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

// PHASE 2: Reports API (Zone Consumption, Meter Readings, Enterprise Comparison, Audit Logs in JSON/CSV/PDF)
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ReportsController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly IReportPdfService _reports;

    public ReportsController(ApplicationDbContext context, IReportPdfService reports)
    {
        _context = context;
        _reports = reports;
    }

    // Preserved summary endpoint: GET /api/Reports/consumption?zoneId=&billingMonth=
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpGet("consumption")]
    public async Task<IActionResult> GetConsumptionReport([FromQuery] string? zoneId, [FromQuery] string? billingMonth)
    {
        var query = _context.Bills.AsQueryable();

        if (User.IsZoneAdmin())
            zoneId = User.GetZoneId();

        if (!string.IsNullOrEmpty(zoneId))
            query = query.Where(b => b.ZoneId == zoneId);

        if (!string.IsNullOrEmpty(billingMonth))
            query = query.Where(b => b.BillingMonth == billingMonth);

        var rawSummary = await query
            .GroupBy(b => new { b.ZoneId, b.BillingMonth })
            .Select(g => new
            {
                g.Key.ZoneId,
                g.Key.BillingMonth,
                TotalBills = g.Count(),
                TotalUnitsKwh = g.Sum(b => b.TotalUnits),
                TotalAmountInr = g.Sum(b => b.Amount)
            })
            .OrderByDescending(x => x.BillingMonth)
            .ToListAsync();

        var summary = rawSummary.Select(x => new
        {
            x.ZoneId,
            x.BillingMonth,
            x.TotalBills,
            TotalUnitsKwh = Math.Round(x.TotalUnitsKwh, 2),
            x.TotalAmountInr
        }).ToList();

        return Ok(summary);
    }

    // GET /api/Reports/zone-consumption?zoneId=&from=&to=&meterIds=&format=pdf|csv|json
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

    // GET /api/Reports/meter/{meterId}?from=&to=&format=pdf|csv|json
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

    // GET /api/Reports/enterprise-comparison?from=&to=&format=pdf|csv|json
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

    // GET /api/Reports/audit-logs?userId=&action=&resource=&status=&from=&to=&format=csv|pdf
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
