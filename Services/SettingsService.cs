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
    Task<ZoneSettings> GetZoneSettingsAsync(ClaimsPrincipal caller, string? zoneId);
    Task<ZoneSettings> UpdateZoneSettingsAsync(ClaimsPrincipal caller, UpdateZoneSettingsRequest request);
    Task<EnterpriseSettings> GetEnterpriseSettingsAsync();
    Task<EnterpriseSettings> UpdateEnterpriseSettingsAsync(ClaimsPrincipal caller, UpdateEnterpriseSettingsRequest request);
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

    public async Task<object> GetProfileAsync(ClaimsPrincipal caller)
    {
        var userId = caller.GetUserId();
        var user = await _context.Users.FindAsync(userId)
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

    public async Task UpdateProfileAsync(ClaimsPrincipal caller, UpdateProfileSettingsRequest request)
    {
        var userId = caller.GetUserId();
        var user = await _context.Users.FindAsync(userId)
            ?? throw new NotFoundException("User profile not found.");

        if (!string.IsNullOrWhiteSpace(request.Name)) user.Name = request.Name.Trim();
        user.Phone = request.Phone;
        user.Address = request.Address;
        if (!string.IsNullOrWhiteSpace(request.NotificationPrefs)) user.NotificationPrefs = request.NotificationPrefs;
        if (!string.IsNullOrWhiteSpace(request.PreferredLanguage)) user.PreferredLanguage = request.PreferredLanguage;
        if (!string.IsNullOrWhiteSpace(request.Theme)) user.Theme = request.Theme;

        await _context.SaveChangesAsync();
    }

    public async Task<ZoneSettings> GetZoneSettingsAsync(ClaimsPrincipal caller, string? zoneId)
    {
        var targetZoneId = caller.IsZoneAdmin() ? caller.GetZoneId() : zoneId;
        if (string.IsNullOrWhiteSpace(targetZoneId))
            throw new BusinessRuleException("ZoneId is required.");

        if (!caller.CanAccessZone(targetZoneId))
            throw new ForbiddenException("Zone Admins can only access settings for their own zone.");

        return await _context.ZoneSettings.FirstOrDefaultAsync(s => s.ZoneId == targetZoneId)
            ?? throw new NotFoundException($"Settings for zone '{targetZoneId}' not found.");
    }

    public async Task<ZoneSettings> UpdateZoneSettingsAsync(ClaimsPrincipal caller, UpdateZoneSettingsRequest request)
    {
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
        return settings;
    }

    public async Task<EnterpriseSettings> GetEnterpriseSettingsAsync()
    {
        return await _context.EnterpriseSettings.FirstOrDefaultAsync()
            ?? throw new NotFoundException("Enterprise settings not found.");
    }

    public async Task<EnterpriseSettings> UpdateEnterpriseSettingsAsync(ClaimsPrincipal caller, UpdateEnterpriseSettingsRequest request)
    {
        if (request.AutoLogoutMinutes < 1 || request.DataRetentionDays < 1 || request.AuditLogRetentionDays < 1)
            throw new BusinessRuleException("Retention days and auto-logout minutes must be positive numbers.");

        var settings = await _context.EnterpriseSettings.FirstOrDefaultAsync()
            ?? throw new NotFoundException("Enterprise settings not found.");

        settings.DataRetentionDays = request.DataRetentionDays;
        settings.AutoLogoutMinutes = request.AutoLogoutMinutes;
        settings.AuditLogRetentionDays = request.AuditLogRetentionDays;
        settings.TimeZone = request.TimeZone;
        settings.DefaultLanguage = request.DefaultLanguage;
        settings.Currency = request.Currency;
        settings.NotificationDefaults = request.NotificationDefaults;

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated enterprise settings", "EnterpriseSettings");
        return settings;
    }
}
