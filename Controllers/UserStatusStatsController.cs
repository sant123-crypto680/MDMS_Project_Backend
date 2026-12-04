using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "enterprise")] // Only Enterprise Admin can view/edit user status stats
public class UserStatusStatsController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly IUserStatsService _stats;

    public UserStatusStatsController(ApplicationDbContext context, IUserStatsService stats)
    {
        _context = context;
        _stats = stats;
    }

    // Dynamically computes active vs. deactivated counts from Users.JoinedOn and Users.DeactivatedOn
    [HttpGet]
    public async Task<ActionResult<IEnumerable<UserStatusStats>>> GetUserStatusStats(
        [FromQuery] int? year,
        [FromQuery] string? group)
    {
        return Ok(await _stats.GetDynamicUserStatusStatsAsync(year, group));
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<UserStatusStats>> GetUserStatusStat(string id)
    {
        var stat = await _context.UserStatusStats.FindAsync(id);
        if (stat == null) return NotFound();
        return stat;
    }

    [HttpPost]
    public async Task<ActionResult<UserStatusStats>> CreateUserStatusStat(UserStatusStats stat)
    {
        _context.UserStatusStats.Add(stat);
        await _context.SaveChangesAsync();
        return CreatedAtAction(nameof(GetUserStatusStat), new { id = stat.Id }, stat);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateUserStatusStat(string id, UserStatusStats stat)
    {
        if (id != stat.Id) return BadRequest("ID mismatch");

        _context.Entry(stat).State = EntityState.Modified;
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            if (!_context.UserStatusStats.Any(e => e.Id == id)) return NotFound();
            throw;
        }

        return NoContent();
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteUserStatusStat(string id)
    {
        var stat = await _context.UserStatusStats.FindAsync(id);
        if (stat == null) return NotFound();

        _context.UserStatusStats.Remove(stat);
        await _context.SaveChangesAsync();
        return NoContent();
    }
}
