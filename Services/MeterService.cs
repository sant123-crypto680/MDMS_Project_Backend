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
    Task<Meter> GetMeterByIdAsync(ClaimsPrincipal caller, string id);
    Task<Meter> CreateMeterAsync(ClaimsPrincipal caller, CreateMeterRequest request);
    Task UpdateMeterAsync(ClaimsPrincipal caller, string id, UpdateMeterRequest request);
    Task<object> UpdateStatusAsync(ClaimsPrincipal caller, string id, string status);
    Task<object> BulkDeactivateAsync(ClaimsPrincipal caller, List<string> ids);
    Task DeleteMeterAsync(ClaimsPrincipal caller, string id);
}

public class MeterService : IMeterService
{
    private readonly ApplicationDbContext _context;
    private readonly AuditService _audit;

    public MeterService(ApplicationDbContext context, AuditService audit)
    {
        _context = context;
        _audit = audit;
    }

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
        var query = _context.Meters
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
            _               => query.OrderByDescending(m => m.InstalledOn)
        };

        if (page.HasValue)
            return await query.ToPagedResultAsync(page.Value, pageSize);

        return await query.ToListAsync();
    }

    public async Task<Meter> GetMeterByIdAsync(ClaimsPrincipal caller, string id)
    {
        var meter = await _context.Meters
            .Include(m => m.Owner)
            .Include(m => m.Zone)
            .Include(m => m.Tariff)
            .FirstOrDefaultAsync(m => m.Id == id)
            ?? throw new NotFoundException($"Meter '{id}' not found.");

        if (!caller.CanAccessUser(meter.OwnerId, meter.ZoneId))
            throw new ForbiddenException("You do not have permission to view this meter.");

        return meter;
    }

    public async Task<Meter> CreateMeterAsync(ClaimsPrincipal caller, CreateMeterRequest request)
    {
        var meterId = string.IsNullOrWhiteSpace(request.Id)
            ? $"MTR-{Guid.NewGuid().ToString("N")[..5].ToUpper()}"
            : request.Id.Trim();

        if (await _context.Meters.AnyAsync(m => m.Id.ToLower() == meterId.ToLower()))
            throw new ConflictException($"Meter ID '{meterId}' already exists.");

        var targetZoneId = caller.IsZoneAdmin() ? caller.GetZoneId()! : request.ZoneId;
        var owner = await _context.Users.FindAsync(request.OwnerId)
            ?? throw new BusinessRuleException($"Owner '{request.OwnerId}' not found.");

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

        _context.Meters.Add(meter);
        owner.MeterCount += 1;
        zone.TotalMeters += 1;

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Created meter", $"Meter {meter.Id} (Owner {owner.Id})");
        return meter;
    }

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

        var tariff = await _context.Tariffs.FindAsync(request.TariffId)
            ?? throw new BusinessRuleException($"Tariff '{request.TariffId}' not found.");

        meter.OwnerId = owner.Id;
        meter.OwnerName = owner.Name;
        meter.ZoneId = targetZoneId;
        meter.TariffId = tariff.Id;
        meter.TariffCategory = tariff.Category;
        meter.Address = request.Address;
        meter.IsPrimary = request.IsPrimary;
        meter.LastReading = request.LastReading;
        if (!string.IsNullOrWhiteSpace(request.Status)) meter.Status = request.Status;

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated meter", $"Meter {meter.Id}");
    }

    public async Task<object> UpdateStatusAsync(ClaimsPrincipal caller, string id, string status)
    {
        var meter = await _context.Meters.FindAsync(id)
            ?? throw new NotFoundException($"Meter '{id}' not found.");

        if (!caller.CanAccessZone(meter.ZoneId))
            throw new ForbiddenException("Zone Admins can only change meter status in their own zone.");

        meter.Status = status;
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, $"{status} meter", $"Meter {meter.Id}");
        return new { meter.Id, meter.Status };
    }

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

    public async Task DeleteMeterAsync(ClaimsPrincipal caller, string id)
    {
        var meter = await _context.Meters.FindAsync(id)
            ?? throw new NotFoundException($"Meter '{id}' not found.");

        _context.Meters.Remove(meter);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Deleted meter", $"Meter {meter.Id}");
    }
}
