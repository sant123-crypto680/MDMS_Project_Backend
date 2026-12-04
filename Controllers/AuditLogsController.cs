using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Utils;

namespace MDMS_PRoject_Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "enterprise")] // Only Enterprise Admin can access audit logs
public class AuditLogsController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public AuditLogsController(ApplicationDbContext context)
    {
        _context = context;
    }

    // GET /api/AuditLogs?userId=&action=&resource=&status=&search=&from=&to=&sortBy=date_desc&page=1&pageSize=15
    [HttpGet]
    public async Task<IActionResult> GetAuditLogs(
        [FromQuery] string? userId,
        [FromQuery] string? action,
        [FromQuery] string? resource,
        [FromQuery] string? status,
        [FromQuery] string? search,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? sortBy = "date_desc",
        [FromQuery] int? page = null,
        [FromQuery] int pageSize = 15)
    {
        var query = _context.AuditLogs.AsQueryable();

        if (!string.IsNullOrEmpty(userId))   query = query.Where(a => a.UserId == userId);
        if (!string.IsNullOrEmpty(action))   query = query.Where(a => a.Action.ToLower().Contains(action.ToLower()));
        if (!string.IsNullOrEmpty(resource)) query = query.Where(a => a.Resource != null && a.Resource.ToLower().Contains(resource.ToLower()));
        if (!string.IsNullOrEmpty(status))   query = query.Where(a => a.Status.ToLower() == status.ToLower());
        if (from.HasValue)                   query = query.Where(a => a.Timestamp >= from.Value);
        if (to.HasValue)                     query = query.Where(a => a.Timestamp <= to.Value);
        if (!string.IsNullOrEmpty(search))
        {
            var s = search.ToLower();
            query = query.Where(a =>
                a.Action.ToLower().Contains(s) ||
                (a.UserName != null && a.UserName.ToLower().Contains(s)) ||
                (a.Resource != null && a.Resource.ToLower().Contains(s)));
        }

        query = sortBy switch
        {
            "date_asc"   => query.OrderBy(a => a.Timestamp),
            "action_asc" => query.OrderBy(a => a.Action),
            "user_asc"   => query.OrderBy(a => a.UserName),
            _            => query.OrderByDescending(a => a.Timestamp)
        };

        if (page.HasValue)
            return Ok(await query.ToPagedResultAsync(page.Value, pageSize));

        return Ok(await query.ToListAsync());
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<AuditLog>> GetAuditLog(string id)
    {
        var log = await _context.AuditLogs.FindAsync(id);
        if (log == null) return NotFound();
        return log;
    }

    [HttpPost]
    public async Task<ActionResult<AuditLog>> CreateAuditLog(AuditLog log)
    {
        _context.AuditLogs.Add(log);
        await _context.SaveChangesAsync();
        return CreatedAtAction(nameof(GetAuditLog), new { id = log.Id }, log);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteAuditLog(string id)
    {
        var log = await _context.AuditLogs.FindAsync(id);
        if (log == null) return NotFound();

        _context.AuditLogs.Remove(log);
        await _context.SaveChangesAsync();
        return NoContent();
    }
}
