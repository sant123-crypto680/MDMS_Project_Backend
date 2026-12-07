using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Dynamically computes active vs. deactivated administrator and consumer counts per year (Enterprise Admin only).
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "enterprise")]
public class UserStatusStatsController : ControllerBase
{
    private readonly IUserStatsService _stats;

    public UserStatusStatsController(IUserStatsService stats)
    {
        _stats = stats;
    }

    /// <summary>
    /// Dynamically aggregates active vs. deactivated admin and consumer user counts from Users.JoinedOn and DeactivatedOn.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<UserStatusStatsDto>>> GetUserStatusStats(
        [FromQuery] int? year,
        [FromQuery] string? group)
    {
        return Ok(await _stats.GetDynamicUserStatusStatsAsync(year, group));
    }

    /// <summary>
    /// Returns a stored user-status stat snapshot by ID.
    /// </summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<UserStatusStatsDto>> GetUserStatusStat(string id)
    {
        return Ok(await _stats.GetStatByIdAsync(id));
    }

    /// <summary>
    /// Creates a manual user-status stat record (Enterprise Admin only).
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<UserStatusStatsDto>> CreateUserStatusStat([FromBody] UserStatusStatsDto stat)
    {
        var created = await _stats.CreateStatAsync(stat);
        return CreatedAtAction(nameof(GetUserStatusStat), new { id = created.Id }, created);
    }

    /// <summary>
    /// Updates a stored user-status stat record (Enterprise Admin only).
    /// </summary>
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateUserStatusStat(string id, [FromBody] UserStatusStatsDto stat)
    {
        await _stats.UpdateStatAsync(id, stat);
        return NoContent();
    }

    /// <summary>
    /// Deletes a stored user-status stat record (Enterprise Admin only).
    /// </summary>
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteUserStatusStat(string id)
    {
        await _stats.DeleteStatAsync(id);
        return NoContent();
    }
}
