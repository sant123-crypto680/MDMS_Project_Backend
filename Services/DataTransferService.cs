using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Utils;

namespace MDMS_PRoject_Backend.Services;

public interface IDataTransferService
{
    Task<object> ImportCustomersCsvAsync(ClaimsPrincipal caller, IFormFile? file, bool preview, bool importValidOnly);
    Task<object> ImportMetersCsvAsync(ClaimsPrincipal caller, IFormFile? file, bool preview, bool importValidOnly);
    Task<(byte[] Bytes, string FileName)> ExportMetersCsvAsync(ClaimsPrincipal caller, string? status, string? zoneId, string? search);
}

public class DataTransferService : IDataTransferService
{
    private readonly ApplicationDbContext _context;
    private readonly AuditService _audit;
    private readonly TokenService _tokenService;
    private readonly IEmailService _emailService;

    public DataTransferService(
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

    /// <summary>Validates/previews or transactionally imports customers in Zone Admin's zone and dispatches setup links.</summary>
    public async Task<object> ImportCustomersCsvAsync(ClaimsPrincipal caller, IFormFile? file, bool preview, bool importValidOnly)
    {
        if (file == null || file.Length == 0)
            throw new BusinessRuleException("Please upload a non-empty CSV file.");

        var myZoneId = caller.GetZoneId()
            ?? throw new ForbiddenException("Zone Admin claim is missing a valid ZoneId.");
        var zone = await _context.Zones.FindAsync(myZoneId)
            ?? throw new NotFoundException($"Zone '{myZoneId}' not found.");

        var existingEmails = await _context.Users.Select(u => u.Email.ToLower()).ToHashSetAsync();
        var validRows = new List<User>();
        var errors = new List<(int Row, string Error)>();
        var hasher = new PasswordHasher<User>();

        using var reader = new StreamReader(file.OpenReadStream());
        int rowNum = 0;
        while (await reader.ReadLineAsync() is { } line)
        {
            rowNum++;
            if (rowNum == 1 || string.IsNullOrWhiteSpace(line)) continue;

            var cols = CsvHelperUtils.ParseCsvLine(line);
            if (cols.Count < 4)
            {
                errors.Add((rowNum, "Expected columns: Name,Email,Phone,Address[,ZoneId]"));
                continue;
            }

            var name = cols[0];
            var email = cols[1];
            var phone = cols[2];
            var address = cols[3];

            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(email) || !email.Contains('@'))
            {
                errors.Add((rowNum, "Valid Name and Email are required."));
                continue;
            }
            if (existingEmails.Contains(email.ToLower()))
            {
                errors.Add((rowNum, $"Email '{email}' already exists."));
                continue;
            }

            var newUser = new User
            {
                Id = $"USR-{Guid.NewGuid().ToString("N")[..6].ToUpper()}",
                Role = "end_user",
                ZoneId = myZoneId,
                ZoneName = zone.Name,
                Name = name,
                Email = email,
                Phone = phone,
                Address = address,
                Status = "Active",
                JoinedOn = DateTime.UtcNow
            };
            newUser.PasswordHash = hasher.HashPassword(newUser, Guid.NewGuid().ToString("N"));
            validRows.Add(newUser);
            existingEmails.Add(email.ToLower());
        }

        if (!preview && !importValidOnly && errors.Count > 0)
        {
            throw new BusinessRuleException($"All-or-nothing import aborted due to {errors.Count} validation error(s). First error on row {errors[0].Row}: {errors[0].Error}");
        }

        if (!preview && validRows.Count > 0)
        {
            await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var tx = await _context.Database.BeginTransactionAsync();
                _context.Users.AddRange(validRows);
                await _context.SaveChangesAsync();

                foreach (var importedUser in validRows)
                {
                    var (_, setupLink) = await _tokenService.CreateActionTokenAsync(_context, importedUser.Id, "setup", expiryMinutes: 1440);
                    await _emailService.SendAccountSetupEmailAsync(importedUser.Email, importedUser.Name, importedUser.Role, importedUser.ZoneName, setupLink);
                }

                await _audit.LogAsync(caller, "Imported customers CSV", $"{validRows.Count} customers imported");
                await tx.CommitAsync();
            });
        }

        return new
        {
            preview,
            validCount = validRows.Count,
            errorCount = errors.Count,
            errors = errors.Select(e => new { row = e.Row, error = e.Error }),
            errorsCsv = BuildErrorCsv(errors),
            sample = validRows.Take(10).Select(u => new { u.Id, u.Name, u.Email, u.ZoneId })
        };
    }

    /// <summary>Validates/previews or transactionally imports meters enforcing unique IDs and owner-zone consistency.</summary>
    public async Task<object> ImportMetersCsvAsync(ClaimsPrincipal caller, IFormFile? file, bool preview, bool importValidOnly)
    {
        if (file == null || file.Length == 0)
            throw new BusinessRuleException("Please upload a non-empty CSV file.");

        var myZoneId = caller.IsZoneAdmin() ? caller.GetZoneId() : null;
        var existingMeterIds = await _context.Meters.Select(m => m.Id.ToLower()).ToHashSetAsync();
        var ownersById = await _context.Users.ToDictionaryAsync(u => u.Id, u => u);
        var zonesById = await _context.Zones.ToDictionaryAsync(z => z.Id, z => z);
        var tariffsById = await _context.Tariffs.ToDictionaryAsync(t => t.Id, t => t);

        var validRows = new List<Meter>();
        var errors = new List<(int Row, string Error)>();

        using var reader = new StreamReader(file.OpenReadStream());
        int rowNum = 0;
        while (await reader.ReadLineAsync() is { } line)
        {
            rowNum++;
            if (rowNum == 1 || string.IsNullOrWhiteSpace(line)) continue;

            var cols = CsvHelperUtils.ParseCsvLine(line);
            if (cols.Count < 5)
            {
                errors.Add((rowNum, "Expected 5 columns: Id,OwnerId,ZoneId,TariffId,Address"));
                continue;
            }

            var id = cols[0];
            var ownerId = cols[1];
            var zoneId = myZoneId ?? cols[2];
            var tariffId = cols[3];
            var address = cols[4];

            if (string.IsNullOrWhiteSpace(id))
            {
                errors.Add((rowNum, "Meter Id is required."));
                continue;
            }
            if (existingMeterIds.Contains(id.ToLower()))
            {
                errors.Add((rowNum, $"Meter ID '{id}' already exists."));
                continue;
            }
            if (!ownersById.TryGetValue(ownerId, out var owner))
            {
                errors.Add((rowNum, $"Owner '{ownerId}' not found."));
                continue;
            }
            if (!zonesById.TryGetValue(zoneId, out var zone))
            {
                errors.Add((rowNum, $"Zone '{zoneId}' not found."));
                continue;
            }
            if (owner.ZoneId != zoneId)
            {
                errors.Add((rowNum, $"Owner '{ownerId}' belongs to zone '{owner.ZoneId}', not '{zoneId}'."));
                continue;
            }
            if (!tariffsById.TryGetValue(tariffId, out var tariff))
            {
                errors.Add((rowNum, $"Tariff '{tariffId}' not found."));
                continue;
            }

            validRows.Add(new Meter
            {
                Id = id,
                OwnerId = owner.Id,
                OwnerName = owner.Name,
                ZoneId = zone.Id,
                ZoneName = zone.Name,
                TariffId = tariff.Id,
                TariffCategory = tariff.Category,
                Address = address,
                Status = "Active",
                InstalledOn = DateTime.UtcNow
            });
            existingMeterIds.Add(id.ToLower());
        }

        if (!preview && !importValidOnly && errors.Count > 0)
        {
            throw new BusinessRuleException($"All-or-nothing import aborted due to {errors.Count} validation error(s). First error on row {errors[0].Row}: {errors[0].Error}");
        }

        if (!preview && validRows.Count > 0)
        {
            var ownerMeterCounts = ownersById.ToDictionary(pair => pair.Key, pair => pair.Value.MeterCount);
            var zoneMeterCounts = zonesById.ToDictionary(pair => pair.Key, pair => pair.Value.TotalMeters);
            await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var tx = await _context.Database.BeginTransactionAsync();
                _context.Meters.AddRange(validRows);

                foreach (var grp in validRows.GroupBy(m => m.OwnerId))
                    ownersById[grp.Key].MeterCount = ownerMeterCounts[grp.Key] + grp.Count();

                foreach (var grp in validRows.GroupBy(m => m.ZoneId))
                    zonesById[grp.Key].TotalMeters = zoneMeterCounts[grp.Key] + grp.Count();

                await _context.SaveChangesAsync();
                await _audit.LogAsync(caller, "Imported meters CSV", $"{validRows.Count} meters imported");
                await tx.CommitAsync();
            });
        }

        return new
        {
            preview,
            validCount = validRows.Count,
            errorCount = errors.Count,
            errors = errors.Select(e => new { row = e.Row, error = e.Error }),
            errorsCsv = BuildErrorCsv(errors),
            sample = validRows.Take(10).Select(m => new { m.Id, m.OwnerId, m.ZoneId, m.TariffId })
        };
    }

    /// <summary>Exports scoped meter records into a formula-injection-safe UTF-8 CSV byte payload.</summary>
    public async Task<(byte[] Bytes, string FileName)> ExportMetersCsvAsync(ClaimsPrincipal caller, string? status, string? zoneId, string? search)
    {
        var query = _context.Meters.AsNoTracking().AsQueryable();

        if (caller.IsZoneAdmin())
            zoneId = caller.GetZoneId();

        if (!string.IsNullOrEmpty(zoneId))
            query = query.Where(m => m.ZoneId == zoneId);

        if (!string.IsNullOrEmpty(status))
            query = query.Where(m => m.Status.ToLower() == status.ToLower());

        if (!string.IsNullOrEmpty(search))
        {
            var s = search.ToLower();
            query = query.Where(m => m.Id.ToLower().Contains(s) || (m.OwnerName != null && m.OwnerName.ToLower().Contains(s)));
        }

        var meters = await query.OrderBy(m => m.Id).ToListAsync();

        var sb = new StringBuilder();
        sb.AppendLine("Id,OwnerId,OwnerName,ZoneId,ZoneName,TariffCategory,Status,LastReading");
        foreach (var m in meters)
        {
            sb.AppendLine($"{CsvHelperUtils.SafeCsv(m.Id)},{CsvHelperUtils.SafeCsv(m.OwnerId)},{CsvHelperUtils.SafeCsv(m.OwnerName)},{CsvHelperUtils.SafeCsv(m.ZoneId)},{CsvHelperUtils.SafeCsv(m.ZoneName)},{CsvHelperUtils.SafeCsv(m.TariffCategory)},{CsvHelperUtils.SafeCsv(m.Status)},{m.LastReading}");
        }

        return (Encoding.UTF8.GetBytes(sb.ToString()), "meters_export.csv");
    }

    /// <summary>Formats row-level CSV validation errors into a downloadable CSV string with formula protection.</summary>
    private static string? BuildErrorCsv(List<(int Row, string Error)> errors)
    {
        if (errors.Count == 0) return null;
        var sb = new StringBuilder();
        sb.AppendLine("Row,Error");
        foreach (var (row, err) in errors)
            sb.AppendLine($"{row},{CsvHelperUtils.SafeCsv(err)}");
        return sb.ToString();
    }
}
