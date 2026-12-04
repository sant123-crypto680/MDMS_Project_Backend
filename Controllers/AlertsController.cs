using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.Common;
using MDMS_PRoject_Backend.Services;
using MDMS_PRoject_Backend.Utils;

namespace MDMS_PRoject_Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class AlertsController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly AuditService _audit;

    public AlertsController(ApplicationDbContext context, AuditService audit)
    {
        _context = context;
        _audit = audit;
    }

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
        var query = _context.Alerts.Include(a => a.Zone).Include(a => a.Meter).AsQueryable();

        // Enforce role/zone scoping
        if (User.IsZoneAdmin())
        {
            zoneId = User.GetZoneId();
        }
        else if (User.IsEndUser())
        {
            var myUserId = User.GetUserId();
            var myMeterIds = _context.Meters.Where(m => m.OwnerId == myUserId).Select(m => m.Id);
            var myZoneId = User.GetZoneId();
            query = query.Where(a => (a.MeterId != null && myMeterIds.Contains(a.MeterId)) || a.ZoneId == myZoneId);
        }

        if (!string.IsNullOrEmpty(zoneId))   query = query.Where(a => a.ZoneId == zoneId);
        if (!string.IsNullOrEmpty(meterId))  query = query.Where(a => a.MeterId == meterId);
        if (!string.IsNullOrEmpty(severity)) query = query.Where(a => a.Severity.ToLower() == severity.ToLower());
        if (!string.IsNullOrEmpty(status))   query = query.Where(a => a.Status.ToLower() == status.ToLower());
        if (!string.IsNullOrEmpty(search))
        {
            var s = search.ToLower();
            query = query.Where(a => a.Message.ToLower().Contains(s) || a.Type.ToLower().Contains(s));
        }

        query = sortBy switch
        {
            "date_asc"     => query.OrderBy(a => a.CreatedAt),
            "severity_asc" => query.OrderBy(a => a.Severity),
            _              => query.OrderByDescending(a => a.CreatedAt)
        };

        if (page.HasValue)
            return Ok(await query.ToPagedResultAsync(page.Value, pageSize));

        return Ok(await query.ToListAsync());
    }

    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPatch("{id}/status")]
    public async Task<IActionResult> UpdateAlertStatus(string id, [FromBody] StatusUpdateRequest request)
    {
        var alert = await _context.Alerts.FindAsync(id);
        if (alert == null) return NotFound();
        if (!User.CanAccessZone(alert.ZoneId)) return Forbid();

        alert.Status = request.Status;
        await _context.SaveChangesAsync();
        await _audit.LogAsync(User, $"Alert {request.Status}", $"Alert {alert.Id}");
        return Ok(new { alert.Id, alert.Status });
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<Alert>> GetAlert(string id)
    {
        var alert = await _context.Alerts
            .Include(a => a.Zone)
            .Include(a => a.Meter)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (alert == null) return NotFound();

        if (User.IsZoneAdmin() && alert.ZoneId != User.GetZoneId())
            return Forbid();

        if (User.IsEndUser())
        {
            var myUserId = User.GetUserId();
            var ownsMeter = alert.MeterId != null && await _context.Meters.AnyAsync(m => m.Id == alert.MeterId && m.OwnerId == myUserId);
            if (!ownsMeter && alert.ZoneId != User.GetZoneId())
                return Forbid();
        }

        return alert;
    }

    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPost]
    public async Task<ActionResult<Alert>> CreateAlert(Alert alert)
    {
        if (User.IsZoneAdmin())
            alert.ZoneId = User.GetZoneId() ?? alert.ZoneId;

        _context.Alerts.Add(alert);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(User, "Created alert", $"Alert {alert.Id}");
        return CreatedAtAction(nameof(GetAlert), new { id = alert.Id }, alert);
    }

    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateAlert(string id, Alert alert)
    {
        if (id != alert.Id) return BadRequest("ID mismatch");

        var existing = await _context.Alerts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id);
        if (existing == null) return NotFound();

        if (!User.CanAccessZone(existing.ZoneId))
            return Forbid();

        if (User.IsZoneAdmin())
            alert.ZoneId = existing.ZoneId;

        _context.Entry(alert).State = EntityState.Modified;
        try
        {
            await _context.SaveChangesAsync();
            await _audit.LogAsync(User, "Updated alert", $"Alert {alert.Id} ({alert.Status})");
        }
        catch (DbUpdateConcurrencyException)
        {
            if (!_context.Alerts.Any(e => e.Id == id)) return NotFound();
            throw;
        }

        return NoContent();
    }

    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteAlert(string id)
    {
        var alert = await _context.Alerts.FindAsync(id);
        if (alert == null) return NotFound();

        _context.Alerts.Remove(alert);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(User, "Deleted alert", $"Alert {alert.Id}");
        return NoContent();
    }
}
