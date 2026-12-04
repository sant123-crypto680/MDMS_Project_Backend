using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.Common;

namespace MDMS_PRoject_Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class MeterReadingsController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public MeterReadingsController(ApplicationDbContext context)
    {
        _context = context;
    }

    // GET /api/MeterReadings?meterId=&granularity=&from=&to=&page=1&pageSize=24
    [HttpGet]
    public async Task<IActionResult> GetMeterReadings(
        [FromQuery] string? meterId,
        [FromQuery] string? granularity,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int? page = null,
        [FromQuery] int pageSize = 24)
    {
        var query = _context.MeterReadings.AsQueryable();

        // Scope readings by role/zone
        if (User.IsEndUser())
        {
            var myUserId = User.GetUserId();
            var myMeterIds = _context.Meters.Where(m => m.OwnerId == myUserId).Select(m => m.Id);
            query = query.Where(r => myMeterIds.Contains(r.MeterId));
        }
        else if (User.IsZoneAdmin())
        {
            var myZoneId = User.GetZoneId();
            var zoneMeterIds = _context.Meters.Where(m => m.ZoneId == myZoneId).Select(m => m.Id);
            query = query.Where(r => zoneMeterIds.Contains(r.MeterId));
        }

        if (!string.IsNullOrEmpty(meterId))     query = query.Where(r => r.MeterId == meterId);
        if (!string.IsNullOrEmpty(granularity)) query = query.Where(r => r.Granularity.ToLower() == granularity.ToLower());
        if (from.HasValue)                      query = query.Where(r => r.Timestamp >= from.Value);
        if (to.HasValue)                        query = query.Where(r => r.Timestamp <= to.Value);

        query = query.OrderByDescending(r => r.Timestamp);

        // ── Pagination (dual-mode, default pageSize=24 for hourly data) ──
        if (page.HasValue)
        {
            int pg   = Math.Max(1, page.Value);
            int size = Math.Clamp(pageSize, 1, 200);
            int total = await query.CountAsync();
            var items = await query.Skip((pg - 1) * size).Take(size).ToListAsync();
            return Ok(new PagedResult<MeterReading> { Page = pg, PageSize = size, TotalCount = total, Items = items });
        }

        return Ok(await query.ToListAsync());
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<MeterReading>> GetMeterReading(string id)
    {
        var reading = await _context.MeterReadings.Include(r => r.Meter).FirstOrDefaultAsync(r => r.Id == id);
        if (reading == null) return NotFound();
        if (reading.Meter != null && !User.CanAccessUser(reading.Meter.OwnerId, reading.Meter.ZoneId))
            return Forbid();

        return reading;
    }

    [Authorize(Roles = "enterprise")] // Live telemetry ingestion is Phase 3
    [HttpPost]
    public async Task<ActionResult<MeterReading>> CreateMeterReading(MeterReading reading)
    {
        _context.MeterReadings.Add(reading);
        await _context.SaveChangesAsync();
        return CreatedAtAction(nameof(GetMeterReading), new { id = reading.Id }, reading);
    }

    [Authorize(Roles = "enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateMeterReading(string id, MeterReading reading)
    {
        if (id != reading.Id) return BadRequest("ID mismatch");

        _context.Entry(reading).State = EntityState.Modified;
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            if (!_context.MeterReadings.Any(e => e.Id == id)) return NotFound();
            throw;
        }

        return NoContent();
    }

    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteMeterReading(string id)
    {
        var reading = await _context.MeterReadings.FindAsync(id);
        if (reading == null) return NotFound();

        _context.MeterReadings.Remove(reading);
        await _context.SaveChangesAsync();
        return NoContent();
    }
}
