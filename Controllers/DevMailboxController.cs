using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Data;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Development-only mail previewer (/api/DevMailbox) so onboarding &amp; password reset links
/// can be inspected locally when SMTP is not configured. Disabled in non-Development environments.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class DevMailboxController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly IWebHostEnvironment _env;

    public DevMailboxController(ApplicationDbContext context, IWebHostEnvironment env)
    {
        _context = context;
        _env = env;
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> GetMessages([FromQuery] string? toEmail)
    {
        if (!_env.IsDevelopment())
            return NotFound();

        var query = _context.DevMailMessages.AsQueryable();
        if (!string.IsNullOrWhiteSpace(toEmail))
            query = query.Where(m => m.ToEmail.ToLower() == toEmail.ToLower());

        var messages = await query
            .OrderByDescending(m => m.CreatedAt)
            .Take(50)
            .ToListAsync();

        return Ok(messages);
    }

    [AllowAnonymous]
    [HttpDelete]
    public async Task<IActionResult> ClearMessages()
    {
        if (!_env.IsDevelopment())
            return NotFound();

        await _context.DevMailMessages.ExecuteDeleteAsync();
        return NoContent();
    }
}
