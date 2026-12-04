using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Data;

namespace MDMS_PRoject_Backend.Controllers;

// PHASE 2: Reports API (Consumption summary & Audit Logs CSV export)
[ApiController]
[Route("api/[controller]")]
public class ReportsController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public ReportsController(ApplicationDbContext context)
    {
        _context = context;
    }

    // GET /api/reports/consumption?zoneId=&billingMonth=
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpGet("consumption")]
    public async Task<IActionResult> GetConsumptionReport([FromQuery] string? zoneId, [FromQuery] string? billingMonth)
    {
        var query = _context.Bills.AsQueryable();

        if (User.IsInRole("zone_admin"))
        {
            var myZoneId = User.FindFirstValue("ZoneId");
            query = query.Where(b => b.ZoneId == myZoneId);
        }
        else if (!string.IsNullOrEmpty(zoneId))
        {
            query = query.Where(b => b.ZoneId == zoneId);
        }

        if (!string.IsNullOrEmpty(billingMonth))
            query = query.Where(b => b.BillingMonth == billingMonth);

        var summary = await query
            .GroupBy(b => new { b.ZoneId, b.BillingMonth })
            .Select(g => new
            {
                g.Key.ZoneId,
                g.Key.BillingMonth,
                TotalBills = g.Count(),
                TotalUnitsKwh = Math.Round(g.Sum(b => b.TotalUnits), 2),
                TotalAmountInr = g.Sum(b => b.Amount)
            })
            .OrderByDescending(x => x.BillingMonth)
            .ToListAsync();

        return Ok(summary);
    }

    // GET /api/reports/audit-logs - Exports audit logs as CSV (Enterprise Admin only)
    [Authorize(Roles = "enterprise")]
    [HttpGet("audit-logs")]
    public async Task<IActionResult> ExportAuditLogsCsv()
    {
        var logs = await _context.AuditLogs.OrderByDescending(a => a.Timestamp).ToListAsync();
        var sb = new StringBuilder();
        sb.AppendLine("Id,Timestamp,UserId,UserName,Action,Resource,Status");
        foreach (var l in logs)
        {
            sb.AppendLine($"\"{l.Id}\",\"{l.Timestamp:O}\",\"{l.UserId}\",\"{l.UserName}\",\"{l.Action}\",\"{l.Resource}\",\"{l.Status}\"");
        }

        return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", "audit_logs.csv");
    }
}
