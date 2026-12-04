using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Data;

namespace MDMS_PRoject_Backend.Controllers;

// PHASE 2: CSV Export endpoints (with zone scoping and CSV formula-injection protection)
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "zone_admin,enterprise")]
public class ExportsController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public ExportsController(ApplicationDbContext context)
    {
        _context = context;
    }

    // GET /api/exports/meters?status=&zoneId=
    [HttpGet("meters")]
    public async Task<IActionResult> ExportMeters([FromQuery] string? status, [FromQuery] string? zoneId)
    {
        var query = _context.Meters.AsQueryable();

        if (User.IsInRole("zone_admin"))
        {
            var myZoneId = User.FindFirstValue("ZoneId");
            query = query.Where(m => m.ZoneId == myZoneId);
        }
        else if (!string.IsNullOrEmpty(zoneId))
        {
            query = query.Where(m => m.ZoneId == zoneId);
        }

        if (!string.IsNullOrEmpty(status))
            query = query.Where(m => m.Status.ToLower() == status.ToLower());

        var meters = await query.OrderBy(m => m.Id).ToListAsync();

        var sb = new StringBuilder();
        sb.AppendLine("Id,OwnerId,OwnerName,ZoneId,ZoneName,TariffCategory,Status,LastReading");
        foreach (var m in meters)
        {
            sb.AppendLine($"{SafeCsv(m.Id)},{SafeCsv(m.OwnerId)},{SafeCsv(m.OwnerName)},{SafeCsv(m.ZoneId)},{SafeCsv(m.ZoneName)},{SafeCsv(m.TariffCategory)},{SafeCsv(m.Status)},{m.LastReading}");
        }

        return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", "meters_export.csv");
    }

    // Prevents Excel CSV formula injection (=, +, -, @)
    private static string SafeCsv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var clean = value.Replace("\"", "\"\"");
        if (clean.StartsWith('=') || clean.StartsWith('+') || clean.StartsWith('-') || clean.StartsWith('@'))
            clean = "'" + clean;
        return $"\"{clean}\"";
    }
}
