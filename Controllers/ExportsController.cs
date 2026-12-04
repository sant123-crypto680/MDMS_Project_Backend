using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Services;
using MDMS_PRoject_Backend.Utils;

namespace MDMS_PRoject_Backend.Controllers;

// PHASE 2: CSV Export endpoints (with zone scoping and CSV formula-injection protection)
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "zone_admin,enterprise")]
public class ExportsController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly IReportPdfService _reports;

    public ExportsController(ApplicationDbContext context, IReportPdfService reports)
    {
        _context = context;
        _reports = reports;
    }

    // GET /api/Exports/meters?status=&zoneId=&search=
    [HttpGet("meters")]
    public async Task<IActionResult> ExportMeters(
        [FromQuery] string? status,
        [FromQuery] string? zoneId,
        [FromQuery] string? search)
    {
        var query = _context.Meters.AsQueryable();

        if (User.IsZoneAdmin())
            zoneId = User.GetZoneId();

        if (!string.IsNullOrEmpty(zoneId))
            query = query.Where(m => m.ZoneId == zoneId);

        if (!string.IsNullOrEmpty(status))
            query = query.Where(m => m.Status.ToLower() == status.ToLower());

        if (!string.IsNullOrEmpty(search))
        {
            var s = search.ToLower();
            query = query.Where(m => m.Id.ToLower().Contains(s) || (m.OwnerName != null && m.OwnerName.ToLower().Contains(s)));
        }

        var meters = await query.OrderBy(m => m.Id).ToListAsync();

        var sb = new StringBuilder();
        sb.AppendLine("Id,OwnerId,OwnerName,ZoneId,ZoneName,TariffCategory,Status,LastReading");
        foreach (var m in meters)
        {
            sb.AppendLine($"{CsvHelperUtils.SafeCsv(m.Id)},{CsvHelperUtils.SafeCsv(m.OwnerId)},{CsvHelperUtils.SafeCsv(m.OwnerName)},{CsvHelperUtils.SafeCsv(m.ZoneId)},{CsvHelperUtils.SafeCsv(m.ZoneName)},{CsvHelperUtils.SafeCsv(m.TariffCategory)},{CsvHelperUtils.SafeCsv(m.Status)},{m.LastReading}");
        }

        return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", "meters_export.csv");
    }

    // GET /api/Exports/audit-logs?userId=&action=&resource=&status=&from=&to=
    [Authorize(Roles = "enterprise")]
    [HttpGet("audit-logs")]
    public async Task<IActionResult> ExportAuditLogs(
        [FromQuery] string? userId,
        [FromQuery] string? action,
        [FromQuery] string? resource,
        [FromQuery] string? status,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to)
    {
        var payload = await _reports.GenerateAuditLogsReportAsync(userId, action, resource, status, from, to, "csv");
        return File(payload.FileBytes!, payload.ContentType, payload.FileName);
    }

    // GET /api/Exports/reports?zoneId=&from=&to=&meterIds=
    [HttpGet("reports")]
    public async Task<IActionResult> ExportConsumptionReportCsv(
        [FromQuery] string? zoneId,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] List<string>? meterIds)
    {
        var payload = await _reports.GenerateZoneConsumptionReportAsync(User, zoneId, from, to, meterIds, "csv");
        return File(payload.FileBytes!, payload.ContentType, payload.FileName);
    }
}
