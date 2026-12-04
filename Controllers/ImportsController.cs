using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

// PHASE 2: CSV Import endpoints for Customers and Meters (Preview + Commit)
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "zone_admin,enterprise")] // Only Zone Admin and Enterprise Admin can import data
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

    // POST /api/imports/customers?preview=true
    // Expected CSV columns: Name,Email,Phone,Address,ZoneId
    [HttpPost("customers")]
    public async Task<IActionResult> ImportCustomers(IFormFile file, [FromQuery] bool preview = true)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { message = "Please upload a non-empty CSV file." });

        var myZoneId = User.IsInRole("zone_admin") ? User.FindFirstValue("ZoneId") : null;
        var existingEmails = await _context.Users.Select(u => u.Email.ToLower()).ToHashSetAsync();

        var validRows = new List<User>();
        var errors = new List<object>();
        var hasher = new PasswordHasher<User>();

        using var reader = new StreamReader(file.OpenReadStream());
        int rowNum = 0;
        while (await reader.ReadLineAsync() is { } line)
        {
            rowNum++;
            if (rowNum == 1 || string.IsNullOrWhiteSpace(line)) continue; // Skip header

            var cols = line.Split(',');
            if (cols.Length < 5)
            {
                errors.Add(new { row = rowNum, error = "Expected 5 columns: Name,Email,Phone,Address,ZoneId" });
                continue;
            }

            var name = cols[0].Trim();
            var email = cols[1].Trim();
            var phone = cols[2].Trim();
            var address = cols[3].Trim();
            var zoneId = myZoneId ?? cols[4].Trim(); // Zone Admin is forced to their own ZoneId

            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(email))
            {
                errors.Add(new { row = rowNum, error = "Name and Email are required." });
                continue;
            }
            if (existingEmails.Contains(email.ToLower()))
            {
                errors.Add(new { row = rowNum, error = $"Email '{email}' already exists." });
                continue;
            }

            var newUser = new User
            {
                Id = $"USR-{Guid.NewGuid().ToString("N")[..6].ToUpper()}",
                Role = "end_user",
                ZoneId = zoneId,
                Name = name,
                Email = email,
                Phone = phone,
                Address = address,
                Status = "Active",
                JoinedOn = DateTime.UtcNow
            };
            newUser.PasswordHash = hasher.HashPassword(newUser, "12345");
            validRows.Add(newUser);
            existingEmails.Add(email.ToLower());
        }

        if (!preview && validRows.Count > 0)
        {
            _context.Users.AddRange(validRows);
            await _context.SaveChangesAsync();

            foreach (var importedUser in validRows)
            {
                var (_, setupLink) = await _tokenService.CreateActionTokenAsync(_context, importedUser.Id, "setup", expiryMinutes: 1440);
                await _emailService.SendAccountSetupEmailAsync(importedUser.Email, importedUser.Name, importedUser.Role, importedUser.ZoneName, setupLink);
            }

            await _audit.LogAsync(User, "Imported customers CSV", $"{validRows.Count} customers imported");
        }

        return Ok(new
        {
            preview,
            validCount = validRows.Count,
            errorCount = errors.Count,
            errors,
            sample = validRows.Take(5).Select(u => new { u.Id, u.Name, u.Email, u.ZoneId })
        });
    }

    // POST /api/imports/meters?preview=true
    // Expected CSV columns: Id,OwnerId,ZoneId,TariffId,Address
    [HttpPost("meters")]
    public async Task<IActionResult> ImportMeters(IFormFile file, [FromQuery] bool preview = true)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { message = "Please upload a non-empty CSV file." });

        var myZoneId = User.IsInRole("zone_admin") ? User.FindFirstValue("ZoneId") : null;
        var existingMeterIds = await _context.Meters.Select(m => m.Id.ToLower()).ToHashSetAsync();

        var validRows = new List<Meter>();
        var errors = new List<object>();

        using var reader = new StreamReader(file.OpenReadStream());
        int rowNum = 0;
        while (await reader.ReadLineAsync() is { } line)
        {
            rowNum++;
            if (rowNum == 1 || string.IsNullOrWhiteSpace(line)) continue;

            var cols = line.Split(',');
            if (cols.Length < 5)
            {
                errors.Add(new { row = rowNum, error = "Expected 5 columns: Id,OwnerId,ZoneId,TariffId,Address" });
                continue;
            }

            var id = cols[0].Trim();
            var ownerId = cols[1].Trim();
            var zoneId = myZoneId ?? cols[2].Trim();
            var tariffId = cols[3].Trim();
            var address = cols[4].Trim();

            if (existingMeterIds.Contains(id.ToLower()))
            {
                errors.Add(new { row = rowNum, error = $"Meter ID '{id}' already exists." });
                continue;
            }

            validRows.Add(new Meter
            {
                Id = id,
                OwnerId = ownerId,
                ZoneId = zoneId,
                TariffId = tariffId,
                Address = address,
                Status = "Active",
                InstalledOn = DateTime.UtcNow
            });
            existingMeterIds.Add(id.ToLower());
        }

        if (!preview && validRows.Count > 0)
        {
            _context.Meters.AddRange(validRows);
            await _context.SaveChangesAsync();
            await _audit.LogAsync(User, "Imported meters CSV", $"{validRows.Count} meters imported");
        }

        return Ok(new
        {
            preview,
            validCount = validRows.Count,
            errorCount = errors.Count,
            errors
        });
    }
}
