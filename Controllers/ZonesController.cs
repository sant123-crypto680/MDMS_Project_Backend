using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.Common;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "zone_admin,enterprise")] // End users cannot access zone management endpoints
public class ZonesController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly AuditService _audit;

    public ZonesController(ApplicationDbContext context, AuditService audit)
    {
        _context = context;
        _audit = audit;
    }

    // PHASE 2: Server-side search, filter, sort, and pagination + zone scoping for zone_admin
    [HttpGet]
    public async Task<IActionResult> GetZones(
        [FromQuery] string? status,
        [FromQuery] string? search,
        [FromQuery] string? sortBy = "name_asc",
        [FromQuery] int? page = null,
        [FromQuery] int pageSize = 10)
    {
        var query = _context.Zones.Include(z => z.Admin).Include(z => z.Settings).AsQueryable();

        // PHASE 2: Resource scoping - Zone Admin can only see their own assigned zone
        if (User.IsInRole("zone_admin"))
        {
            var myZoneId = User.FindFirstValue("ZoneId");
            query = query.Where(z => z.Id == myZoneId);
        }

        if (!string.IsNullOrEmpty(status))
            query = query.Where(z => z.Status.ToLower() == status.ToLower());

        if (!string.IsNullOrEmpty(search))
        {
            var s = search.ToLower();
            query = query.Where(z => z.Name.ToLower().Contains(s) || (z.Location != null && z.Location.ToLower().Contains(s)));
        }

        query = sortBy switch
        {
            "name_desc"   => query.OrderByDescending(z => z.Name),
            "meters_desc" => query.OrderByDescending(z => z.TotalMeters),
            _             => query.OrderBy(z => z.Name)
        };

        if (page.HasValue)
        {
            int pg = Math.Max(1, page.Value);
            int size = Math.Clamp(pageSize, 1, 100);
            int total = await query.CountAsync();
            var items = await query.Skip((pg - 1) * size).Take(size).ToListAsync();
            return Ok(new PagedResult<Zone> { Page = pg, PageSize = size, TotalCount = total, Items = items });
        }

        return Ok(await query.ToListAsync());
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<Zone>> GetZone(string id)
    {
        // PHASE 2: Zone Admin cannot view another zone by changing the ID in the URL
        if (User.IsInRole("zone_admin") && User.FindFirstValue("ZoneId") != id)
            return Forbid();

        var zone = await _context.Zones
            .Include(z => z.Admin)
            .Include(z => z.Settings)
            .FirstOrDefaultAsync(z => z.Id == id);

        if (zone == null) return NotFound();
        return zone;
    }

    [Authorize(Roles = "enterprise")] // Only Enterprise Admin can create a new zone
    [HttpPost]
    public async Task<ActionResult<Zone>> CreateZone(Zone zone)
    {
        _context.Zones.Add(zone);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(User, "Created zone", $"Zone {zone.Id} ({zone.Name})");
        return CreatedAtAction(nameof(GetZone), new { id = zone.Id }, zone);
    }
    // GET: api/Zones/ZN-002/customers
[HttpGet("{zoneId}/customers")]
public async Task<IActionResult> GetZoneCustomers(string zoneId)
{
    // Check whether the requested zone exists
    var zoneExists = await _context.Zones
        .AnyAsync(z => z.Id == zoneId);

    if (!zoneExists)
    {
        return NotFound($"Zone with ID {zoneId} not found.");
    }

    // Get all customers belonging to this zone
    var customers = await _context.Users
        .Where(u => u.ZoneId == zoneId && u.Role == "end_user")
        .Select(u => new
        {
            u.Id,
            u.Name,
            u.Email,
            u.Phone,
            u.Address,
            u.Status,
            u.ZoneId,
            u.ZoneName,
            u.JoinedOn,
            u.MeterCount
        })
        .ToListAsync();

    return Ok(customers);
}

    [Authorize(Roles = "enterprise")] // Only Enterprise Admin can update a zone
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateZone(string id, Zone zone)
    {
        if (id != zone.Id) return BadRequest("ID mismatch");

        _context.Entry(zone).State = EntityState.Modified;
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            if (!_context.Zones.Any(e => e.Id == id)) return NotFound();
            throw;
        }

        return NoContent();
    }

    // PHASE 2: PATCH /api/Zones/{id}/status - Soft activate or deactivate a zone (Enterprise Admin only)
    [Authorize(Roles = "enterprise")]
    [HttpPatch("{id}/status")]
    public async Task<IActionResult> UpdateZoneStatus(string id, [FromBody] StatusUpdateRequest request)
    {
        var zone = await _context.Zones.FindAsync(id);
        if (zone == null) return NotFound();

        zone.Status = request.Status;
        await _context.SaveChangesAsync();
        await _audit.LogAsync(User, $"{request.Status} zone", $"Zone {zone.Id}");
        return Ok(new { zone.Id, zone.Status, affectedMeters = zone.TotalMeters });
    }

    [Authorize(Roles = "enterprise")] // Only Enterprise Admin can delete a zone
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteZone(string id)
    {
        var zone = await _context.Zones.FindAsync(id);
        if (zone == null) return NotFound();

        _context.Zones.Remove(zone);
        await _context.SaveChangesAsync();
        return NoContent();
    }
}
