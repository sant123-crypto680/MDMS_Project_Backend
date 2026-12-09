using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.DTOs;

namespace MDMS_PRoject_Backend.Services;

public interface ISettingsService
{
    Task<object> GetProfileAsync(ClaimsPrincipal caller);
    Task UpdateProfileAsync(ClaimsPrincipal caller, UpdateProfileSettingsRequest request);
    Task<List<ZoneSettingsDto>> GetAllZoneSettingsAsync(ClaimsPrincipal caller, string? zoneId);
    Task<ZoneSettingsDto> GetZoneSettingsByIdAsync(ClaimsPrincipal caller, string id);
    Task<ZoneSettingsDto> GetZoneSettingsAsync(ClaimsPrincipal caller, string? zoneId);
    Task<ZoneSettingsDto> CreateZoneSettingsAsync(ClaimsPrincipal caller, ZoneSettingsDto request);
    Task<ZoneSettingsDto> UpdateZoneSettingsAsync(ClaimsPrincipal caller, UpdateZoneSettingsRequest request);
    Task UpdateZoneSettingsByIdAsync(ClaimsPrincipal caller, string id, UpdateZoneSettingsRequest request);
    Task DeleteZoneSettingsAsync(ClaimsPrincipal caller, string id);
    Task<EnterpriseSettingsDto> GetEnterpriseSettingsAsync();
    Task<EnterpriseSettingsDto> UpdateEnterpriseSettingsAsync(ClaimsPrincipal caller, UpdateEnterpriseSettingsRequest request, string? id = null);
}

public class SettingsService : ISettingsService
{
    private readonly ApplicationDbContext _context;
    private readonly AuditService _audit;

    public SettingsService(ApplicationDbContext context, AuditService audit)
    {
        _context = context;
        _audit = audit;
    }

    /// <summary>Returns personal profile fields, language/theme settings, and email/SMS notification preferences for the caller.</summary>
    public async Task<object> GetProfileAsync(ClaimsPrincipal caller)
    {
        var userId = caller.GetUserId();
        var user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId)
            ?? throw new NotFoundException("User profile not found.");

        return new
        {
            user.Id,
            user.Name,
            user.Email,
            user.Phone,
            user.Address,
            user.Role,
            user.ZoneId,
            user.ZoneName,
            user.NotificationPrefs,
            user.PreferredLanguage,
            user.Theme
        };
    }

    /// <summary>Updates notification preferences for the authenticated user and logs the update.</summary>
    public async Task UpdateProfileAsync(ClaimsPrincipal caller, UpdateProfileSettingsRequest request)
    {
        var userId = caller.GetUserId();
        var user = await _context.Users.FindAsync(userId)
            ?? throw new NotFoundException("User profile not found.");

        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            var email = request.Email.Trim();
            if (!email.Contains('@'))
                throw new BusinessRuleException("A valid email address is required.");

            var emailInUse = await _context.Users.AnyAsync(u =>
                u.Id != userId && u.Email.ToLower() == email.ToLower());
            if (emailInUse)
                throw new BusinessRuleException("That email address is already in use.");

            user.Email = email;
        }

        if (!string.IsNullOrWhiteSpace(request.NotificationPrefs)) user.NotificationPrefs = request.NotificationPrefs;
        if (!string.IsNullOrWhiteSpace(request.PreferredLanguage)) user.PreferredLanguage = request.PreferredLanguage;
        if (!string.IsNullOrWhiteSpace(request.Theme)) user.Theme = request.Theme;

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated profile settings", $"User {user.Id}");
    }

    /// <summary>Lists ZoneSettings DTOs restricted to the caller's assigned zone (or selected zone for Enterprise).</summary>
    public async Task<List<ZoneSettingsDto>> GetAllZoneSettingsAsync(ClaimsPrincipal caller, string? zoneId)
    {
        var query = _context.ZoneSettings.AsNoTracking().AsQueryable();

        if (caller.IsZoneAdmin())
            zoneId = caller.GetZoneId();

        if (!string.IsNullOrEmpty(zoneId))
            query = query.Where(s => s.ZoneId == zoneId);

        return await query.Select(s => s.ToDto()).ToListAsync();
    }

    /// <summary>Retrieves a single ZoneSettings DTO after validating zone access.</summary>
    public async Task<ZoneSettingsDto> GetZoneSettingsByIdAsync(ClaimsPrincipal caller, string id)
    {
        var settings = await _context.ZoneSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id)
            ?? throw new NotFoundException($"ZoneSettings '{id}' not found.");

        if (!caller.CanAccessZone(settings.ZoneId))
            throw new ForbiddenException("Zone Admins can only access settings for their own zone.");

        return settings.ToDto();
    }

    /// <summary>Retrieves alert threshold settings for the Zone Admin's own zone (or Enterprise's requested zone).</summary>
    public async Task<ZoneSettingsDto> GetZoneSettingsAsync(ClaimsPrincipal caller, string? zoneId)
    {
        if (caller.IsZoneAdmin() && !string.IsNullOrWhiteSpace(zoneId) && zoneId != caller.GetZoneId())
            throw new ForbiddenException("Zone Admins can only access settings for their own zone.");

        var targetZoneId = caller.IsZoneAdmin() ? caller.GetZoneId() : zoneId;
        if (string.IsNullOrWhiteSpace(targetZoneId))
            throw new BusinessRuleException("ZoneId is required.");

        if (!caller.CanAccessZone(targetZoneId))
            throw new ForbiddenException("Zone Admins can only access settings for their own zone.");

        var settings = await _context.ZoneSettings.AsNoTracking().FirstOrDefaultAsync(s => s.ZoneId == targetZoneId)
            ?? throw new NotFoundException($"Settings for zone '{targetZoneId}' not found.");

        return settings.ToDto();
    }

    /// <summary>Creates a ZoneSettings record (Enterprise Admin only).</summary>
    public async Task<ZoneSettingsDto> CreateZoneSettingsAsync(ClaimsPrincipal caller, ZoneSettingsDto request)
    {
        var settings = new ZoneSettings
        {
            Id = string.IsNullOrWhiteSpace(request.Id) ? $"ZST-{Guid.NewGuid().ToString("N")[..6].ToUpper()}" : request.Id.Trim(),
            ZoneId = request.ZoneId,
            HighConsumptionThreshold = request.HighConsumptionThreshold,
            LowConsumptionThreshold = request.LowConsumptionThreshold,
            AbnormalReadingFrequency = request.AbnormalReadingFrequency,
            InactiveMeterHours = request.InactiveMeterHours,
            NotifyEmail = request.NotifyEmail,
            NotifySms = request.NotifySms,
            NotifyInApp = request.NotifyInApp
        };

        _context.ZoneSettings.Add(settings);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Created zone settings", $"ZoneSettings {settings.Id}");
        return settings.ToDto();
    }

    /// <summary>Updates threshold and email/SMS preferences for the permitted zone and records an audit trail entry.</summary>
    public async Task<ZoneSettingsDto> UpdateZoneSettingsAsync(ClaimsPrincipal caller, UpdateZoneSettingsRequest request)
    {
        if (caller.IsZoneAdmin() && !string.IsNullOrWhiteSpace(request.ZoneId) && request.ZoneId != caller.GetZoneId())
            throw new ForbiddenException("Zone Admins can only update settings for their own zone.");

        var targetZoneId = caller.IsZoneAdmin() ? caller.GetZoneId() : request.ZoneId;
        if (string.IsNullOrWhiteSpace(targetZoneId))
            throw new BusinessRuleException("ZoneId is required.");

        if (!caller.CanAccessZone(targetZoneId))
            throw new ForbiddenException("Zone Admins can only update settings for their own zone.");

        var settings = await _context.ZoneSettings.FirstOrDefaultAsync(s => s.ZoneId == targetZoneId)
            ?? throw new NotFoundException($"Settings for zone '{targetZoneId}' not found.");

        settings.HighConsumptionThreshold = request.HighConsumptionThreshold;
        settings.LowConsumptionThreshold = request.LowConsumptionThreshold;
        settings.AbnormalReadingFrequency = request.AbnormalReadingFrequency;
        settings.InactiveMeterHours = request.InactiveMeterHours;
        settings.NotifyEmail = request.NotifyEmail;
        settings.NotifySms = request.NotifySms;
        settings.NotifyInApp = request.NotifyInApp;

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated zone settings", $"Zone {targetZoneId}");
        return settings.ToDto();
    }

    /// <summary>Updates a ZoneSettings record by ID within caller zone scope and records an audit trail entry.</summary>
    public async Task UpdateZoneSettingsByIdAsync(ClaimsPrincipal caller, string id, UpdateZoneSettingsRequest request)
    {
        var settings = await _context.ZoneSettings.FindAsync(id)
            ?? throw new NotFoundException($"ZoneSettings '{id}' not found.");

        if (!caller.CanAccessZone(settings.ZoneId))
            throw new ForbiddenException("Zone Admins can only update settings for their own zone.");

        settings.HighConsumptionThreshold = request.HighConsumptionThreshold;
        settings.LowConsumptionThreshold = request.LowConsumptionThreshold;
        settings.AbnormalReadingFrequency = request.AbnormalReadingFrequency;
        settings.InactiveMeterHours = request.InactiveMeterHours;
        settings.NotifyEmail = request.NotifyEmail;
        settings.NotifySms = request.NotifySms;
        settings.NotifyInApp = request.NotifyInApp;

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated zone settings", $"Zone {settings.ZoneId}");
    }

    /// <summary>Deletes a ZoneSettings record (Enterprise Admin only).</summary>
    public async Task DeleteZoneSettingsAsync(ClaimsPrincipal caller, string id)
    {
        var settings = await _context.ZoneSettings.FindAsync(id)
            ?? throw new NotFoundException($"ZoneSettings '{id}' not found.");

        _context.ZoneSettings.Remove(settings);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Deleted zone settings", $"ZoneSettings {id}");
    }

    /// <summary>Retrieves the singleton EnterpriseSettings configuration DTO.</summary>
    public async Task<EnterpriseSettingsDto> GetEnterpriseSettingsAsync()
    {
        var settings = await _context.EnterpriseSettings.AsNoTracking().FirstOrDefaultAsync()
            ?? throw new NotFoundException("Enterprise settings not found.");
        return settings.ToDto();
    }

    /// <summary>Validates and updates organization-wide policies/defaults and records an audit entry.</summary>
    public async Task<EnterpriseSettingsDto> UpdateEnterpriseSettingsAsync(ClaimsPrincipal caller, UpdateEnterpriseSettingsRequest request, string? id = null)
    {
        if (request.AutoLogoutMinutes < 1 || request.DataRetentionDays < 1 || request.AuditLogRetentionDays < 1)
            throw new BusinessRuleException("Retention days and auto-logout minutes must be positive numbers.");

        var settings = string.IsNullOrWhiteSpace(id)
            ? await _context.EnterpriseSettings.FirstOrDefaultAsync()
            : await _context.EnterpriseSettings.FindAsync(id);

        if (settings == null)
            throw new NotFoundException("Enterprise settings not found.");

        settings.DataRetentionDays = request.DataRetentionDays;
        settings.AutoLogoutMinutes = request.AutoLogoutMinutes;
        settings.AuditLogRetentionDays = request.AuditLogRetentionDays;
        settings.TimeZone = request.TimeZone;
        settings.DefaultLanguage = request.DefaultLanguage;
        settings.Currency = request.Currency;
        settings.NotificationDefaults = request.NotificationDefaults;

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated enterprise settings", "EnterpriseSettings");
        return settings.ToDto();
    }
}
