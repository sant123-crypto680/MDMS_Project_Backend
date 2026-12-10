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

public interface IZoneService
{
    Task<object> GetZonesAsync(ClaimsPrincipal caller, string? status, string? search, string? sortBy, int? page, int pageSize);
    Task<ZoneDto> GetZoneByIdAsync(ClaimsPrincipal caller, string id);
    Task<object> GetDeactivationImpactAsync(string id);
    Task<object> GetZoneCustomersAsync(ClaimsPrincipal caller, string zoneId);
    Task<ZoneDto> CreateZoneAsync(ClaimsPrincipal caller, CreateZoneRequest request);
    Task UpdateZoneAsync(ClaimsPrincipal caller, string id, UpdateZoneRequest request);
    Task<object> UpdateStatusAsync(ClaimsPrincipal caller, string id, string status);
    Task DeleteZoneAsync(ClaimsPrincipal caller, string id);
}

public class ZoneService : IZoneService
{
    private static readonly string[] AllowedStatuses = ["Active", "Deactivated"];

    private readonly ApplicationDbContext _context;
    private readonly AuditService _audit;
    private readonly TokenService _tokenService;
    private readonly IEmailService _emailService;

    public ZoneService(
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

    /// <summary>Queries zones with Zone Admin scoping, search, status filter, allow-listed sort, and optional pagination.</summary>
    public async Task<object> GetZonesAsync(ClaimsPrincipal caller, string? status, string? search, string? sortBy, int? page, int pageSize)
    {
        var query = _context.Zones.AsNoTracking().Include(z => z.Admin).AsQueryable();

        if (caller.IsZoneAdmin())
        {
            var myZoneId = caller.GetZoneId();
            query = query.Where(z => z.Id == myZoneId);
        }

        if (!string.IsNullOrEmpty(status))
            query = query.Where(z => z.Status.ToLower() == status.ToLower());

        if (!string.IsNullOrEmpty(search))
        {
            var s = search.ToLower();
            query = query.Where(z =>
                z.Name.ToLower().Contains(s) ||
                z.Id.ToLower().Contains(s) ||
                (z.Location != null && z.Location.ToLower().Contains(s)));
        }

        query = sortBy switch
        {
            "name_desc"    => query.OrderByDescending(z => z.Name),
            "location_asc" => query.OrderBy(z => z.Location),
            "status_asc"   => query.OrderBy(z => z.Status),
            "meters_desc"  => query.OrderByDescending(z => z.TotalMeters),
            "meters_asc"   => query.OrderBy(z => z.TotalMeters),
            "created_desc" => query.OrderByDescending(z => z.CreatedAt),
            _              => query.OrderBy(z => z.Name)
        };

        var dtoQuery = query.Select(z => new ZoneDto
        {
            Id = z.Id,
            Name = z.Name,
            Location = z.Location,
            Pincode = z.Pincode,
            Description = z.Description,
            AdminId = z.AdminId,
            AdminName = z.AdminName ?? (z.Admin != null ? z.Admin.Name : null),
            Status = z.Status,
            TotalMeters = z.TotalMeters,
            CreatedAt = z.CreatedAt,
            Latitude = z.Latitude,
            Longitude = z.Longitude
        });

        if (page.HasValue)
            return await dtoQuery.ToPagedResultAsync(page.Value, pageSize);

        return await dtoQuery.ToListAsync();
    }

    /// <summary>Returns a single zone DTO after verifying caller access to the requested zone.</summary>
    public async Task<ZoneDto> GetZoneByIdAsync(ClaimsPrincipal caller, string id)
    {
        if (!caller.CanAccessZone(id))
            throw new ForbiddenException("You do not have permission to view this zone.");

        var zone = await _context.Zones
            .AsNoTracking()
            .Include(z => z.Admin)
            .FirstOrDefaultAsync(z => z.Id == id)
            ?? throw new NotFoundException($"Zone '{id}' not found.");

        return zone.ToDto();
    }

    /// <summary>Calculates active meter and customer counts affected prior to zone deactivation.</summary>
    public async Task<object> GetDeactivationImpactAsync(string id)
    {
        var zone = await _context.Zones.AsNoTracking().FirstOrDefaultAsync(z => z.Id == id)
            ?? throw new NotFoundException($"Zone '{id}' not found.");

        var affectedMetersCount = await _context.Meters.CountAsync(m => m.ZoneId == id && m.Status == "Active");
        var affectedCustomersCount = await _context.Users.CountAsync(u => u.ZoneId == id && u.Role == "end_user" && u.Status == "Active");

        return new
        {
            zoneId = zone.Id,
            zoneName = zone.Name,
            currentStatus = zone.Status,
            affectedMetersCount,
            affectedCustomersCount
        };
    }

    /// <summary>Lists customer accounts belonging to a zone after enforcing zone access.</summary>
    public async Task<object> GetZoneCustomersAsync(ClaimsPrincipal caller, string zoneId)
    {
        if (!caller.CanAccessZone(zoneId))
            throw new ForbiddenException("Zone Admins can only view customers in their own zone.");

        if (!await _context.Zones.AnyAsync(z => z.Id == zoneId))
            throw new NotFoundException($"Zone '{zoneId}' not found.");

        return await _context.Users
            .AsNoTracking()
            .Where(u => u.ZoneId == zoneId && u.Role == "end_user")
            .OrderBy(u => u.Name)
            .Select(u => new
            {
                u.Id,
                u.Name,
                u.Email,
                u.Phone,
                u.Address,
                u.Status,
                u.ZoneId,
                u.ZoneName,
                u.JoinedOn,
                u.MeterCount
            })
            .ToListAsync();
    }

    /// <summary>Creates a zone, validates/onboards its Zone Admin inside a transaction, initializes ZoneSettings, and sends setup email.</summary>
    public async Task<ZoneDto> CreateZoneAsync(ClaimsPrincipal caller, CreateZoneRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new BusinessRuleException("Zone Name is required.");
        if (!request.Latitude.HasValue || !request.Longitude.HasValue)
            throw new BusinessRuleException("Latitude and longitude are required so the zone appears on the map.");
        if (request.Latitude is < -90 or > 90)
            throw new BusinessRuleException("Latitude must be between -90 and 90.");
        if (request.Longitude is < -180 or > 180)
            throw new BusinessRuleException("Longitude must be between -180 and 180.");

        var zoneId = string.IsNullOrWhiteSpace(request.Id)
            ? $"ZN-{Guid.NewGuid().ToString("N")[..4].ToUpper()}"
            : request.Id.Trim();

        if (await _context.Zones.AnyAsync(z => z.Id == zoneId || z.Name.ToLower() == request.Name.Trim().ToLower()))
            throw new ConflictException($"Zone ID '{zoneId}' or Name '{request.Name}' already exists.");

        var zone = new Zone
        {
            Id = zoneId,
            Name = request.Name.Trim(),
            Location = request.Location,
            Pincode = request.Pincode,
            Description = request.Description,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            Status = "Active",
            CreatedAt = DateTime.UtcNow
        };

        User? adminToEmail = null;
        var setupLink = (string?)null;
        var zoneSettings = new ZoneSettings
        {
            Id = $"ZST-{Guid.NewGuid().ToString("N")[..6].ToUpper()}",
            ZoneId = zone.Id,
            HighConsumptionThreshold = 35.0,
            LowConsumptionThreshold = 1.0,
            AbnormalReadingFrequency = 5.0,
            InactiveMeterHours = 12.0,
            NotifyEmail = true,
            NotifySms = false,
            NotifyInApp = true
        };
        await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var tx = await _context.Database.BeginTransactionAsync();

            if (!string.IsNullOrWhiteSpace(request.AdminId))
            {
                adminToEmail = await ValidateAssignableZoneAdminAsync(request.AdminId, excludeZoneId: null);
                zone.AdminId = adminToEmail.Id;
                zone.AdminName = adminToEmail.Name;
                adminToEmail.ZoneId = zone.Id;
                adminToEmail.ZoneName = zone.Name;
            }
            else if (!string.IsNullOrWhiteSpace(request.AdminEmail) && !string.IsNullOrWhiteSpace(request.AdminName))
            {
                var normalizedEmail = request.AdminEmail.Trim().ToLower();
                if (await _context.Users.AnyAsync(u => u.Email.ToLower() == normalizedEmail))
                    throw new ConflictException($"Admin email '{request.AdminEmail}' is already registered.");

                adminToEmail ??= new User
                {
                    Id = $"USR-{Guid.NewGuid().ToString("N")[..6].ToUpper()}",
                    Role = "zone_admin",
                    ZoneId = zone.Id,
                    ZoneName = zone.Name,
                    Name = request.AdminName.Trim(),
                    Email = request.AdminEmail.Trim(),
                    Phone = request.AdminPhone,
                    Status = "Active",
                    NotificationPrefs = "{\"email\":true,\"sms\":true,\"inApp\":true}",
                    JoinedOn = DateTime.UtcNow
                };
                adminToEmail.PasswordHash ??= new PasswordHasher<User>().HashPassword(adminToEmail, Guid.NewGuid().ToString("N"));
                if (_context.Entry(adminToEmail).State == EntityState.Detached)
                    _context.Users.Add(adminToEmail);
                zone.AdminName = adminToEmail.Name;
            }

            _context.Zones.Add(zone);
            if (_context.Entry(zoneSettings).State == EntityState.Detached)
                _context.ZoneSettings.Add(zoneSettings);

            await _context.SaveChangesAsync();
            if (adminToEmail != null && zone.AdminId != adminToEmail.Id)
            {
                zone.AdminId = adminToEmail.Id;
                await _context.SaveChangesAsync();
            }
            if (adminToEmail != null)
                (_, setupLink) = await _tokenService.CreateActionTokenAsync(_context, adminToEmail.Id, "setup", expiryMinutes: 1440);

            await _audit.LogAsync(caller, "Created zone", $"Zone {zone.Id} ({zone.Name})");
            await tx.CommitAsync();
        });

        if (adminToEmail != null && setupLink != null)
            await _emailService.SendAccountSetupEmailAsync(adminToEmail.Email, adminToEmail.Name, adminToEmail.Role, zone.Name, setupLink);

        return zone.ToDto();
    }

    /// <summary>Updates zone metadata and administrator assignment while enforcing unique names and 1:1 admin rules.</summary>
    public async Task UpdateZoneAsync(ClaimsPrincipal caller, string id, UpdateZoneRequest request)
    {
        if (!string.IsNullOrEmpty(request.Id) && id != request.Id)
            throw new BusinessRuleException("ID mismatch.");
        if (!request.Latitude.HasValue || !request.Longitude.HasValue)
            throw new BusinessRuleException("Latitude and longitude are required so the zone appears on the map.");
        if (request.Latitude is < -90 or > 90)
            throw new BusinessRuleException("Latitude must be between -90 and 90.");
        if (request.Longitude is < -180 or > 180)
            throw new BusinessRuleException("Longitude must be between -180 and 180.");

        var zone = await _context.Zones.FindAsync(id)
            ?? throw new NotFoundException($"Zone '{id}' not found.");

        if (string.IsNullOrWhiteSpace(request.Name))
            throw new BusinessRuleException("Zone Name is required.");

        if (await _context.Zones.AnyAsync(z => z.Id != id && z.Name.ToLower() == request.Name.Trim().ToLower()))
            throw new ConflictException($"Zone Name '{request.Name}' already exists.");

        if (!string.IsNullOrWhiteSpace(request.Status))
            zone.Status = NormalizeAllowedStatus(request.Status);

        zone.Name = request.Name.Trim();
        zone.Location = request.Location;
        zone.Pincode = request.Pincode;
        zone.Description = request.Description;
        zone.Latitude = request.Latitude;
        zone.Longitude = request.Longitude;

        if (!string.IsNullOrWhiteSpace(request.AdminId) && request.AdminId != zone.AdminId)
        {
            var admin = await ValidateAssignableZoneAdminAsync(request.AdminId, excludeZoneId: zone.Id);
            zone.AdminId = admin.Id;
            zone.AdminName = admin.Name;
            admin.ZoneId = zone.Id;
            admin.ZoneName = zone.Name;
        }

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated zone", $"Zone {zone.Id} ({zone.Name})");
    }

    /// <summary>Validates and updates zone Active/Deactivated status, logs an audit entry, and returns affected meter count.</summary>
    public async Task<object> UpdateStatusAsync(ClaimsPrincipal caller, string id, string status)
    {
        var normalizedStatus = NormalizeAllowedStatus(status);

        var zone = await _context.Zones.FindAsync(id)
            ?? throw new NotFoundException($"Zone '{id}' not found.");

        zone.Status = normalizedStatus;
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, $"{normalizedStatus} zone", $"Zone {zone.Id}");

        var affectedMeters = await _context.Meters.CountAsync(m => m.ZoneId == id && m.Status == "Active");
        return new { zone.Id, zone.Status, affectedMeters };
    }

    /// <summary>Hard-deletes an empty zone (zones with meters must be soft-deactivated instead).</summary>
    public async Task DeleteZoneAsync(ClaimsPrincipal caller, string id)
    {
        var zone = await _context.Zones.FindAsync(id)
            ?? throw new NotFoundException($"Zone '{id}' not found.");

        if (await _context.Meters.AnyAsync(m => m.ZoneId == id))
            throw new ConflictException("Cannot hard-delete a zone that has meters. Deactivate the zone instead.");

        _context.Zones.Remove(zone);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Deleted zone", $"Zone {zone.Id}");
    }

    /// <summary>Verifies an assigned administrator exists, holds zone_admin role, is active, and is not assigned elsewhere.</summary>
    private async Task<User> ValidateAssignableZoneAdminAsync(string adminId, string? excludeZoneId)
    {
        var admin = await _context.Users.FindAsync(adminId)
            ?? throw new BusinessRuleException($"Assigned Admin '{adminId}' was not found.");

        if (!admin.Role.Equals("zone_admin", StringComparison.OrdinalIgnoreCase))
            throw new BusinessRuleException("Assigned zone administrator must have the 'zone_admin' role.");

        if (admin.Status.Equals("Deactivated", StringComparison.OrdinalIgnoreCase))
            throw new BusinessRuleException("Cannot assign a deactivated administrator to a zone.");

        var existingZone = await _context.Zones
            .AsNoTracking()
            .FirstOrDefaultAsync(z => z.AdminId == adminId && (excludeZoneId == null || z.Id != excludeZoneId));

        if (existingZone != null)
            throw new ConflictException($"Administrator '{admin.Name}' is already assigned to zone '{existingZone.Name}' ({existingZone.Id}).");

        return admin;
    }

    private static string NormalizeAllowedStatus(string status)
    {
        var match = AllowedStatuses.FirstOrDefault(s => s.Equals(status?.Trim(), StringComparison.OrdinalIgnoreCase));
        return match ?? throw new BusinessRuleException("Zone status must be 'Active' or 'Deactivated'.");
    }
}
