using System.Security.Claims;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;

namespace MDMS_PRoject_Backend.Services;

// PHASE 2: Automatic Audit Trail service.
// In real-world systems, every important admin action (like creating a zone or deactivating a meter)
// is recorded in an AuditLogs table so security teams can see WHO did WHAT and WHEN.
public class AuditService
{
    private readonly ApplicationDbContext _context;

    public AuditService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task LogAsync(ClaimsPrincipal user, string action, string resource, string status = "Success")
    {
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        var userName = user.FindFirstValue(ClaimTypes.Name) ?? "System";
        await LogForUserAsync(userId, userName, action, resource, status);
    }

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
