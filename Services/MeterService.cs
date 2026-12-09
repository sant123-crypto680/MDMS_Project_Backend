using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Utils;

namespace MDMS_PRoject_Backend.Services;

public interface IMeterService
{
    Task<object> GetMetersAsync(ClaimsPrincipal caller, string? ownerId, string? zoneId, string? status, bool? isPrimary, string? search, string? sortBy, int? page, int pageSize);
    Task<MeterDto> GetMeterByIdAsync(ClaimsPrincipal caller, string id);
    Task<MeterDto> CreateMeterAsync(ClaimsPrincipal caller, CreateMeterRequest request);
    Task UpdateMeterAsync(ClaimsPrincipal caller, string id, UpdateMeterRequest request);
    Task<object> UpdateStatusAsync(ClaimsPrincipal caller, string id, string status);
    Task<object> BulkDeactivateAsync(ClaimsPrincipal caller, List<string> ids);
    Task DeleteMeterAsync(ClaimsPrincipal caller, string id);
}

public class MeterService : IMeterService
{
    private static readonly string[] AllowedStatuses = ["Active", "Deactivated", "Inactive", "Maintenance"];

    private readonly ApplicationDbContext _context;
    private readonly AuditService _audit;

    public MeterService(ApplicationDbContext context, AuditService audit)
    {
        _context = context;
        _audit = audit;
    }

    /// <summary>Queries meters on the server with owner/zone isolation, search, allow-listed sort, and optional paging.</summary>
    public async Task<object> GetMetersAsync(
        ClaimsPrincipal caller,
        string? ownerId,
        string? zoneId,
        string? status,
        bool? isPrimary,
        string? search,
        string? sortBy,
        int? page,
        int pageSize)
    {
        var query = _context.Meters.AsNoTracking()
            .Include(m => m.Owner)
            .Include(m => m.Zone)
            .Include(m => m.Tariff)
            .AsQueryable();

        if (caller.IsEndUser())
        {
            ownerId = caller.GetUserId();
        }
        else if (caller.IsZoneAdmin())
        {
            zoneId = caller.GetZoneId();
        }

        if (!string.IsNullOrEmpty(ownerId))  query = query.Where(m => m.OwnerId == ownerId);
        if (!string.IsNullOrEmpty(zoneId))   query = query.Where(m => m.ZoneId == zoneId);
        if (!string.IsNullOrEmpty(status))   query = query.Where(m => m.Status.ToLower() == status.ToLower());
        if (isPrimary.HasValue)              query = query.Where(m => m.IsPrimary == isPrimary.Value);
        if (!string.IsNullOrEmpty(search))
        {
            var s = search.ToLower();
            query = query.Where(m =>
                m.Id.ToLower().Contains(s) ||
                (m.OwnerName != null && m.OwnerName.ToLower().Contains(s)) ||
                (m.Address != null && m.Address.ToLower().Contains(s)));
        }

        query = sortBy switch
        {
            "installed_asc" => query.OrderBy(m => m.InstalledOn),
            "reading_desc"  => query.OrderByDescending(m => m.LastReading),
            "reading_asc"   => query.OrderBy(m => m.LastReading),
            "id_asc"        => query.OrderBy(m => m.Id),
            "status_asc"    => query.OrderBy(m => m.Status),
            "zone_asc"      => query.OrderBy(m => m.ZoneName),
            _               => query.OrderByDescending(m => m.InstalledOn)
        };

        var dtoQuery = query.Select(m => new MeterDto
        {
            Id = m.Id,
            OwnerId = m.OwnerId,
            OwnerName = m.OwnerName ?? (m.Owner != null ? m.Owner.Name : null),
            ZoneId = m.ZoneId,
            ZoneName = m.ZoneName ?? (m.Zone != null ? m.Zone.Name : null),
            TariffId = m.TariffId,
            TariffCategory = m.TariffCategory ?? (m.Tariff != null ? m.Tariff.Category : null),
            Address = m.Address,
            Status = m.Status,
            IsPrimary = m.IsPrimary,
            LastReading = m.LastReading,
            LastReadingAt = m.LastReadingAt,
            InstalledOn = m.InstalledOn
        });

        if (page.HasValue)
            return await dtoQuery.ToPagedResultAsync(page.Value, pageSize);

        return await dtoQuery.ToListAsync();
    }

    /// <summary>Returns a meter DTO after verifying the caller owns it or administers its zone.</summary>
    public async Task<MeterDto> GetMeterByIdAsync(ClaimsPrincipal caller, string id)
    {
        var meter = await _context.Meters.AsNoTracking()
            .Include(m => m.Owner)
            .Include(m => m.Zone)
            .Include(m => m.Tariff)
            .FirstOrDefaultAsync(m => m.Id == id)
            ?? throw new NotFoundException($"Meter '{id}' not found.");

        if (!caller.CanAccessUser(meter.OwnerId, meter.ZoneId))
            throw new ForbiddenException("You do not have permission to view this meter.");

        return meter.ToDto();
    }

    /// <summary>Creates a meter enforcing unique ID, active single owner in matching zone, and transactional counter updates.</summary>
    public async Task<MeterDto> CreateMeterAsync(ClaimsPrincipal caller, CreateMeterRequest request)
    {
        var meterId = string.IsNullOrWhiteSpace(request.Id)
            ? $"MTR-{Guid.NewGuid().ToString("N")[..5].ToUpper()}"
            : request.Id.Trim();

        if (await _context.Meters.AnyAsync(m => m.Id.ToLower() == meterId.ToLower()))
            throw new ConflictException($"Meter ID '{meterId}' already exists.");

        var targetZoneId = caller.IsZoneAdmin() ? caller.GetZoneId()! : request.ZoneId;
        var owner = await _context.Users.FindAsync(request.OwnerId)
            ?? throw new BusinessRuleException($"Owner '{request.OwnerId}' not found.");

        if (owner.Status.Equals("Deactivated", StringComparison.OrdinalIgnoreCase))
            throw new BusinessRuleException("Cannot assign a new meter to a deactivated customer.");

        if (owner.ZoneId != targetZoneId)
            throw new BusinessRuleException("A meter must have one owner belonging to the same zone.");

        var zone = await _context.Zones.FindAsync(targetZoneId)
            ?? throw new BusinessRuleException($"Zone '{targetZoneId}' not found.");

        var tariff = await _context.Tariffs.FindAsync(request.TariffId)
            ?? throw new BusinessRuleException($"Tariff '{request.TariffId}' not found.");

        var meter = new Meter
        {
            Id = meterId,
            OwnerId = owner.Id,
            OwnerName = owner.Name,
            ZoneId = zone.Id,
            ZoneName = zone.Name,
            TariffId = tariff.Id,
            TariffCategory = tariff.Category,
            Address = request.Address ?? owner.Address,
            Status = "Active",
            IsPrimary = request.IsPrimary,
            LastReading = request.LastReading,
            LastReadingAt = DateTime.UtcNow,
            InstalledOn = DateTime.UtcNow
        };
        var initialOwnerMeterCount = owner.MeterCount;
        var initialZoneMeterCount = zone.TotalMeters;

        await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var tx = await _context.Database.BeginTransactionAsync();
            _context.Meters.Add(meter);
            owner.MeterCount = initialOwnerMeterCount + 1;
            zone.TotalMeters = initialZoneMeterCount + 1;

            await _context.SaveChangesAsync();
            await _audit.LogAsync(caller, "Created meter", $"Meter {meter.Id} (Owner {owner.Id})");
            await tx.CommitAsync();
        });

        return meter.ToDto();
    }

    /// <summary>Updates meter assignment/tariff inside a transaction, keeping owner/zone meter counts synchronized.</summary>
    public async Task UpdateMeterAsync(ClaimsPrincipal caller, string id, UpdateMeterRequest request)
    {
        if (!string.IsNullOrEmpty(request.Id) && id != request.Id)
            throw new BusinessRuleException("ID mismatch.");

        var meter = await _context.Meters.FindAsync(id)
            ?? throw new NotFoundException($"Meter '{id}' not found.");

        if (!caller.CanAccessZone(meter.ZoneId))
            throw new ForbiddenException("Zone Admins can only update meters in their own zone.");

        var targetZoneId = caller.IsZoneAdmin() ? meter.ZoneId : (string.IsNullOrWhiteSpace(request.ZoneId) ? meter.ZoneId : request.ZoneId);
        var owner = await _context.Users.FindAsync(request.OwnerId)
            ?? throw new BusinessRuleException($"Owner '{request.OwnerId}' not found.");

        if (owner.ZoneId != targetZoneId)
            throw new BusinessRuleException("Meter owner must belong to the same zone as the meter.");

        var targetZone = await _context.Zones.FindAsync(targetZoneId)
            ?? throw new BusinessRuleException($"Zone '{targetZoneId}' not found.");

        var tariff = await _context.Tariffs.FindAsync(request.TariffId)
            ?? throw new BusinessRuleException($"Tariff '{request.TariffId}' not found.");

        string nextStatus = meter.Status;
        if (!string.IsNullOrWhiteSpace(request.Status))
            nextStatus = NormalizeAllowedStatus(request.Status);

        await using var tx = await _context.Database.BeginTransactionAsync();

        if (meter.OwnerId != owner.Id)
        {
            var oldOwner = await _context.Users.FindAsync(meter.OwnerId);
            if (oldOwner != null && oldOwner.MeterCount > 0) oldOwner.MeterCount -= 1;
            owner.MeterCount += 1;
        }

        if (meter.ZoneId != targetZone.Id)
        {
            var oldZone = await _context.Zones.FindAsync(meter.ZoneId);
            if (oldZone != null && oldZone.TotalMeters > 0) oldZone.TotalMeters -= 1;
            targetZone.TotalMeters += 1;
        }

        meter.OwnerId = owner.Id;
        meter.OwnerName = owner.Name;
        meter.ZoneId = targetZone.Id;
        meter.ZoneName = targetZone.Name;
        meter.TariffId = tariff.Id;
        meter.TariffCategory = tariff.Category;
        meter.Address = request.Address;
        meter.IsPrimary = request.IsPrimary;
        meter.LastReading = request.LastReading;
        meter.Status = nextStatus;

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated meter", $"Meter {meter.Id}");
        await tx.CommitAsync();
    }

    /// <summary>Updates a meter status within permitted zone scope and writes an audit entry.</summary>
    public async Task<object> UpdateStatusAsync(ClaimsPrincipal caller, string id, string status)
    {
        var normalizedStatus = NormalizeAllowedStatus(status);

        var meter = await _context.Meters.FindAsync(id)
            ?? throw new NotFoundException($"Meter '{id}' not found.");

        if (!caller.CanAccessZone(meter.ZoneId))
            throw new ForbiddenException("Zone Admins can only change meter status in their own zone.");

        meter.Status = normalizedStatus;
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, $"{normalizedStatus} meter", $"Meter {meter.Id}");
        return new { meter.Id, meter.Status };
    }

    /// <summary>Transactionally deactivates multiple meters within caller zone scope and reports per-ID successes/failures.</summary>
    public async Task<object> BulkDeactivateAsync(ClaimsPrincipal caller, List<string> ids)
    {
        if (ids == null || ids.Count == 0)
            throw new BusinessRuleException("Please provide at least one meter ID.");

        await using var tx = await _context.Database.BeginTransactionAsync();

        var targets = await _context.Meters.Where(m => ids.Contains(m.Id)).ToListAsync();
        var succeeded = new List<string>();
        var failed = new List<object>();

        foreach (var requestedId in ids.Distinct())
        {
            var m = targets.FirstOrDefault(x => x.Id == requestedId);
            if (m == null)
            {
                failed.Add(new { id = requestedId, reason = "Meter not found" });
                continue;
            }
            if (!caller.CanAccessZone(m.ZoneId))
            {
                failed.Add(new { id = requestedId, reason = "Outside your assigned zone" });
                continue;
            }

            m.Status = "Deactivated";
            succeeded.Add(m.Id);
        }

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Bulk deactivated meters", $"{succeeded.Count} succeeded, {failed.Count} failed");
        await tx.CommitAsync();

        return new
        {
            deactivatedCount = succeeded.Count,
            succeededIds = succeeded,
            failures = failed
        };
    }

    /// <summary>Deletes a meter and decrements owner/zone meter counters inside a transaction.</summary>
    public async Task DeleteMeterAsync(ClaimsPrincipal caller, string id)
    {
        var meter = await _context.Meters.FindAsync(id)
            ?? throw new NotFoundException($"Meter '{id}' not found.");

        await using var tx = await _context.Database.BeginTransactionAsync();

        var owner = await _context.Users.FindAsync(meter.OwnerId);
        if (owner != null && owner.MeterCount > 0) owner.MeterCount -= 1;

        var zone = await _context.Zones.FindAsync(meter.ZoneId);
        if (zone != null && zone.TotalMeters > 0) zone.TotalMeters -= 1;

        _context.Meters.Remove(meter);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Deleted meter", $"Meter {meter.Id}");
        await tx.CommitAsync();
    }

    private static string NormalizeAllowedStatus(string status)
    {
        var match = AllowedStatuses.FirstOrDefault(s => s.Equals(status?.Trim(), StringComparison.OrdinalIgnoreCase));
        return match ?? throw new BusinessRuleException("Meter status must be 'Active', 'Deactivated', 'Inactive', or 'Maintenance'.");
    }
}
