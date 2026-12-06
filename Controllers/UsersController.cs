using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.Common;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
public class UsersController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly AuditService _audit;

    public UsersController(ApplicationDbContext context, AuditService audit)
    {
        _context = context;
        _audit = audit;
    }

    // GET /api/Users/demo-users — returns the 3 known demo accounts (fetched live from DB)
    [AllowAnonymous] // Public so the login page can show demo quick-login buttons
    [HttpGet("demo-users")]
    public async Task<ActionResult<IEnumerable<User>>> GetDemoUsers()
    {
        var ids = new[] { "USR-001", "USR-002", "USR-006" };
        var users = await _context.Users
            .Include(u => u.Zone)
            .Include(u => u.Meters)
            .Where(u => ids.Contains(u.Id))
            .OrderBy(u => u.Id)
            .ToListAsync();
        return Ok(users);
    }

    // PHASE 2: Server-side search, filter, sort, and pagination + zone scoping for zone_admin
    [Authorize(Roles = "zone_admin,enterprise")] // Only admins can list all users
    [HttpGet]
    public async Task<IActionResult> GetUsers(
        [FromQuery] string? role,
        [FromQuery] string? zoneId,
        [FromQuery] string? status,
        [FromQuery] string? search,
        [FromQuery] string? sortBy = "name_asc",
        [FromQuery] int? page = null,
        [FromQuery] int pageSize = 10)
    {
        var query = _context.Users.Include(u => u.Zone).AsQueryable();

        // PHASE 2: Zone Admin can only view users in their own assigned zone
        if (User.IsInRole("zone_admin"))
        {
            var myZoneId = User.FindFirstValue("ZoneId");
            query = query.Where(u => u.ZoneId == myZoneId);
        }
        else if (!string.IsNullOrEmpty(zoneId))
        {
            query = query.Where(u => u.ZoneId == zoneId);
        }

        if (!string.IsNullOrEmpty(role))   query = query.Where(u => u.Role.ToLower() == role.ToLower());
        if (!string.IsNullOrEmpty(status)) query = query.Where(u => u.Status.ToLower() == status.ToLower());
        if (!string.IsNullOrEmpty(search))
        {
            var s = search.ToLower();
            query = query.Where(u => u.Name.ToLower().Contains(s) || u.Email.ToLower().Contains(s));
        }

        query = sortBy switch
        {
            "name_desc"   => query.OrderByDescending(u => u.Name),
            "joined_desc" => query.OrderByDescending(u => u.JoinedOn),
            _             => query.OrderBy(u => u.Name)
        };

        if (page.HasValue)
        {
            int pg = Math.Max(1, page.Value);
            int size = Math.Clamp(pageSize, 1, 100);
            int total = await query.CountAsync();
            var items = await query.Skip((pg - 1) * size).Take(size).ToListAsync();
            return Ok(new PagedResult<User> { Page = pg, PageSize = size, TotalCount = total, Items = items });
        }

        return Ok(await query.ToListAsync());
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<User>> GetUser(string id)
    {
        // PHASE 2: End-user can only view their own profile; Zone Admin can only view users in their own zone
        if (User.IsInRole("end_user") && User.FindFirstValue(ClaimTypes.NameIdentifier) != id)
            return Forbid();

        var user = await _context.Users
            .Include(u => u.Zone)
            .Include(u => u.Meters)
            .FirstOrDefaultAsync(u => u.Id == id);

        if (user == null) return NotFound();
        if (User.IsInRole("zone_admin") && user.ZoneId != User.FindFirstValue("ZoneId"))
            return Forbid();

        return user;
    }

    [Authorize(Roles = "zone_admin,enterprise")] // Only admins can create users
    [HttpPost]
    public async Task<ActionResult<User>> CreateUser(User user)
    {
        // PHASE 2: Hash default password "12345" if no PasswordHash was set, and enforce zone scope for Zone Admin
        if (User.IsInRole("zone_admin"))
        {
            user.ZoneId = User.FindFirstValue("ZoneId");
            user.Role = "end_user"; // Zone Admin can only create customers
        }
        if (string.IsNullOrEmpty(user.PasswordHash))
        {
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, "12345");
        }

        _context.Users.Add(user);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(User, "Created user", $"User {user.Id} ({user.Email})");
        return CreatedAtAction(nameof(GetUser), new { id = user.Id }, user);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateUser(string id, User user)
    {
        if (id != user.Id) return BadRequest("ID mismatch");

        _context.Entry(user).State = EntityState.Modified;
        // Do not overwrite PasswordHash when updating user profile (PasswordHash is [JsonIgnore])
        _context.Entry(user).Property(u => u.PasswordHash).IsModified = false;
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            if (!_context.Users.Any(e => e.Id == id)) return NotFound();
            throw;
        }

        return NoContent();
    }

    // PHASE 2: PATCH /api/Users/{id}/status - Soft activate or deactivate a user
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPatch("{id}/status")]
    public async Task<IActionResult> UpdateUserStatus(string id, [FromBody] StatusUpdateRequest request)
    {
        var user = await _context.Users.FindAsync(id);
        if (user == null) return NotFound();

        if (User.IsInRole("zone_admin") && user.ZoneId != User.FindFirstValue("ZoneId"))
            return Forbid();

        user.Status = request.Status;
        user.DeactivatedOn = request.Status == "Deactivated" ? DateTime.UtcNow : null;
        await _context.SaveChangesAsync();
        await _audit.LogAsync(User, $"{request.Status} user", $"User {user.Id}");
        return Ok(new { user.Id, user.Status });
    }

    // PHASE 2: POST /api/Users/bulk-deactivate - Deactivate multiple users at once
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPost("bulk-deactivate")]
    public async Task<IActionResult> BulkDeactivateUsers([FromBody] BulkIdsRequest request)
    {
        var query = _context.Users.Where(u => request.Ids.Contains(u.Id));
        if (User.IsInRole("zone_admin"))
        {
            var myZoneId = User.FindFirstValue("ZoneId");
            query = query.Where(u => u.ZoneId == myZoneId);
        }

        var users = await query.ToListAsync();
        foreach (var u in users)
        {
            u.Status = "Deactivated";
            u.DeactivatedOn = DateTime.UtcNow;
        }
        await _context.SaveChangesAsync();
        await _audit.LogAsync(User, "Bulk deactivated users", $"{users.Count} users");
        return Ok(new { deactivatedCount = users.Count });
    }

    [Authorize(Roles = "zone_admin,enterprise")] // Zone Admin (own zone customers) or Enterprise Admin can delete users
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteUser(string id)
    {
        var user = await _context.Users.FindAsync(id);
        if (user == null) return NotFound(new { message = "Customer not found." });

        // Zone Admin can only delete end_user customers inside their own assigned zone
        if (User.IsInRole("zone_admin"))
        {
            var myZoneId = User.FindFirstValue("ZoneId");
            if (user.ZoneId != myZoneId || user.Role != "end_user")
                return Forbid();
        }

        try
        {
            // Delete child records in foreign-key order so the customer can be deleted cleanly
            await _context.Payments.Where(p => p.UserId == id).ExecuteDeleteAsync();
            await _context.Bills.Where(b => b.UserId == id).ExecuteDeleteAsync();
            await _context.Meters.Where(m => m.OwnerId == id).ExecuteDeleteAsync();

            _context.Users.Remove(user);
            await _context.SaveChangesAsync();
            await _audit.LogAsync(User, "Deleted user", $"User {user.Id} ({user.Email})");
            return Ok(new { message = "Customer deleted successfully." });
        }
        catch (DbUpdateException)
        {
            return BadRequest(new { message = "Could not delete customer due to related records." });
        }
    }
}
