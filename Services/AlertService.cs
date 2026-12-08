using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Utils;

namespace MDMS_PRoject_Backend.Services;

public interface IAlertService
{
    Task<object> GetAlertsAsync(ClaimsPrincipal caller, string? zoneId, string? meterId, string? severity, string? status, string? search, string? sortBy, int? page, int pageSize);
    Task<AlertDto> GetAlertByIdAsync(ClaimsPrincipal caller, string id);
    Task<AlertDto> CreateAlertAsync(ClaimsPrincipal caller, CreateAlertRequest request);
    Task UpdateAlertAsync(ClaimsPrincipal caller, string id, UpdateAlertRequest request);
    Task<object> UpdateAlertStatusAsync(ClaimsPrincipal caller, string id, string status);
    Task DeleteAlertAsync(ClaimsPrincipal caller, string id);
}

public class AlertService : IAlertService
{
    private readonly ApplicationDbContext _context;
    private readonly AuditService _audit;

    public AlertService(ApplicationDbContext context, AuditService audit)
    {
        _context = context;
        _audit = audit;
    }

    /// <summary>Queries alerts within customer/zone/enterprise scope using server-side search, filters, sorting, and paging.</summary>
    public async Task<object> GetAlertsAsync(
        ClaimsPrincipal caller,
        string? zoneId,
        string? meterId,
        string? severity,
        string? status,
        string? search,
        string? sortBy,
        int? page,
        int pageSize)
    {
        var query = _context.Alerts.AsNoTracking().Include(a => a.Zone).AsQueryable();

        if (caller.IsZoneAdmin())
        {
            zoneId = caller.GetZoneId();
        }
        else if (caller.IsEndUser())
        {
            var myUserId = caller.GetUserId();
            var myMeterIds = _context.Meters.Where(m => m.OwnerId == myUserId).Select(m => m.Id);
            query = query.Where(a =>
                a.CustomerId == myUserId ||
                (a.MeterId != null && myMeterIds.Contains(a.MeterId)));
        }

        if (!string.IsNullOrEmpty(zoneId))   query = query.Where(a => a.ZoneId == zoneId);
        if (!string.IsNullOrEmpty(meterId))  query = query.Where(a => a.MeterId == meterId);
        if (!string.IsNullOrEmpty(severity)) query = query.Where(a => a.Severity.ToLower() == severity.ToLower());
        if (!string.IsNullOrEmpty(status))   query = query.Where(a => a.Status.ToLower() == status.ToLower());
        if (!string.IsNullOrEmpty(search))
        {
            var s = search.ToLower();
            query = query.Where(a =>
                a.Message.ToLower().Contains(s) ||
                a.Type.ToLower().Contains(s) ||
                (a.MeterId != null && a.MeterId.ToLower().Contains(s)));
        }

        query = sortBy switch
        {
            "date_asc"      => query.OrderBy(a => a.CreatedAt),
            "severity_asc"  => query.OrderBy(a => a.Severity),
            "severity_desc" => query.OrderByDescending(a => a.Severity),
            "status_asc"    => query.OrderBy(a => a.Status),
            "zone_asc"      => query.OrderBy(a => a.ZoneName),
            _               => query.OrderByDescending(a => a.CreatedAt)
        };

        var dtoQuery = query.Select(a => new AlertDto
        {
            Id = a.Id,
            ZoneId = a.ZoneId,
            ZoneName = a.ZoneName ?? (a.Zone != null ? a.Zone.Name : null),
            MeterId = a.MeterId,
            CustomerId = a.CustomerId,
            Type = a.Type,
            Severity = a.Severity,
            Status = a.Status,
            Message = a.Message,
            Consumption = a.Consumption,
            Threshold = a.Threshold,
            PeriodStart = a.PeriodStart,
            PeriodEnd = a.PeriodEnd,
            CreatedAt = a.CreatedAt
        });

        if (page.HasValue)
            return await dtoQuery.ToPagedResultAsync(page.Value, pageSize);

        return await dtoQuery.ToListAsync();
    }

    /// <summary>Returns a single alert DTO after confirming customer ownership or zone scope.</summary>
    public async Task<AlertDto> GetAlertByIdAsync(ClaimsPrincipal caller, string id)
    {
        var alert = await _context.Alerts.AsNoTracking()
            .Include(a => a.Zone)
            .FirstOrDefaultAsync(a => a.Id == id)
            ?? throw new NotFoundException($"Alert '{id}' not found.");

        if (caller.IsZoneAdmin() && alert.ZoneId != caller.GetZoneId())
            throw new ForbiddenException("Zone Admins can only view alerts in their assigned zone.");

        if (caller.IsEndUser())
        {
            var myUserId = caller.GetUserId();
            var ownsMeter = alert.MeterId != null &&
                            await _context.Meters.AnyAsync(m => m.Id == alert.MeterId && m.OwnerId == myUserId);
            if (alert.CustomerId != myUserId && !ownsMeter)
                throw new ForbiddenException("You do not have permission to view this alert.");
        }

        return alert.ToDto();
    }

    /// <summary>Creates an alert inside permitted zone scope, validating any optional meter belongs to that zone.</summary>
    public async Task<AlertDto> CreateAlertAsync(ClaimsPrincipal caller, CreateAlertRequest request)
    {
        var targetZoneId = caller.IsZoneAdmin() ? caller.GetZoneId()! : request.ZoneId;
        if (string.IsNullOrWhiteSpace(targetZoneId))
            throw new BusinessRuleException("ZoneId is required.");

        var zone = await _context.Zones.FindAsync(targetZoneId)
            ?? throw new BusinessRuleException($"Zone '{targetZoneId}' not found.");

        string? customerId = null;
        if (!string.IsNullOrWhiteSpace(request.MeterId))
        {
            var meter = await _context.Meters.AsNoTracking().FirstOrDefaultAsync(m => m.Id == request.MeterId)
                ?? throw new BusinessRuleException($"Meter '{request.MeterId}' not found.");
            if (meter.ZoneId != targetZoneId)
                throw new BusinessRuleException($"Meter '{request.MeterId}' does not belong to zone '{targetZoneId}'.");
            customerId = meter.OwnerId;
        }

        var alert = new Alert
        {
            Id = string.IsNullOrWhiteSpace(request.Id) ? $"ALT-{Guid.NewGuid().ToString("N")[..6].ToUpper()}" : request.Id.Trim(),
            ZoneId = zone.Id,
            ZoneName = zone.Name,
            MeterId = request.MeterId,
            CustomerId = customerId,
            Type = string.IsNullOrWhiteSpace(request.Type) ? "High consumption" : request.Type.Trim(),
            Severity = string.IsNullOrWhiteSpace(request.Severity) ? "Warning" : request.Severity.Trim(),
            Status = string.IsNullOrWhiteSpace(request.Status) ? "Pending" : request.Status.Trim(),
            Message = request.Message,
            CreatedAt = DateTime.UtcNow
        };

        _context.Alerts.Add(alert);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Created alert", $"Alert {alert.Id}");
        return alert.ToDto();
    }

    /// <summary>Updates alert fields within permitted zone scope and logs the change to AuditLogs.</summary>
    public async Task UpdateAlertAsync(ClaimsPrincipal caller, string id, UpdateAlertRequest request)
    {
        if (!string.IsNullOrEmpty(request.Id) && id != request.Id)
            throw new BusinessRuleException("ID mismatch.");

        var alert = await _context.Alerts.FindAsync(id)
            ?? throw new NotFoundException($"Alert '{id}' not found.");

        if (!caller.CanAccessZone(alert.ZoneId))
            throw new ForbiddenException("Zone Admins can only modify alerts in their assigned zone.");

        var targetZoneId = caller.IsEnterprise() && !string.IsNullOrWhiteSpace(request.ZoneId)
            ? request.ZoneId
            : alert.ZoneId;

        string? customerId = null;
        if (!string.IsNullOrWhiteSpace(request.MeterId))
        {
            var meter = await _context.Meters.AsNoTracking().FirstOrDefaultAsync(m => m.Id == request.MeterId)
                ?? throw new BusinessRuleException($"Meter '{request.MeterId}' not found.");
            if (meter.ZoneId != targetZoneId)
                throw new BusinessRuleException($"Meter '{request.MeterId}' does not belong to zone '{targetZoneId}'.");
            customerId = meter.OwnerId;
        }

        alert.ZoneId = targetZoneId;
        alert.MeterId = request.MeterId;
        alert.CustomerId = customerId;
        alert.Type = request.Type;
        alert.Severity = request.Severity;
        alert.Status = request.Status;
        alert.Message = request.Message;

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated alert", $"Alert {alert.Id} ({alert.Status})");
    }

    /// <summary>Transitions an alert's status inside zone scope and writes an audit record.</summary>
    public async Task<object> UpdateAlertStatusAsync(ClaimsPrincipal caller, string id, string status)
    {
        var alert = await _context.Alerts.FindAsync(id)
            ?? throw new NotFoundException($"Alert '{id}' not found.");

        if (!caller.CanAccessZone(alert.ZoneId))
            throw new ForbiddenException("Zone Admins can only change alert status in their assigned zone.");

        alert.Status = status;
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, $"Alert {status}", $"Alert {alert.Id}");
        return new { alert.Id, alert.Status };
    }

    /// <summary>Deletes an alert record (Enterprise only) and records an audit entry.</summary>
    public async Task DeleteAlertAsync(ClaimsPrincipal caller, string id)
    {
        var alert = await _context.Alerts.FindAsync(id)
            ?? throw new NotFoundException($"Alert '{id}' not found.");

        _context.Alerts.Remove(alert);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Deleted alert", $"Alert {alert.Id}");
    }
}
