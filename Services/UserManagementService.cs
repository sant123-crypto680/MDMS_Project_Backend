using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Utils;

namespace MDMS_PRoject_Backend.Services;

public interface IUserManagementService
{
    Task<List<UserSummaryDto>> GetDemoUsersAsync();
    Task<object> GetUsersAsync(ClaimsPrincipal caller, string? role, string? zoneId, string? status, string? search, string? sortBy, int? page, int pageSize);
    Task<UserSummaryDto> GetUserByIdAsync(ClaimsPrincipal caller, string id);
    Task<UserSummaryDto> CreateUserAsync(ClaimsPrincipal caller, CreateUserRequest request, bool forceCustomerRole = false);
    Task UpdateUserAsync(ClaimsPrincipal caller, string id, UpdateUserRequest request, string? requiredRole = null);
    Task<object> UpdateStatusAsync(ClaimsPrincipal caller, string id, string status, string? requiredRole = null);
    Task<object> BulkDeactivateAsync(ClaimsPrincipal caller, List<string> ids, string? requiredRole = null);
    Task DeleteUserAsync(ClaimsPrincipal caller, string id);
}

public class UserManagementService : IUserManagementService
{
    private static readonly string[] AllowedRoles = ["enterprise", "zone_admin", "end_user"];
    private static readonly string[] AllowedStatuses = ["Active", "Deactivated", "Pending"];

    private readonly ApplicationDbContext _context;
    private readonly AuditService _audit;
    private readonly TokenService _tokenService;
    private readonly IEmailService _emailService;

    public UserManagementService(
        ApplicationDbContext context,
        AuditService audit,
        TokenService tokenService,
        IEmailService emailService)
    {
        _context = context;
        _audit = audit;
        _tokenService = tokenService;
        _emailService = emailService;
    }

    /// <summary>Returns the three fixed demo accounts across Enterprise, Zone Admin, and End-User roles.</summary>
    public async Task<List<UserSummaryDto>> GetDemoUsersAsync()
    {
        var ids = new[] { "USR-001", "USR-002", "USR-006" };
        var users = await _context.Users
            .AsNoTracking()
            .Include(u => u.Zone)
            .Where(u => ids.Contains(u.Id))
            .OrderBy(u => u.Id)
            .ToListAsync();

        return users.Select(u => u.ToDto()).ToList();
    }

    /// <summary>Searches, filters, sorts, and paginates users strictly within caller role and zone scope.</summary>
    public async Task<object> GetUsersAsync(
        ClaimsPrincipal caller,
        string? role,
        string? zoneId,
        string? status,
        string? search,
        string? sortBy,
        int? page,
        int pageSize)
    {
        var query = _context.Users.AsNoTracking().Include(u => u.Zone).AsQueryable();

        if (caller.IsZoneAdmin())
        {
            var myZoneId = caller.GetZoneId();
            query = query.Where(u => u.ZoneId == myZoneId);
        }
        else if (!string.IsNullOrEmpty(zoneId))
        {
            query = query.Where(u => u.ZoneId == zoneId);
        }

        if (!string.IsNullOrEmpty(role))   query = query.Where(u => u.Role.ToLower() == role.ToLower());
        if (!string.IsNullOrEmpty(status)) query = query.Where(u => u.Status.ToLower() == status.ToLower());
        if (!string.IsNullOrEmpty(search))
        {
            var s = search.ToLower();
            query = query.Where(u =>
                u.Name.ToLower().Contains(s) ||
                u.Email.ToLower().Contains(s) ||
                u.Id.ToLower().Contains(s));
        }

        query = sortBy switch
        {
            "name_desc"   => query.OrderByDescending(u => u.Name),
            "joined_desc" => query.OrderByDescending(u => u.JoinedOn),
            "joined_asc"  => query.OrderBy(u => u.JoinedOn),
            "status_asc"  => query.OrderBy(u => u.Status),
            "role_asc"    => query.OrderBy(u => u.Role),
            "zone_asc"    => query.OrderBy(u => u.ZoneName),
            _             => query.OrderBy(u => u.Name)
        };

        var dtoQuery = query.Select(u => new UserSummaryDto
        {
            Id = u.Id,
            Role = u.Role,
            ZoneId = u.ZoneId,
            ZoneName = u.ZoneName ?? (u.Zone != null ? u.Zone.Name : null),
            Name = u.Name,
            Email = u.Email,
            Phone = u.Phone,
            Address = u.Address,
            Status = u.Status,
            MeterCount = u.MeterCount,
            NotificationPrefs = u.NotificationPrefs,
            PreferredLanguage = u.PreferredLanguage,
            Theme = u.Theme,
            JoinedOn = u.JoinedOn,
            DeactivatedOn = u.DeactivatedOn,
            AvatarUrl = u.AvatarUrl
        });

        if (page.HasValue)
            return await dtoQuery.ToPagedResultAsync(page.Value, pageSize);

        return await dtoQuery.ToListAsync();
    }

    /// <summary>Returns a user profile DTO after verifying self, zone, or enterprise access.</summary>
    public async Task<UserSummaryDto> GetUserByIdAsync(ClaimsPrincipal caller, string id)
    {
        if (caller.IsEndUser() && caller.GetUserId() != id)
            throw new ForbiddenException("You can only view your own profile.");

        var user = await _context.Users
            .AsNoTracking()
            .Include(u => u.Zone)
            .FirstOrDefaultAsync(u => u.Id == id)
            ?? throw new NotFoundException($"User '{id}' not found.");

        if (!caller.CanAccessUser(user.Id, user.ZoneId))
            throw new ForbiddenException("You cannot view users outside your assigned zone.");

        return user.ToDto();
    }

    /// <summary>Provisions a user with unique email check, role/zone guard (blocking Enterprise customer creation), and setup link email.</summary>
    public async Task<UserSummaryDto> CreateUserAsync(ClaimsPrincipal caller, CreateUserRequest request, bool forceCustomerRole = false)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Email))
            throw new BusinessRuleException("Name and Email are required.");

        var normalizedEmail = request.Email.Trim().ToLower();
        if (await _context.Users.AnyAsync(u => u.Email.ToLower() == normalizedEmail))
            throw new ConflictException($"Email '{request.Email}' is already registered.");

        var targetRole = forceCustomerRole ? "end_user" : (string.IsNullOrWhiteSpace(request.Role) ? "end_user" : request.Role.Trim().ToLower());
        if (!AllowedRoles.Contains(targetRole))
            throw new BusinessRuleException("Invalid role. Allowed roles: enterprise, zone_admin, end_user.");

        if (caller.IsEnterprise() && targetRole == "end_user")
            throw new ForbiddenException("Enterprise Admins cannot create customers. Only Zone Admins can create customers.");

        var targetZoneId = caller.IsZoneAdmin() ? caller.GetZoneId() : request.ZoneId;
        if (caller.IsZoneAdmin())
            targetRole = "end_user";

        string? zoneName = null;
        if (!string.IsNullOrWhiteSpace(targetZoneId))
        {
            var zone = await _context.Zones.FindAsync(targetZoneId)
                ?? throw new BusinessRuleException($"Zone '{targetZoneId}' not found.");
            zoneName = zone.Name;
        }
        else if (targetRole != "enterprise" &&
                 !(caller.IsEnterprise() && targetRole == "zone_admin"))
        {
            throw new BusinessRuleException("ZoneId is required for Zone Admins and Customers.");
        }

        var user = new User
        {
            Id = string.IsNullOrWhiteSpace(request.Id) ? $"USR-{Guid.NewGuid().ToString("N")[..6].ToUpper()}" : request.Id.Trim(),
            Role = targetRole,
            ZoneId = targetZoneId,
            ZoneName = zoneName,
            Name = request.Name.Trim(),
            Email = request.Email.Trim(),
            Phone = request.Phone,
            Address = request.Address,
            Status = "Active",
            NotificationPrefs = request.NotificationPrefs ?? "{\"email\":true,\"sms\":true,\"inApp\":true}",
            JoinedOn = DateTime.UtcNow
        };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, Guid.NewGuid().ToString("N"));
        var setupLink = string.Empty;

        await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var tx = await _context.Database.BeginTransactionAsync();
            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            (_, setupLink) = await _tokenService.CreateActionTokenAsync(_context, user.Id, "setup", expiryMinutes: 1440);

            await _audit.LogAsync(caller, "Created user", $"User {user.Id} ({user.Role})");
            await tx.CommitAsync();
        });

        await _emailService.SendAccountSetupEmailAsync(user.Email, user.Name, user.Role, user.ZoneName, setupLink);

        return user.ToDto();
    }

    /// <summary>Updates permitted user fields after checking unique email and role-scoped edit authority.</summary>
    public async Task UpdateUserAsync(ClaimsPrincipal caller, string id, UpdateUserRequest request, string? requiredRole = null)
    {
        if (!string.IsNullOrEmpty(request.Id) && id != request.Id)
            throw new BusinessRuleException("ID mismatch.");

        var user = await _context.Users.FindAsync(id)
            ?? throw new NotFoundException($"User '{id}' not found.");

        if (!string.IsNullOrEmpty(requiredRole) && !user.Role.Equals(requiredRole, StringComparison.OrdinalIgnoreCase))
            throw new BusinessRuleException($"Target record '{id}' is not a {requiredRole}.");

        if (!caller.CanManageUserAccount(user.Role, user.ZoneId))
            throw new ForbiddenException("You do not have permission to edit this user.");

        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Email))
            throw new BusinessRuleException("Name and Email are required.");

        if (!string.Equals(user.Email, request.Email.Trim(), StringComparison.OrdinalIgnoreCase) &&
            await _context.Users.AnyAsync(u => u.Id != id && u.Email.ToLower() == request.Email.Trim().ToLower()))
        {
            throw new ConflictException($"Email '{request.Email}' is already in use.");
        }

        user.Name = request.Name.Trim();
        user.Email = request.Email.Trim();
        user.Phone = request.Phone;
        user.Address = request.Address;
        if (!string.IsNullOrWhiteSpace(request.NotificationPrefs)) user.NotificationPrefs = request.NotificationPrefs;
        if (!string.IsNullOrWhiteSpace(request.PreferredLanguage)) user.PreferredLanguage = request.PreferredLanguage;
        if (!string.IsNullOrWhiteSpace(request.Theme)) user.Theme = request.Theme;

        if (caller.IsEnterprise())
        {
            if (!string.IsNullOrWhiteSpace(request.Role))
            {
                var nextRole = request.Role.Trim().ToLower();
                if (!AllowedRoles.Contains(nextRole))
                    throw new BusinessRuleException("Invalid role.");
                user.Role = nextRole;
            }
            if (request.ZoneId != null)
            {
                var zone = await _context.Zones.FindAsync(request.ZoneId)
                    ?? throw new BusinessRuleException($"Zone '{request.ZoneId}' not found.");
                user.ZoneId = zone.Id;
                user.ZoneName = zone.Name;
            }
            if (!string.IsNullOrWhiteSpace(request.Status))
            {
                var nextStatus = NormalizeAllowedStatus(request.Status);
                user.Status = nextStatus;
                user.DeactivatedOn = nextStatus == "Deactivated" ? DateTime.UtcNow : null;
            }
        }

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated user", $"User {user.Id}");
    }

    /// <summary>Updates Active/Deactivated/Pending status and revokes refresh tokens when deactivated.</summary>
    public async Task<object> UpdateStatusAsync(ClaimsPrincipal caller, string id, string status, string? requiredRole = null)
    {
        var normalizedStatus = NormalizeAllowedStatus(status);

        var user = await _context.Users.FindAsync(id)
            ?? throw new NotFoundException($"User '{id}' not found.");

        if (!string.IsNullOrEmpty(requiredRole) && !user.Role.Equals(requiredRole, StringComparison.OrdinalIgnoreCase))
            throw new BusinessRuleException($"Target record '{id}' is not a {requiredRole}.");

        if (!caller.CanManageUserAccount(user.Role, user.ZoneId))
            throw new ForbiddenException("You do not have permission to change this account's status.");

        user.Status = normalizedStatus;
        user.DeactivatedOn = normalizedStatus == "Deactivated" ? DateTime.UtcNow : null;

        if (user.DeactivatedOn.HasValue)
        {
            var activeTokens = await _context.RefreshTokens
                .Where(rt => rt.UserId == user.Id && rt.RevokedAt == null)
                .ToListAsync();
            foreach (var rt in activeTokens) rt.RevokedAt = DateTime.UtcNow;
        }

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, $"{normalizedStatus} user", $"User {user.Id}");
        return new { user.Id, user.Status };
    }

    /// <summary>Transactionally deactivates multiple permitted accounts, revokes tokens, and returns per-ID outcomes.</summary>
    public async Task<object> BulkDeactivateAsync(ClaimsPrincipal caller, List<string> ids, string? requiredRole = null)
    {
        if (ids == null || ids.Count == 0)
            throw new BusinessRuleException("Please provide at least one ID.");

        await using var tx = await _context.Database.BeginTransactionAsync();

        var targets = await _context.Users.Where(u => ids.Contains(u.Id)).ToListAsync();
        var succeeded = new List<string>();
        var failed = new List<object>();

        foreach (var requestedId in ids.Distinct())
        {
            var u = targets.FirstOrDefault(x => x.Id == requestedId);
            if (u == null)
            {
                failed.Add(new { id = requestedId, reason = "User not found" });
                continue;
            }
            if (!string.IsNullOrEmpty(requiredRole) && !u.Role.Equals(requiredRole, StringComparison.OrdinalIgnoreCase))
            {
                failed.Add(new { id = requestedId, reason = $"Not a {requiredRole}" });
                continue;
            }
            if (!caller.CanManageUserAccount(u.Role, u.ZoneId))
            {
                failed.Add(new { id = requestedId, reason = "Not permitted for your role/zone scope" });
                continue;
            }

            u.Status = "Deactivated";
            u.DeactivatedOn = DateTime.UtcNow;
            succeeded.Add(u.Id);
        }

        if (succeeded.Count > 0)
        {
            var activeTokens = await _context.RefreshTokens
                .Where(rt => succeeded.Contains(rt.UserId) && rt.RevokedAt == null)
                .ToListAsync();
            foreach (var rt in activeTokens) rt.RevokedAt = DateTime.UtcNow;
        }

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Bulk deactivated users", $"{succeeded.Count} succeeded, {failed.Count} failed");
        await tx.CommitAsync();

        return new
        {
            deactivatedCount = succeeded.Count,
            succeededIds = succeeded,
            failures = failed
        };
    }

    /// <summary>Hard-deletes a user that has no linked meters and writes an audit record.</summary>
    public async Task DeleteUserAsync(ClaimsPrincipal caller, string id)
    {
        var user = await _context.Users.FindAsync(id)
            ?? throw new NotFoundException($"User '{id}' not found.");

        if (await _context.Meters.AnyAsync(m => m.OwnerId == id))
            throw new ConflictException("Cannot hard-delete a customer with assigned meters. Deactivate the account instead.");

        _context.Users.Remove(user);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Deleted user", $"User {user.Id}");
    }

    private static string NormalizeAllowedStatus(string status)
    {
        var match = AllowedStatuses.FirstOrDefault(s => s.Equals(status?.Trim(), StringComparison.OrdinalIgnoreCase));
        return match ?? throw new BusinessRuleException("User status must be 'Active', 'Deactivated', or 'Pending'.");
    }
}
