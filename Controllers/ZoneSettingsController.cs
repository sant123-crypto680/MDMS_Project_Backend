using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "zone_admin,enterprise")] // End users cannot view or modify zone settings
public class ZoneSettingsController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly AuditService _audit;

    public ZoneSettingsController(ApplicationDbContext context, AuditService audit)
    {
        _context = context;
        _audit = audit;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<ZoneSettings>>> GetZoneSettings([FromQuery] string? zoneId)
    {
        var query = _context.ZoneSettings.Include(s => s.Zone).AsQueryable();

        if (User.IsZoneAdmin())
            zoneId = User.GetZoneId();

        if (!string.IsNullOrEmpty(zoneId))
        {
            query = query.Where(s => s.ZoneId == zoneId);
        }
        return await query.ToListAsync();
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<ZoneSettings>> GetZoneSettingsById(string id)
    {
        var settings = await _context.ZoneSettings.Include(s => s.Zone).FirstOrDefaultAsync(s => s.Id == id);
        if (settings == null) return NotFound();
        if (!User.CanAccessZone(settings.ZoneId))
            return Forbid();

        return settings;
    }

    [Authorize(Roles = "enterprise")]
    [HttpPost]
    public async Task<ActionResult<ZoneSettings>> CreateZoneSettings(ZoneSettings settings)
    {
        _context.ZoneSettings.Add(settings);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(User, "Created zone settings", $"ZoneSettings {settings.Id}");
        return CreatedAtAction(nameof(GetZoneSettingsById), new { id = settings.Id }, settings);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateZoneSettings(string id, ZoneSettings settings)
    {
        if (id != settings.Id) return BadRequest("ID mismatch");

        var existing = await _context.ZoneSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        if (existing == null) return NotFound();
        if (!User.CanAccessZone(existing.ZoneId))
            return Forbid();

        if (User.IsZoneAdmin())
            settings.ZoneId = existing.ZoneId;

        _context.Entry(settings).State = EntityState.Modified;
        try
        {
            await _context.SaveChangesAsync();
            await _audit.LogAsync(User, "Updated zone settings", $"Zone {settings.ZoneId}");
        }
        catch (DbUpdateConcurrencyException)
        {
            if (!_context.ZoneSettings.Any(e => e.Id == id)) return NotFound();
            throw;
        }

        return NoContent();
    }

    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteZoneSettings(string id)
    {
        var settings = await _context.ZoneSettings.FindAsync(id);
        if (settings == null) return NotFound();

        _context.ZoneSettings.Remove(settings);
        await _context.SaveChangesAsync();
        return NoContent();
    }
}
