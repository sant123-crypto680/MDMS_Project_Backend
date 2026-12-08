using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Enterprise-only administrative maintenance endpoints (e.g., resetting/seeding sample database records).
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "enterprise")]
public class AdminController : ControllerBase
{
    private readonly IAdminOperationsService _adminOps;

    public AdminController(IAdminOperationsService adminOps)
    {
        _adminOps = adminOps;
    }

    /// <summary>
    /// Resets or initializes the PostgreSQL database with deterministic Phase 1/2 sample records.
    /// Restricted to Enterprise Admins.
    /// </summary>
    [HttpPost("seed-database")]
    public IActionResult SeedDatabase([FromQuery] bool forceReset = true)
    {
        return Ok(_adminOps.SeedDatabase(forceReset));
    }
}
