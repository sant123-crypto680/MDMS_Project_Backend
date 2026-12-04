using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.Common;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class MetersController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly AuditService _audit;

    public MetersController(ApplicationDbContext context, AuditService audit)
    {
        _context = context;
        _audit = audit;
    }

    // GET /api/Meters?ownerId=&zoneId=&status=&isPrimary=&sortBy=installed_desc&page=1&pageSize=10
    [HttpGet]
    public async Task<IActionResult> GetMeters(
        [FromQuery] string? ownerId,
        [FromQuery] string? zoneId,
        [FromQuery] string? status,
        [FromQuery] bool? isPrimary,
        [FromQuery] string? sortBy = "installed_desc",
        [FromQuery] int? page = null,
        [FromQuery] int pageSize = 10)
    {
        var query = _context.Meters
            .Include(m => m.Owner)
            .Include(m => m.Zone)
            .Include(m => m.Tariff)
            .AsQueryable();

        if (!string.IsNullOrEmpty(ownerId))  query = query.Where(m => m.OwnerId == ownerId);
        if (!string.IsNullOrEmpty(zoneId))   query = query.Where(m => m.ZoneId == zoneId);

        // PHASE 2: Enforce role & zone scoping so users only see their own meters and Zone Admins only see their zone
        if (User.IsInRole("end_user"))
        {
            var myUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            query = query.Where(m => m.OwnerId == myUserId);
        }
        else if (User.IsInRole("zone_admin"))
        {
            var myZoneId = User.FindFirstValue("ZoneId");
            query = query.Where(m => m.ZoneId == myZoneId);
        }
        if (!string.IsNullOrEmpty(status))   query = query.Where(m => m.Status.ToLower() == status.ToLower());
        if (isPrimary.HasValue)              query = query.Where(m => m.IsPrimary == isPrimary.Value);

        // ── Sorting ──
        query = sortBy switch
        {
            "installed_asc"  => query.OrderBy(m => m.InstalledOn),
            "reading_desc"   => query.OrderByDescending(m => m.LastReading),
            "reading_asc"    => query.OrderBy(m => m.LastReading),
            _                => query.OrderByDescending(m => m.InstalledOn) // installed_desc (default)
        };

        // ── Pagination (dual-mode) ──
        if (page.HasValue)
        {
            int pg   = Math.Max(1, page.Value);
            int size = Math.Clamp(pageSize, 1, 100);
            int total = await query.CountAsync();
            var items = await query.Skip((pg - 1) * size).Take(size).ToListAsync();
            return Ok(new PagedResult<Meter> { Page = pg, PageSize = size, TotalCount = total, Items = items });
        }

        return Ok(await query.ToListAsync());
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<Meter>> GetMeter(string id)
    {
        var meter = await _context.Meters
            .Include(m => m.Owner)
            .Include(m => m.Zone)
            .Include(m => m.Tariff)
            .FirstOrDefaultAsync(m => m.Id == id);

        if (meter == null) return NotFound();
        if (!User.CanAccessUser(meter.OwnerId, meter.ZoneId))
            return Forbid();

        return meter;
    }

    [Authorize(Roles = "zone_admin,enterprise")] // Only admins can create meters
    [HttpPost]
    public async Task<ActionResult<Meter>> CreateMeter(Meter meter)
    {
        if (string.IsNullOrWhiteSpace(meter.Id))
            meter.Id = $"MTR-{Guid.NewGuid().ToString("N")[..5].ToUpper()}";

        if (await _context.Meters.AnyAsync(m => m.Id.ToLower() == meter.Id.ToLower()))
            return Conflict(new { message = $"Meter ID '{meter.Id}' already exists." });

        if (User.IsZoneAdmin())
        {
            meter.ZoneId = User.GetZoneId() ?? meter.ZoneId;
        }

        // Enforce 1 Owner + 1 Zone business rule
        var owner = await _context.Users.FindAsync(meter.OwnerId);
        if (owner == null)
            return BadRequest(new { message = $"Owner '{meter.OwnerId}' not found." });

        if (owner.ZoneId != meter.ZoneId)
            return BadRequest(new { message = "Meter ZoneId must match the owner's assigned ZoneId." });

        var zone = await _context.Zones.FindAsync(meter.ZoneId);
        if (zone == null)
            return BadRequest(new { message = $"Zone '{meter.ZoneId}' not found." });

        var tariff = await _context.Tariffs.FindAsync(meter.TariffId);
        if (tariff == null)
            return BadRequest(new { message = $"Tariff '{meter.TariffId}' not found." });

        meter.OwnerName = owner.Name;
        meter.ZoneName = zone.Name;
        meter.TariffCategory = tariff.Category;

        _context.Meters.Add(meter);
        owner.MeterCount += 1;
        zone.TotalMeters += 1;

        await _context.SaveChangesAsync();
        await _audit.LogAsync(User, "Created meter", $"Meter {meter.Id} (Owner {owner.Id})");
        return CreatedAtAction(nameof(GetMeter), new { id = meter.Id }, meter);
    }

    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateMeter(string id, Meter meter)
    {
        if (id != meter.Id) return BadRequest("ID mismatch");

        var existing = await _context.Meters.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id);
        if (existing == null) return NotFound();

        if (!User.CanAccessZone(existing.ZoneId))
            return Forbid();

        if (User.IsZoneAdmin())
            meter.ZoneId = existing.ZoneId; // Zone Admin cannot reassign meter to another zone

        var owner = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == meter.OwnerId);
        if (owner == null || owner.ZoneId != meter.ZoneId)
            return BadRequest(new { message = "Meter must belong to one valid owner in the same zone." });

        _context.Entry(meter).State = EntityState.Modified;
        try
        {
            await _context.SaveChangesAsync();
            await _audit.LogAsync(User, "Updated meter", $"Meter {meter.Id}");
        }
        catch (DbUpdateConcurrencyException)
        {
            if (!_context.Meters.Any(e => e.Id == id)) return NotFound();
            throw;
        }

        return NoContent();
    }

    // PHASE 2: PATCH /api/Meters/{id}/status - Soft activate or deactivate a meter
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPatch("{id}/status")]
    public async Task<IActionResult> UpdateMeterStatus(string id, [FromBody] StatusUpdateRequest request)
    {
        var meter = await _context.Meters.FindAsync(id);
        if (meter == null) return NotFound();

        if (User.IsInRole("zone_admin") && meter.ZoneId != User.FindFirstValue("ZoneId"))
            return Forbid();

        meter.Status = request.Status;
        await _context.SaveChangesAsync();
        await _audit.LogAsync(User, $"{request.Status} meter", $"Meter {meter.Id}");
        return Ok(new { meter.Id, meter.Status });
    }

    // PHASE 2: POST /api/Meters/bulk-deactivate - Deactivate multiple meters at once
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPost("bulk-deactivate")]
    public async Task<IActionResult> BulkDeactivateMeters([FromBody] BulkIdsRequest request)
    {
        var query = _context.Meters.Where(m => request.Ids.Contains(m.Id));
        if (User.IsInRole("zone_admin"))
        {
            var myZoneId = User.FindFirstValue("ZoneId");
            query = query.Where(m => m.ZoneId == myZoneId);
        }

        var meters = await query.ToListAsync();
        foreach (var m in meters)
        {
            m.Status = "Deactivated";
        }
        await _context.SaveChangesAsync();
        await _audit.LogAsync(User, "Bulk deactivated meters", $"{meters.Count} meters");
        return Ok(new { deactivatedCount = meters.Count });
    }

    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteMeter(string id)
    {
        var meter = await _context.Meters.FindAsync(id);
        if (meter == null) return NotFound();

        _context.Meters.Remove(meter);
        await _context.SaveChangesAsync();
        return NoContent();
    }
}
