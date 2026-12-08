using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Utils;

namespace MDMS_PRoject_Backend.Services;

public interface IAnalyticsService
{
    Task<ConsumptionGraphDto> GetConsumptionChartAsync(ClaimsPrincipal caller, string scope, string? scopeId, string range, DateTime? referenceDate);
    Task<ConsumptionGraphDto> GetMeterChartAsync(ClaimsPrincipal caller, string meterId, string range, DateTime? referenceDate);
    Task<List<HeatMapZoneDto>> GetEnterpriseHeatMapAsync(string period);
}

public class AnalyticsService : IAnalyticsService
{
    private readonly ApplicationDbContext _context;

    public AnalyticsService(ApplicationDbContext context)
    {
        _context = context;
    }

    /// <summary>Aggregates live MeterReadings into chart buckets (Day/Week/Month/Year) inside user, zone, or enterprise scope.</summary>
    public async Task<ConsumptionGraphDto> GetConsumptionChartAsync(
        ClaimsPrincipal caller,
        string scope,
        string? scopeId,
        string range,
        DateTime? referenceDate)
    {
        var normScope = string.IsNullOrWhiteSpace(scope) ? "user" : scope.Trim().ToLower();
        List<string> meterIds;

        switch (normScope)
        {
            case "user":
            {
                if (caller.IsEndUser() && !string.IsNullOrWhiteSpace(scopeId) && scopeId != caller.GetUserId())
                    throw new ForbiddenException("You cannot view consumption analytics for another customer.");

                var targetUserId = caller.IsEndUser() ? caller.GetUserId()! : (scopeId ?? caller.GetUserId()!);
                var targetUser = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == targetUserId)
                    ?? throw new NotFoundException($"User '{targetUserId}' not found.");

                if (!caller.CanAccessUser(targetUser.Id, targetUser.ZoneId))
                    throw new ForbiddenException("You cannot view consumption analytics for another customer.");

                meterIds = await _context.Meters.Where(m => m.OwnerId == targetUserId).Select(m => m.Id).ToListAsync();
                break;
            }
            case "zone":
            {
                if (caller.IsZoneAdmin() && !string.IsNullOrWhiteSpace(scopeId) && scopeId != caller.GetZoneId())
                    throw new ForbiddenException("You cannot view consumption analytics for another zone.");

                var targetZoneId = caller.IsZoneAdmin() ? caller.GetZoneId()! : (scopeId ?? string.Empty);
                if (string.IsNullOrWhiteSpace(targetZoneId))
                    throw new BusinessRuleException("scopeId (zoneId) is required for zone analytics.");

                if (!caller.CanAccessZone(targetZoneId))
                    throw new ForbiddenException("You cannot view consumption analytics for another zone.");

                meterIds = await _context.Meters.Where(m => m.ZoneId == targetZoneId).Select(m => m.Id).ToListAsync();
                break;
            }
            case "enterprise":
            {
                if (!caller.IsEnterprise())
                    throw new ForbiddenException("Only Enterprise Admins can access organization-wide analytics.");

                meterIds = await _context.Meters.Select(m => m.Id).ToListAsync();
                break;
            }
            default:
                throw new BusinessRuleException("Invalid scope. Allowed values: user, zone, enterprise.");
        }

        return await AggregateForMetersAsync(meterIds, range, referenceDate);
    }

    /// <summary>Builds a reading-derived time-series chart for a single meter after checking owner/zone permissions.</summary>
    public async Task<ConsumptionGraphDto> GetMeterChartAsync(ClaimsPrincipal caller, string meterId, string range, DateTime? referenceDate)
    {
        var meter = await _context.Meters.AsNoTracking().FirstOrDefaultAsync(m => m.Id == meterId)
            ?? throw new NotFoundException($"Meter '{meterId}' not found.");

        if (!caller.CanAccessUser(meter.OwnerId, meter.ZoneId))
            throw new ForbiddenException("You do not have permission to view this meter's analytics.");

        return await AggregateForMetersAsync(new List<string> { meter.Id }, range, referenceDate);
    }

    /// <summary>Computes per-zone consumption totals and normalized intensity percentages for the Enterprise heat-map.</summary>
    public async Task<List<HeatMapZoneDto>> GetEnterpriseHeatMapAsync(string period)
    {
        var now = DateTime.UtcNow;
        var normPeriod = string.IsNullOrWhiteSpace(period) ? "month" : period.Trim().ToLower();
        DateTime startUtc = normPeriod == "year"
            ? new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-11)
            : new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        var zones = await _context.Zones.AsNoTracking().Select(z => new { z.Id, z.Name }).ToListAsync();
        var zoneSums = await _context.MeterReadings
            .Where(r => r.Timestamp >= startUtc && r.Timestamp <= now && r.Meter != null)
            .GroupBy(r => r.Meter!.ZoneId)
            .Select(g => new { ZoneId = g.Key, Total = g.Sum(r => r.Consumption) })
            .ToListAsync();

        var pairs = zones.Select(z => (
            z.Id,
            z.Name,
            zoneSums.FirstOrDefault(s => s.ZoneId == z.Id)?.Total ?? 0.0
        ));

        return ReadingAggregator.ComputeHeatMap(pairs);
    }

    /// <summary>Queries the required historical reading window once and dispatches to the pure ReadingAggregator helpers.</summary>
    private async Task<ConsumptionGraphDto> AggregateForMetersAsync(List<string> meterIds, string range, DateTime? referenceDate)
    {
        var normRange = string.IsNullOrWhiteSpace(range) ? "month" : range.Trim().ToLower();
        var refUtc = (referenceDate ?? DateTime.UtcNow).ToUniversalTime();

        if (meterIds.Count == 0)
            return new ConsumptionGraphDto();

        // Determine total historical window needed (current + previous comparison period)
        DateTime windowStart;
        DateTime windowEnd;

        switch (normRange)
        {
            case "day":
                windowStart = refUtc.Date.AddDays(-1);
                windowEnd = refUtc.Date.AddDays(1);
                break;
            case "week":
                windowStart = refUtc.Date.AddDays(-13);
                windowEnd = refUtc.Date.AddDays(1);
                break;
            case "year":
                var curMonthStart = new DateTime(refUtc.Year, refUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                windowStart = curMonthStart.AddMonths(-23);
                windowEnd = curMonthStart.AddMonths(1);
                break;
            default: // month (Week 1 to Week 5)
                var mStart = new DateTime(refUtc.Year, refUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                windowStart = mStart.AddMonths(-1);
                windowEnd = mStart.AddMonths(1);
                break;
        }

        var rawReadings = await _context.MeterReadings
            .Where(r => meterIds.Contains(r.MeterId) && r.Timestamp >= windowStart && r.Timestamp < windowEnd)
            .Select(r => new ReadingPoint(r.Timestamp, r.Consumption))
            .ToListAsync();

        return normRange switch
        {
            "day"  => ReadingAggregator.AggregateDay(rawReadings, rawReadings, refUtc),
            "week" => ReadingAggregator.AggregateWeek(rawReadings, rawReadings, refUtc),
            "year" => ReadingAggregator.AggregateYear(rawReadings, rawReadings, refUtc),
            _      => ReadingAggregator.AggregateMonth(rawReadings, rawReadings, refUtc.Year, refUtc.Month)
        };
    }
}
