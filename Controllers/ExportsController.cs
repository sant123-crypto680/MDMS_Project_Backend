using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Role-scoped CSV export endpoints protected against CSV formula injection (=, +, -, @).
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "zone_admin,enterprise")]
public class ExportsController : ControllerBase
{
    private readonly IDataTransferService _transfer;
    private readonly IReportPdfService _reports;

    public ExportsController(IDataTransferService transfer, IReportPdfService reports)
    {
        _transfer = transfer;
        _reports = reports;
    }

    /// <summary>
    /// Exports permitted meter records as a formula-safe CSV matching the caller's active filters and zone scope.
    /// </summary>
    [HttpGet("meters")]
    public async Task<IActionResult> ExportMeters(
        [FromQuery] string? status,
        [FromQuery] string? zoneId,
        [FromQuery] string? search)
    {
        var (bytes, fileName) = await _transfer.ExportMetersCsvAsync(User, status, zoneId, search);
        return File(bytes, "text/csv", fileName);
    }

    /// <summary>
    /// Exports filtered audit log entries as a formula-safe CSV (Enterprise Admin only).
    /// </summary>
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

    /// <summary>
    /// Exports reading-derived zone consumption statistics as CSV for the caller's permitted zone and date range.
    /// </summary>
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
