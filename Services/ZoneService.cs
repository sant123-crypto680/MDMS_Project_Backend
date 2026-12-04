using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.Common;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Utils;

namespace MDMS_PRoject_Backend.Services;

public interface IZoneService
{
    Task<object> GetZonesAsync(ClaimsPrincipal caller, string? status, string? search, string? sortBy, int? page, int pageSize);
    Task<Zone> GetZoneByIdAsync(ClaimsPrincipal caller, string id);
    Task<object> GetDeactivationImpactAsync(string id);
    Task<object> GetZoneCustomersAsync(ClaimsPrincipal caller, string zoneId);
    Task<Zone> CreateZoneAsync(ClaimsPrincipal caller, CreateZoneRequest request);
    Task UpdateZoneAsync(ClaimsPrincipal caller, string id, UpdateZoneRequest request);
    Task<object> UpdateStatusAsync(ClaimsPrincipal caller, string id, string status);
    Task DeleteZoneAsync(ClaimsPrincipal caller, string id);
}

public class ZoneService : IZoneService
{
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

    public async Task<object> GetZonesAsync(ClaimsPrincipal caller, string? status, string? search, string? sortBy, int? page, int pageSize)
    {
        var query = _context.Zones.Include(z => z.Admin).Include(z => z.Settings).AsQueryable();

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
            "name_desc"   => query.OrderByDescending(z => z.Name),
            "meters_desc" => query.OrderByDescending(z => z.TotalMeters),
            "meters_asc"  => query.OrderBy(z => z.TotalMeters),
            "created_desc"=> query.OrderByDescending(z => z.CreatedAt),
            _             => query.OrderBy(z => z.Name)
        };

        if (page.HasValue)
            return await query.ToPagedResultAsync(page.Value, pageSize);

        return await query.ToListAsync();
    }

    public async Task<Zone> GetZoneByIdAsync(ClaimsPrincipal caller, string id)
    {
        if (!caller.CanAccessZone(id))
            throw new ForbiddenException("You do not have permission to view this zone.");

        var zone = await _context.Zones
            .Include(z => z.Admin)
            .Include(z => z.Settings)
            .FirstOrDefaultAsync(z => z.Id == id);

        return zone ?? throw new NotFoundException($"Zone '{id}' not found.");
    }

    public async Task<object> GetDeactivationImpactAsync(string id)
    {
        var zone = await _context.Zones.FindAsync(id)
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

    public async Task<object> GetZoneCustomersAsync(ClaimsPrincipal caller, string zoneId)
    {
        if (!caller.CanAccessZone(zoneId))
            throw new ForbiddenException("Zone Admins can only view customers in their own zone.");

        if (!await _context.Zones.AnyAsync(z => z.Id == zoneId))
            throw new NotFoundException($"Zone '{zoneId}' not found.");

        return await _context.Users
            .Where(u => u.ZoneId == zoneId && u.Role == "end_user")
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

    public async Task<Zone> CreateZoneAsync(ClaimsPrincipal caller, CreateZoneRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new BusinessRuleException("Zone Name is required.");

        var zoneId = string.IsNullOrWhiteSpace(request.Id)
            ? $"ZN-{Guid.NewGuid().ToString("N")[..4].ToUpper()}"
            : request.Id.Trim();

        if (await _context.Zones.AnyAsync(z => z.Id == zoneId || z.Name.ToLower() == request.Name.Trim().ToLower()))
            throw new ConflictException($"Zone ID '{zoneId}' or Name '{request.Name}' already exists.");

        await using var tx = await _context.Database.BeginTransactionAsync();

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

        if (!string.IsNullOrWhiteSpace(request.AdminId))
        {
            adminToEmail = await _context.Users.FindAsync(request.AdminId)
                ?? throw new BusinessRuleException($"Assigned Admin '{request.AdminId}' was not found.");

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

            adminToEmail = new User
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
            adminToEmail.PasswordHash = new PasswordHasher<User>().HashPassword(adminToEmail, Guid.NewGuid().ToString("N"));
            _context.Users.Add(adminToEmail);

            zone.AdminId = adminToEmail.Id;
            zone.AdminName = adminToEmail.Name;
        }

        _context.Zones.Add(zone);
        _context.ZoneSettings.Add(new ZoneSettings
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
        });

        await _context.SaveChangesAsync();

        if (adminToEmail != null)
        {
            var (_, setupLink) = await _tokenService.CreateActionTokenAsync(_context, adminToEmail.Id, "setup", expiryMinutes: 1440);
            await _emailService.SendAccountSetupEmailAsync(adminToEmail.Email, adminToEmail.Name, adminToEmail.Role, zone.Name, setupLink);
        }

        await _audit.LogAsync(caller, "Created zone", $"Zone {zone.Id} ({zone.Name})");
        await tx.CommitAsync();

        return zone;
    }

    public async Task UpdateZoneAsync(ClaimsPrincipal caller, string id, UpdateZoneRequest request)
    {
        if (!string.IsNullOrEmpty(request.Id) && id != request.Id)
            throw new BusinessRuleException("ID mismatch.");

        var zone = await _context.Zones.FindAsync(id)
            ?? throw new NotFoundException($"Zone '{id}' not found.");

        if (string.IsNullOrWhiteSpace(request.Name))
            throw new BusinessRuleException("Zone Name is required.");

        if (await _context.Zones.AnyAsync(z => z.Id != id && z.Name.ToLower() == request.Name.Trim().ToLower()))
            throw new ConflictException($"Zone Name '{request.Name}' already exists.");

        zone.Name = request.Name.Trim();
        zone.Location = request.Location;
        zone.Pincode = request.Pincode;
        zone.Description = request.Description;
        zone.Latitude = request.Latitude;
        zone.Longitude = request.Longitude;
        if (!string.IsNullOrWhiteSpace(request.Status)) zone.Status = request.Status;

        if (!string.IsNullOrWhiteSpace(request.AdminId) && request.AdminId != zone.AdminId)
        {
            var admin = await _context.Users.FindAsync(request.AdminId)
                ?? throw new BusinessRuleException($"Assigned Admin '{request.AdminId}' was not found.");
            zone.AdminId = admin.Id;
            zone.AdminName = admin.Name;
            admin.ZoneId = zone.Id;
            admin.ZoneName = zone.Name;
        }

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated zone", $"Zone {zone.Id} ({zone.Name})");
    }

    public async Task<object> UpdateStatusAsync(ClaimsPrincipal caller, string id, string status)
    {
        var zone = await _context.Zones.FindAsync(id)
            ?? throw new NotFoundException($"Zone '{id}' not found.");

        zone.Status = status;
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, $"{status} zone", $"Zone {zone.Id}");

        return new { zone.Id, zone.Status, affectedMeters = zone.TotalMeters };
    }

    public async Task DeleteZoneAsync(ClaimsPrincipal caller, string id)
    {
        var zone = await _context.Zones.FindAsync(id)
            ?? throw new NotFoundException($"Zone '{id}' not found.");

        _context.Zones.Remove(zone);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Deleted zone", $"Zone {zone.Id}");
    }
}
