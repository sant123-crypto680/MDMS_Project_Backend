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
    Task<object> GetUsersAsync(ClaimsPrincipal caller, string? role, string? zoneId, string? status, string? search, string? sortBy, int? page, int pageSize);
    Task<User> GetUserByIdAsync(ClaimsPrincipal caller, string id);
    Task<User> CreateUserAsync(ClaimsPrincipal caller, CreateUserRequest request, bool forceCustomerRole = false);
    Task UpdateUserAsync(ClaimsPrincipal caller, string id, UpdateUserRequest request);
    Task<object> UpdateStatusAsync(ClaimsPrincipal caller, string id, string status);
    Task<object> BulkDeactivateAsync(ClaimsPrincipal caller, List<string> ids, string? requiredRole = null);
    Task DeleteUserAsync(ClaimsPrincipal caller, string id);
}

public class UserManagementService : IUserManagementService
{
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
        var query = _context.Users.Include(u => u.Zone).AsQueryable();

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
            _             => query.OrderBy(u => u.Name)
        };

        if (page.HasValue)
            return await query.ToPagedResultAsync(page.Value, pageSize);

        return await query.ToListAsync();
    }

    public async Task<User> GetUserByIdAsync(ClaimsPrincipal caller, string id)
    {
        if (caller.IsEndUser() && caller.GetUserId() != id)
            throw new ForbiddenException("You can only view your own profile.");

        var user = await _context.Users
            .Include(u => u.Zone)
            .Include(u => u.Meters)
            .FirstOrDefaultAsync(u => u.Id == id)
            ?? throw new NotFoundException($"User '{id}' not found.");

        if (!caller.CanAccessUser(user.Id, user.ZoneId))
            throw new ForbiddenException("You cannot view users outside your assigned zone.");

        return user;
    }

    public async Task<User> CreateUserAsync(ClaimsPrincipal caller, CreateUserRequest request, bool forceCustomerRole = false)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Email))
            throw new BusinessRuleException("Name and Email are required.");

        var normalizedEmail = request.Email.Trim().ToLower();
        if (await _context.Users.AnyAsync(u => u.Email.ToLower() == normalizedEmail))
            throw new ConflictException($"Email '{request.Email}' is already registered.");

        var targetRole = forceCustomerRole ? "end_user" : (string.IsNullOrWhiteSpace(request.Role) ? "end_user" : request.Role.Trim().ToLower());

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
        else if (targetRole != "enterprise")
        {
            throw new BusinessRuleException("ZoneId is required for Zone Admins and Customers.");
        }

        await using var tx = await _context.Database.BeginTransactionAsync();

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

        _context.Users.Add(user);
        await _context.SaveChangesAsync();

        var (_, setupLink) = await _tokenService.CreateActionTokenAsync(_context, user.Id, "setup", expiryMinutes: 1440);
        await _emailService.SendAccountSetupEmailAsync(user.Email, user.Name, user.Role, user.ZoneName, setupLink);

        await _audit.LogAsync(caller, "Created user", $"User {user.Id} ({user.Email})");
        await tx.CommitAsync();

        return user;
    }

    public async Task UpdateUserAsync(ClaimsPrincipal caller, string id, UpdateUserRequest request)
    {
        if (!string.IsNullOrEmpty(request.Id) && id != request.Id)
            throw new BusinessRuleException("ID mismatch.");

        var user = await _context.Users.FindAsync(id)
            ?? throw new NotFoundException($"User '{id}' not found.");

        if (!caller.CanAccessUser(user.Id, user.ZoneId))
            throw new ForbiddenException("You cannot edit users outside your assigned zone.");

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
            if (!string.IsNullOrWhiteSpace(request.Role)) user.Role = request.Role.Trim().ToLower();
            if (request.ZoneId != null)
            {
                var zone = await _context.Zones.FindAsync(request.ZoneId)
                    ?? throw new BusinessRuleException($"Zone '{request.ZoneId}' not found.");
                user.ZoneId = zone.Id;
                user.ZoneName = zone.Name;
            }
            if (!string.IsNullOrWhiteSpace(request.Status))
            {
                user.Status = request.Status;
                user.DeactivatedOn = request.Status.Equals("Deactivated", StringComparison.OrdinalIgnoreCase) ? DateTime.UtcNow : null;
            }
        }

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated user", $"User {user.Id}");
    }

    public async Task<object> UpdateStatusAsync(ClaimsPrincipal caller, string id, string status)
    {
        var user = await _context.Users.FindAsync(id)
            ?? throw new NotFoundException($"User '{id}' not found.");

        if (!caller.CanAccessUser(user.Id, user.ZoneId))
            throw new ForbiddenException("You cannot change status for users outside your assigned zone.");

        user.Status = status;
        user.DeactivatedOn = status.Equals("Deactivated", StringComparison.OrdinalIgnoreCase) ? DateTime.UtcNow : null;

        if (user.DeactivatedOn.HasValue)
        {
            var activeTokens = await _context.RefreshTokens
                .Where(rt => rt.UserId == user.Id && rt.RevokedAt == null)
                .ToListAsync();
            foreach (var rt in activeTokens) rt.RevokedAt = DateTime.UtcNow;
        }

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, $"{status} user", $"User {user.Id}");
        return new { user.Id, user.Status };
    }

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
            if (!caller.CanAccessUser(u.Id, u.ZoneId))
            {
                failed.Add(new { id = requestedId, reason = "Outside your assigned zone" });
                continue;
            }

            u.Status = "Deactivated";
            u.DeactivatedOn = DateTime.UtcNow;
            succeeded.Add(u.Id);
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

    public async Task DeleteUserAsync(ClaimsPrincipal caller, string id)
    {
        var user = await _context.Users.FindAsync(id)
            ?? throw new NotFoundException($"User '{id}' not found.");

        _context.Users.Remove(user);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Deleted user", $"User {user.Id}");
    }
}
