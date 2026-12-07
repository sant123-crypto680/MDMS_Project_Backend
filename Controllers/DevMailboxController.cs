using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Development-only mail previewer (/api/DevMailbox) so onboarding and password reset links
/// can be inspected locally when SMTP is not configured. Disabled outside Development.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class DevMailboxController : ControllerBase
{
    private readonly IAdminOperationsService _adminOps;
    private readonly IWebHostEnvironment _env;

    public DevMailboxController(IAdminOperationsService adminOps, IWebHostEnvironment env)
    {
        _adminOps = adminOps;
        _env = env;
    }

    /// <summary>
    /// Lists up to 50 recent simulated emails captured locally in Development, optionally filtered by recipient email.
    /// </summary>
    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> GetMessages([FromQuery] string? toEmail)
    {
        if (!_env.IsDevelopment())
            return NotFound();

        return Ok(await _adminOps.GetDevMailMessagesAsync(toEmail));
    }

    /// <summary>
    /// Clears captured development mailbox messages (Development environment only).
    /// </summary>
    [AllowAnonymous]
    [HttpDelete]
    public async Task<IActionResult> ClearMessages()
    {
        if (!_env.IsDevelopment())
            return NotFound();

        await _adminOps.ClearDevMailMessagesAsync();
        return NoContent();
    }
}
