using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Data;

namespace MDMS_PRoject_Backend.Controllers;

// PHASE 2: Profile & Notification Preferences API for the logged-in user
[ApiController]
[Route("api/[controller]")]
public class SettingsController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public SettingsController(ApplicationDbContext context)
    {
        _context = context;
    }

    // GET /api/settings/profile - Returns the logged-in user's own profile and notification preferences
    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var user = await _context.Users.FindAsync(userId);
        if (user == null) return NotFound();

        return Ok(new
        {
            user.Id,
            user.Name,
            user.Email,
            user.Phone,
            user.Address,
            user.Role,
            user.ZoneId,
            user.ZoneName,
            user.NotificationPrefs
        });
    }

    // PUT /api/settings/profile - Updates only the logged-in user's permitted personal fields
    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileRequest request)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var user = await _context.Users.FindAsync(userId);
        if (user == null) return NotFound();

        if (!string.IsNullOrWhiteSpace(request.Name)) user.Name = request.Name;
        user.Phone = request.Phone;
        user.Address = request.Address;
        if (!string.IsNullOrWhiteSpace(request.NotificationPrefs))
            user.NotificationPrefs = request.NotificationPrefs;

        await _context.SaveChangesAsync();
        return Ok(new { message = "Profile updated successfully." });
    }
}

public class UpdateProfileRequest
{
    public string? Name { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? NotificationPrefs { get; set; }
}
