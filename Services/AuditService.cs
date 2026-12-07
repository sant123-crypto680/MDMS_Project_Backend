using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Utils;

namespace MDMS_PRoject_Backend.Services;

// PHASE 2: Automatic Audit Trail service.
// Every important admin/security action is recorded in AuditLogs and queried via DTOs.
public class AuditService
{
    private readonly ApplicationDbContext _context;

    public AuditService(ApplicationDbContext context)
    {
        _context = context;
    }

    /// <summary>Filters, sorts, and optionally paginates audit log records as safe DTOs.</summary>
    public async Task<object> GetAuditLogsAsync(
        string? userId,
        string? action,
        string? resource,
        string? status,
        string? search,
        DateTime? from,
        DateTime? to,
        string? sortBy,
        int? page,
        int pageSize)
    {
        var query = _context.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrEmpty(userId))   query = query.Where(a => a.UserId == userId);
        if (!string.IsNullOrEmpty(action))   query = query.Where(a => a.Action.ToLower().Contains(action.ToLower()));
        if (!string.IsNullOrEmpty(resource)) query = query.Where(a => a.Resource != null && a.Resource.ToLower().Contains(resource.ToLower()));
        if (!string.IsNullOrEmpty(status))   query = query.Where(a => a.Status.ToLower() == status.ToLower());
        if (from.HasValue)                   query = query.Where(a => a.Timestamp >= from.Value);
        if (to.HasValue)                     query = query.Where(a => a.Timestamp <= to.Value);
        if (!string.IsNullOrEmpty(search))
        {
            var s = search.ToLower();
            query = query.Where(a =>
                a.Action.ToLower().Contains(s) ||
                (a.UserName != null && a.UserName.ToLower().Contains(s)) ||
                (a.Resource != null && a.Resource.ToLower().Contains(s)));
        }

        query = sortBy switch
        {
            "date_asc"   => query.OrderBy(a => a.Timestamp),
            "action_asc" => query.OrderBy(a => a.Action),
            "user_asc"   => query.OrderBy(a => a.UserName),
            _            => query.OrderByDescending(a => a.Timestamp)
        };

        var dtoQuery = query.Select(a => new AuditLogDto
        {
            Id = a.Id,
            Timestamp = a.Timestamp,
            UserId = a.UserId,
            UserName = a.UserName,
            Action = a.Action,
            Resource = a.Resource,
            Status = a.Status
        });

        if (page.HasValue)
            return await dtoQuery.ToPagedResultAsync(page.Value, pageSize);

        return await dtoQuery.ToListAsync();
    }

    /// <summary>Retrieves a single audit log entry DTO by ID.</summary>
    public async Task<AuditLogDto> GetAuditLogByIdAsync(string id)
    {
        var log = await _context.AuditLogs.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id)
            ?? throw new NotFoundException($"Audit log '{id}' not found.");
        return log.ToDto();
    }

    /// <summary>Records an audit event attributed to the authenticated caller claims.</summary>
    public async Task LogAsync(ClaimsPrincipal user, string action, string resource, string status = "Success")
    {
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        var userName = user.FindFirstValue(ClaimTypes.Name) ?? "System";
        await LogForUserAsync(userId, userName, action, resource, status);
    }

    /// <summary>Persists an immutable audit trail entry for a specific user ID and display name.</summary>
    public async Task LogForUserAsync(string? userId, string userName, string action, string resource, string status = "Success")
    {
        _context.AuditLogs.Add(new AuditLog
        {
            Id = $"AUD-{Guid.NewGuid().ToString("N")[..8].ToUpper()}",
            Timestamp = DateTime.UtcNow,
            UserId = userId,
            UserName = userName,
            Action = action,
            Resource = resource,
            Status = status
        });

        await _context.SaveChangesAsync();
    }
}
