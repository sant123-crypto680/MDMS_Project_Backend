using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Read-only audit trail API for Enterprise Administrators to inspect security and administrative activity.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "enterprise")]
public class AuditLogsController : ControllerBase
{
    private readonly AuditService _audit;

    public AuditLogsController(AuditService audit)
    {
        _audit = audit;
    }

    /// <summary>
    /// Filters, searches, sorts, and paginates audit log entries across user, action, resource, status, and date range.
    /// </summary>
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
        return Ok(await _audit.GetAuditLogsAsync(userId, action, resource, status, search, from, to, sortBy, page, pageSize));
    }

    /// <summary>
    /// Retrieves a single audit log entry by ID (Enterprise Admin only).
    /// </summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<AuditLogDto>> GetAuditLog(string id)
    {
        return Ok(await _audit.GetAuditLogByIdAsync(id));
    }
}
