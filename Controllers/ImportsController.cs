using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Services;
using MDMS_PRoject_Backend.Utils;

namespace MDMS_PRoject_Backend.Controllers;

// PHASE 2: Transactional CSV Import endpoints for Customers and Meters (Preview + Commit + Error Report)
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "zone_admin,enterprise")]
public class ImportsController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly AuditService _audit;
    private readonly TokenService _tokenService;
    private readonly IEmailService _emailService;

    public ImportsController(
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

    // POST /api/Imports/customers?preview=true&importValidOnly=true
    // Expected CSV columns: Name,Email,Phone,Address,ZoneId
    [Authorize(Roles = "zone_admin")] // Only Zone Admin creates/imports customers
    [HttpPost("customers")]
    public async Task<IActionResult> ImportCustomers(
        IFormFile file,
        [FromQuery] bool preview = true,
        [FromQuery] bool importValidOnly = true)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { message = "Please upload a non-empty CSV file." });

        var myZoneId = User.GetZoneId()!;
        var zone = await _context.Zones.FindAsync(myZoneId);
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
                ZoneName = zone?.Name,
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

        if (!preview && validRows.Count > 0)
        {
            if (!importValidOnly && errors.Count > 0)
            {
                return BadRequest(new
                {
                    message = "All-or-nothing import aborted due to validation errors.",
                    errorCount = errors.Count,
                    errors = errors.Select(e => new { row = e.Row, error = e.Error })
                });
            }

            await using var tx = await _context.Database.BeginTransactionAsync();
            _context.Users.AddRange(validRows);
            await _context.SaveChangesAsync();

            foreach (var importedUser in validRows)
            {
                var (_, setupLink) = await _tokenService.CreateActionTokenAsync(_context, importedUser.Id, "setup", expiryMinutes: 1440);
                await _emailService.SendAccountSetupEmailAsync(importedUser.Email, importedUser.Name, importedUser.Role, importedUser.ZoneName, setupLink);
            }

            await _audit.LogAsync(User, "Imported customers CSV", $"{validRows.Count} customers imported");
            await tx.CommitAsync();
        }

        return Ok(new
        {
            preview,
            validCount = validRows.Count,
            errorCount = errors.Count,
            errors = errors.Select(e => new { row = e.Row, error = e.Error }),
            errorsCsv = BuildErrorCsv(errors),
            sample = validRows.Take(10).Select(u => new { u.Id, u.Name, u.Email, u.ZoneId })
        });
    }

    // POST /api/Imports/meters?preview=true&importValidOnly=true
    // Expected CSV columns: Id,OwnerId,ZoneId,TariffId,Address
    [HttpPost("meters")]
    public async Task<IActionResult> ImportMeters(
        IFormFile file,
        [FromQuery] bool preview = true,
        [FromQuery] bool importValidOnly = true)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { message = "Please upload a non-empty CSV file." });

        var myZoneId = User.IsZoneAdmin() ? User.GetZoneId() : null;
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

        if (!preview && validRows.Count > 0)
        {
            if (!importValidOnly && errors.Count > 0)
            {
                return BadRequest(new
                {
                    message = "All-or-nothing import aborted due to validation errors.",
                    errorCount = errors.Count,
                    errors = errors.Select(e => new { row = e.Row, error = e.Error })
                });
            }

            await using var tx = await _context.Database.BeginTransactionAsync();
            _context.Meters.AddRange(validRows);

            foreach (var grp in validRows.GroupBy(m => m.OwnerId))
                ownersById[grp.Key].MeterCount += grp.Count();

            foreach (var grp in validRows.GroupBy(m => m.ZoneId))
                zonesById[grp.Key].TotalMeters += grp.Count();

            await _context.SaveChangesAsync();
            await _audit.LogAsync(User, "Imported meters CSV", $"{validRows.Count} meters imported");
            await tx.CommitAsync();
        }

        return Ok(new
        {
            preview,
            validCount = validRows.Count,
            errorCount = errors.Count,
            errors = errors.Select(e => new { row = e.Row, error = e.Error }),
            errorsCsv = BuildErrorCsv(errors),
            sample = validRows.Take(10).Select(m => new { m.Id, m.OwnerId, m.ZoneId, m.TariffId })
        });
    }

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
