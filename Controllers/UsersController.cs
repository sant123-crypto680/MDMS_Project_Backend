using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.Common;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class UsersController : ControllerBase
{
    private readonly IUserManagementService _users;
    private readonly ApplicationDbContext _context;

    public UsersController(IUserManagementService users, ApplicationDbContext context)
    {
        _users = users;
        _context = context;
    }

    [Authorize(Roles = "enterprise")]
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

    [Authorize(Roles = "zone_admin,enterprise")]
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
        return Ok(await _users.GetUsersAsync(User, role, zoneId, status, search, sortBy, page, pageSize));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetUser(string id)
    {
        return Ok(await _users.GetUserByIdAsync(User, id));
    }

    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPost]
    public async Task<IActionResult> CreateUser([FromBody] CreateUserRequest request)
    {
        var user = await _users.CreateUserAsync(User, request);
        return CreatedAtAction(nameof(GetUser), new { id = user.Id }, user);
    }

    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateUser(string id, [FromBody] UpdateUserRequest request)
    {
        await _users.UpdateUserAsync(User, id, request);
        return NoContent();
    }

    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPatch("{id}/status")]
    public async Task<IActionResult> UpdateUserStatus(string id, [FromBody] StatusUpdateRequest request)
    {
        return Ok(await _users.UpdateStatusAsync(User, id, request.Status));
    }

    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPost("bulk-deactivate")]
    public async Task<IActionResult> BulkDeactivateUsers([FromBody] BulkIdsRequest request)
    {
        return Ok(await _users.BulkDeactivateAsync(User, request.Ids));
    }

    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteUser(string id)
    {
        await _users.DeleteUserAsync(User, id);
        return NoContent();
    }
}
