using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.Common;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// User and role management endpoints enforcing Zone Admin zone isolation and Enterprise Admin role administration.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class UsersController : ControllerBase
{
    private readonly IUserManagementService _users;

    public UsersController(IUserManagementService users)
    {
        _users = users;
    }

    /// <summary>
    /// Returns the three seeded demo accounts across roles for administrative verification (Enterprise only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpGet("demo-users")]
    public async Task<ActionResult<IEnumerable<UserSummaryDto>>> GetDemoUsers()
    {
        return Ok(await _users.GetDemoUsersAsync());
    }

    /// <summary>
    /// Searches, filters, sorts, and paginates users across role, zone, and account status within caller permissions.
    /// </summary>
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

    /// <summary>
    /// Retrieves a user profile DTO by ID after verifying caller self/zone/enterprise access.
    /// </summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> GetUser(string id)
    {
        return Ok(await _users.GetUserByIdAsync(User, id));
    }

    /// <summary>
    /// Creates a new user account (Enterprise creates admins only; Zone Admin creates end_user customers in own zone only)
    /// and dispatches a single-use account setup email.
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPost]
    public async Task<IActionResult> CreateUser([FromBody] CreateUserRequest request)
    {
        var user = await _users.CreateUserAsync(User, request);
        return CreatedAtAction(nameof(GetUser), new { id = user.Id }, user);
    }

    /// <summary>
    /// Updates user details within caller permissions (Zone Admins restricted to customers in their zone).
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateUser(string id, [FromBody] UpdateUserRequest request)
    {
        await _users.UpdateUserAsync(User, id, request);
        return NoContent();
    }

    /// <summary>
    /// Activates or deactivates a user account and immediately revokes refresh tokens upon deactivation.
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPatch("{id}/status")]
    public async Task<IActionResult> UpdateUserStatus(string id, [FromBody] StatusUpdateRequest request)
    {
        return Ok(await _users.UpdateStatusAsync(User, id, request.Status));
    }

    /// <summary>
    /// Bulk-deactivates user accounts inside a database transaction and returns per-record results.
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPost("bulk-deactivate")]
    public async Task<IActionResult> BulkDeactivateUsers([FromBody] BulkIdsRequest request)
    {
        return Ok(await _users.BulkDeactivateAsync(User, request.Ids));
    }

    /// <summary>
    /// Deletes a user with no assigned meters (Enterprise Admin only) and logs the action.
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteUser(string id)
    {
        await _users.DeleteUserAsync(User, id);
        return NoContent();
    }
}
