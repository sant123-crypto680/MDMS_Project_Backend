using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Utils;

namespace MDMS_PRoject_Backend.Services;

public interface ITariffService
{
    Task<List<TariffDto>> GetTariffsAsync();
    Task<TariffDto> GetTariffByIdAsync(string id);
    Task<TariffDto> CreateTariffAsync(ClaimsPrincipal caller, CreateTariffRequest request);
    Task UpdateTariffAsync(ClaimsPrincipal caller, string id, CreateTariffRequest request);
    Task DeleteTariffAsync(ClaimsPrincipal caller, string id);

    Task<List<TariffSlabDto>> GetTariffSlabsAsync(string? tariffId);
    Task<TariffSlabDto> GetTariffSlabByIdAsync(string id);
    Task<TariffSlabDto> CreateTariffSlabAsync(ClaimsPrincipal caller, CreateTariffSlabRequest request);
    Task UpdateTariffSlabAsync(ClaimsPrincipal caller, string id, CreateTariffSlabRequest request);
    Task DeleteTariffSlabAsync(ClaimsPrincipal caller, string id);

    Task<object> GetMeterReadingsAsync(ClaimsPrincipal caller, string? meterId, string? granularity, DateTime? from, DateTime? to, int? page, int pageSize);
    Task<MeterReadingDto> GetMeterReadingByIdAsync(ClaimsPrincipal caller, string id);
    Task<MeterReadingDto> CreateMeterReadingAsync(ClaimsPrincipal caller, CreateMeterReadingRequest request);
    Task UpdateMeterReadingAsync(ClaimsPrincipal caller, string id, CreateMeterReadingRequest request);
    Task DeleteMeterReadingAsync(ClaimsPrincipal caller, string id);

    Task<List<ConsumptionSeriesDto>> GetConsumptionSeriesAsync(ClaimsPrincipal caller, string? scope, string? scopeId, string? range);
    Task<ConsumptionSeriesDto> GetConsumptionSeriesByIdAsync(ClaimsPrincipal caller, string id);
    Task<ConsumptionSeriesDto> CreateConsumptionSeriesAsync(ClaimsPrincipal caller, CreateConsumptionSeriesRequest request);
    Task UpdateConsumptionSeriesAsync(ClaimsPrincipal caller, string id, CreateConsumptionSeriesRequest request);
    Task DeleteConsumptionSeriesAsync(ClaimsPrincipal caller, string id);
}

public class TariffService : ITariffService
{
    private readonly ApplicationDbContext _context;
    private readonly AuditService _audit;

    public TariffService(ApplicationDbContext context, AuditService audit)
    {
        _context = context;
        _audit = audit;
    }

    /// <summary>Lists all tariffs with their unit slabs ordered by Tariff ID.</summary>
    public async Task<List<TariffDto>> GetTariffsAsync()
    {
        var tariffs = await _context.Tariffs.AsNoTracking().Include(t => t.Slabs).OrderBy(t => t.Id).ToListAsync();
        return tariffs.Select(t => t.ToDto()).ToList();
    }

    /// <summary>Returns a single tariff schedule and its slabs by ID.</summary>
    public async Task<TariffDto> GetTariffByIdAsync(string id)
    {
        var tariff = await _context.Tariffs.AsNoTracking().Include(t => t.Slabs).FirstOrDefaultAsync(t => t.Id == id)
            ?? throw new NotFoundException($"Tariff '{id}' not found.");
        return tariff.ToDto();
    }

    /// <summary>Creates a new tariff category (Enterprise Admin only) and logs the change.</summary>
    public async Task<TariffDto> CreateTariffAsync(ClaimsPrincipal caller, CreateTariffRequest request)
    {
        var id = string.IsNullOrWhiteSpace(request.Id) ? $"TRF-{Guid.NewGuid().ToString("N")[..5].ToUpper()}" : request.Id.Trim();
        if (await _context.Tariffs.AnyAsync(t => t.Id == id))
            throw new ConflictException($"Tariff '{id}' already exists.");

        var tariff = new Tariff
        {
            Id = id,
            Category = request.Category,
            FixedCharge = request.FixedCharge,
            TaxPercent = request.TaxPercent,
            EffectiveFrom = request.EffectiveFrom ?? DateTime.UtcNow
        };
        _context.Tariffs.Add(tariff);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Created tariff", $"Tariff {tariff.Id}");
        return tariff.ToDto();
    }

    /// <summary>Updates tariff category charges/tax percentage (Enterprise Admin only).</summary>
    public async Task UpdateTariffAsync(ClaimsPrincipal caller, string id, CreateTariffRequest request)
    {
        if (!string.IsNullOrEmpty(request.Id) && id != request.Id)
            throw new BusinessRuleException("ID mismatch.");

        var tariff = await _context.Tariffs.FindAsync(id)
            ?? throw new NotFoundException($"Tariff '{id}' not found.");

        tariff.Category = request.Category;
        tariff.FixedCharge = request.FixedCharge;
        tariff.TaxPercent = request.TaxPercent;
        if (request.EffectiveFrom.HasValue) tariff.EffectiveFrom = request.EffectiveFrom.Value;

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated tariff", $"Tariff {tariff.Id}");
    }

    /// <summary>Deletes a tariff schedule (Enterprise Admin only) and logs to AuditLogs.</summary>
    public async Task DeleteTariffAsync(ClaimsPrincipal caller, string id)
    {
        var tariff = await _context.Tariffs.FindAsync(id)
            ?? throw new NotFoundException($"Tariff '{id}' not found.");

        _context.Tariffs.Remove(tariff);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Deleted tariff", $"Tariff {tariff.Id}");
    }

    /// <summary>Lists tariff rate slabs ordered by starting unit threshold.</summary>
    public async Task<List<TariffSlabDto>> GetTariffSlabsAsync(string? tariffId)
    {
        var query = _context.TariffSlabs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(tariffId)) query = query.Where(s => s.TariffId == tariffId);
        return await query.OrderBy(s => s.FromUnit).Select(s => s.ToDto()).ToListAsync();
    }

    /// <summary>Returns a tariff slab DTO by ID.</summary>
    public async Task<TariffSlabDto> GetTariffSlabByIdAsync(string id)
    {
        var slab = await _context.TariffSlabs.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id)
            ?? throw new NotFoundException($"TariffSlab '{id}' not found.");
        return slab.ToDto();
    }

    /// <summary>Creates a tariff slab (Enterprise Admin only) and logs the change.</summary>
    public async Task<TariffSlabDto> CreateTariffSlabAsync(ClaimsPrincipal caller, CreateTariffSlabRequest request)
    {
        var slab = new TariffSlab
        {
            Id = string.IsNullOrWhiteSpace(request.Id) ? $"SLB-{Guid.NewGuid().ToString("N")[..6].ToUpper()}" : request.Id.Trim(),
            TariffId = request.TariffId,
            FromUnit = request.FromUnit,
            ToUnit = request.ToUnit,
            RatePerUnit = request.RatePerUnit
        };
        _context.TariffSlabs.Add(slab);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Created tariff slab", $"TariffSlab {slab.Id}");
        return slab.ToDto();
    }

    /// <summary>Updates an existing tariff slab (Enterprise Admin only).</summary>
    public async Task UpdateTariffSlabAsync(ClaimsPrincipal caller, string id, CreateTariffSlabRequest request)
    {
        if (!string.IsNullOrEmpty(request.Id) && id != request.Id)
            throw new BusinessRuleException("ID mismatch.");

        var slab = await _context.TariffSlabs.FindAsync(id)
            ?? throw new NotFoundException($"TariffSlab '{id}' not found.");

        slab.TariffId = request.TariffId;
        slab.FromUnit = request.FromUnit;
        slab.ToUnit = request.ToUnit;
        slab.RatePerUnit = request.RatePerUnit;

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated tariff slab", $"TariffSlab {slab.Id}");
    }

    /// <summary>Deletes a tariff slab (Enterprise Admin only).</summary>
    public async Task DeleteTariffSlabAsync(ClaimsPrincipal caller, string id)
    {
        var slab = await _context.TariffSlabs.FindAsync(id)
            ?? throw new NotFoundException($"TariffSlab '{id}' not found.");

        _context.TariffSlabs.Remove(slab);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Deleted tariff slab", $"TariffSlab {slab.Id}");
    }

    /// <summary>Queries persisted meter readings within caller owner/zone scope, filtered by meter, granularity, and time window.</summary>
    public async Task<object> GetMeterReadingsAsync(
        ClaimsPrincipal caller,
        string? meterId,
        string? granularity,
        DateTime? from,
        DateTime? to,
        int? page,
        int pageSize)
    {
        var query = _context.MeterReadings.AsNoTracking().AsQueryable();

        if (caller.IsEndUser())
        {
            var myUserId = caller.GetUserId();
            var myMeterIds = _context.Meters.Where(m => m.OwnerId == myUserId).Select(m => m.Id);
            query = query.Where(r => myMeterIds.Contains(r.MeterId));
        }
        else if (caller.IsZoneAdmin())
        {
            var myZoneId = caller.GetZoneId();
            var zoneMeterIds = _context.Meters.Where(m => m.ZoneId == myZoneId).Select(m => m.Id);
            query = query.Where(r => zoneMeterIds.Contains(r.MeterId));
        }

        if (!string.IsNullOrEmpty(meterId))     query = query.Where(r => r.MeterId == meterId);
        if (!string.IsNullOrEmpty(granularity)) query = query.Where(r => r.Granularity.ToLower() == granularity.ToLower());
        if (from.HasValue)                      query = query.Where(r => r.Timestamp >= from.Value);
        if (to.HasValue)                        query = query.Where(r => r.Timestamp <= to.Value);

        var dtoQuery = query.OrderByDescending(r => r.Timestamp).Select(r => new MeterReadingDto
        {
            Id = r.Id,
            MeterId = r.MeterId,
            Timestamp = r.Timestamp,
            Granularity = r.Granularity,
            Reading = r.Reading,
            Consumption = r.Consumption,
            Note = r.Note
        });

        if (page.HasValue)
            return await dtoQuery.ToPagedResultAsync(page.Value, pageSize, maxPageSize: 200);

        return await dtoQuery.ToListAsync();
    }

    /// <summary>Returns a single meter reading DTO after checking meter ownership or zone permission.</summary>
    public async Task<MeterReadingDto> GetMeterReadingByIdAsync(ClaimsPrincipal caller, string id)
    {
        var reading = await _context.MeterReadings.AsNoTracking().Include(r => r.Meter).FirstOrDefaultAsync(r => r.Id == id)
            ?? throw new NotFoundException($"MeterReading '{id}' not found.");

        if (reading.Meter != null && !caller.CanAccessUser(reading.Meter.OwnerId, reading.Meter.ZoneId))
            throw new ForbiddenException("You do not have permission to view this meter reading.");

        return reading.ToDto();
    }

    /// <summary>Creates a meter reading record (Enterprise maintenance only).</summary>
    public async Task<MeterReadingDto> CreateMeterReadingAsync(ClaimsPrincipal caller, CreateMeterReadingRequest request)
    {
        var reading = new MeterReading
        {
            Id = string.IsNullOrWhiteSpace(request.Id) ? $"RDG-{Guid.NewGuid().ToString("N")[..8].ToUpper()}" : request.Id.Trim(),
            MeterId = request.MeterId,
            Timestamp = request.Timestamp ?? DateTime.UtcNow,
            Granularity = request.Granularity,
            Reading = request.Reading,
            Consumption = request.Consumption,
            Note = request.Note
        };
        _context.MeterReadings.Add(reading);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Created meter reading", $"MeterReading {reading.Id}");
        return reading.ToDto();
    }

    /// <summary>Updates a meter reading record (Enterprise maintenance only).</summary>
    public async Task UpdateMeterReadingAsync(ClaimsPrincipal caller, string id, CreateMeterReadingRequest request)
    {
        if (!string.IsNullOrEmpty(request.Id) && id != request.Id)
            throw new BusinessRuleException("ID mismatch.");

        var reading = await _context.MeterReadings.FindAsync(id)
            ?? throw new NotFoundException($"MeterReading '{id}' not found.");

        reading.MeterId = request.MeterId;
        if (request.Timestamp.HasValue) reading.Timestamp = request.Timestamp.Value;
        reading.Granularity = request.Granularity;
        reading.Reading = request.Reading;
        reading.Consumption = request.Consumption;
        reading.Note = request.Note;

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated meter reading", $"MeterReading {reading.Id}");
    }

    /// <summary>Deletes a meter reading record (Enterprise maintenance only).</summary>
    public async Task DeleteMeterReadingAsync(ClaimsPrincipal caller, string id)
    {
        var reading = await _context.MeterReadings.FindAsync(id)
            ?? throw new NotFoundException($"MeterReading '{id}' not found.");

        _context.MeterReadings.Remove(reading);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Deleted meter reading", $"MeterReading {reading.Id}");
    }

    /// <summary>Lists comparative ConsumptionSeries filtered strictly to the caller's permitted user/zone/enterprise scope.</summary>
    public async Task<List<ConsumptionSeriesDto>> GetConsumptionSeriesAsync(ClaimsPrincipal caller, string? scope, string? scopeId, string? range)
    {
        var query = _context.ConsumptionSeries.AsNoTracking().AsQueryable();

        if (caller.IsEndUser())
        {
            var myUserId = caller.GetUserId();
            query = query.Where(c => c.Scope.ToLower() == "user" && c.ScopeId == myUserId);
        }
        else if (caller.IsZoneAdmin())
        {
            var myZoneId = caller.GetZoneId();
            var zoneUserIds = _context.Users.Where(u => u.ZoneId == myZoneId).Select(u => u.Id);
            query = query.Where(c =>
                (c.Scope.ToLower() == "zone" && c.ScopeId == myZoneId) ||
                (c.Scope.ToLower() == "user" && zoneUserIds.Contains(c.ScopeId)));
        }

        if (!string.IsNullOrEmpty(scope))   query = query.Where(c => c.Scope.ToLower() == scope.ToLower());
        if (!string.IsNullOrEmpty(scopeId)) query = query.Where(c => c.ScopeId == scopeId);
        if (!string.IsNullOrEmpty(range))   query = query.Where(c => c.Range.ToLower() == range.ToLower());

        return await query.Select(c => c.ToDto()).ToListAsync();
    }

    /// <summary>Returns a ConsumptionSeries DTO after validating user, zone, or enterprise scope access.</summary>
    public async Task<ConsumptionSeriesDto> GetConsumptionSeriesByIdAsync(ClaimsPrincipal caller, string id)
    {
        var series = await _context.ConsumptionSeries.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id)
            ?? throw new NotFoundException($"ConsumptionSeries '{id}' not found.");

        var normScope = series.Scope.ToLower();
        if (normScope == "enterprise" && !caller.IsEnterprise())
            throw new ForbiddenException("Only Enterprise Admins can view enterprise series.");
        if (normScope == "zone" && !caller.CanAccessZone(series.ScopeId))
            throw new ForbiddenException("Zone Admins can only view series for their assigned zone.");
        if (normScope == "user")
        {
            var targetUser = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == series.ScopeId);
            if (!caller.CanAccessUser(series.ScopeId, targetUser?.ZoneId))
                throw new ForbiddenException("You do not have permission to view this user's series.");
        }

        return series.ToDto();
    }

    /// <summary>Creates a ConsumptionSeries record (Enterprise only).</summary>
    public async Task<ConsumptionSeriesDto> CreateConsumptionSeriesAsync(ClaimsPrincipal caller, CreateConsumptionSeriesRequest request)
    {
        var series = new ConsumptionSeries
        {
            Id = string.IsNullOrWhiteSpace(request.Id) ? $"CS-{Guid.NewGuid().ToString("N")[..6].ToUpper()}" : request.Id.Trim(),
            Scope = request.Scope,
            ScopeId = request.ScopeId,
            Range = request.Range,
            Labels = request.Labels,
            Current = request.Current,
            Previous = request.Previous,
            TotalConsumption = request.TotalConsumption,
            AverageConsumption = request.AverageConsumption,
            MaxUsage = request.MaxUsage,
            MinUsage = request.MinUsage
        };
        _context.ConsumptionSeries.Add(series);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Created consumption series", $"Series {series.Id}");
        return series.ToDto();
    }

    /// <summary>Updates a ConsumptionSeries record (Enterprise only).</summary>
    public async Task UpdateConsumptionSeriesAsync(ClaimsPrincipal caller, string id, CreateConsumptionSeriesRequest request)
    {
        if (!string.IsNullOrEmpty(request.Id) && id != request.Id)
            throw new BusinessRuleException("ID mismatch.");

        var series = await _context.ConsumptionSeries.FindAsync(id)
            ?? throw new NotFoundException($"ConsumptionSeries '{id}' not found.");

        series.Scope = request.Scope;
        series.ScopeId = request.ScopeId;
        series.Range = request.Range;
        series.Labels = request.Labels;
        series.Current = request.Current;
        series.Previous = request.Previous;
        series.TotalConsumption = request.TotalConsumption;
        series.AverageConsumption = request.AverageConsumption;
        series.MaxUsage = request.MaxUsage;
        series.MinUsage = request.MinUsage;

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated consumption series", $"Series {series.Id}");
    }

    /// <summary>Deletes a ConsumptionSeries record (Enterprise only).</summary>
    public async Task DeleteConsumptionSeriesAsync(ClaimsPrincipal caller, string id)
    {
        var series = await _context.ConsumptionSeries.FindAsync(id)
            ?? throw new NotFoundException($"ConsumptionSeries '{id}' not found.");

        _context.ConsumptionSeries.Remove(series);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Deleted consumption series", $"Series {series.Id}");
    }
}
