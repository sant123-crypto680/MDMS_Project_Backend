using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models.DTOs;

namespace MDMS_PRoject_Backend.Services;

public interface IAdminOperationsService
{
    object SeedDatabase(bool forceReset);
    Task<List<DevMailMessageDto>> GetDevMailMessagesAsync(string? toEmail);
    Task ClearDevMailMessagesAsync();
}

public class AdminOperationsService : IAdminOperationsService
{
    private readonly ApplicationDbContext _context;

    public AdminOperationsService(ApplicationDbContext context)
    {
        _context = context;
    }

    /// <summary>Resets or non-destructively initializes PostgreSQL seed records.</summary>
    public object SeedDatabase(bool forceReset)
    {
        if (forceReset)
            DbInitializer.ResetAndSeed(_context);
        else
            DbInitializer.Initialize(_context);

        return new
        {
            message = "Database seeded successfully with the full Phase 1/2 dataset.",
            zones = _context.Zones.Count(),
            users = _context.Users.Count(),
            meters = _context.Meters.Count(),
            bills = _context.Bills.Count(),
            billDays = _context.BillDays.Count(),
            payments = _context.Payments.Count(),
            meterReadings = _context.MeterReadings.Count(),
            consumptionSeries = _context.ConsumptionSeries.Count(),
            alerts = _context.Alerts.Count(),
            notifications = _context.Notifications.Count(),
            auditLogs = _context.AuditLogs.Count(),
            zoneSettings = _context.ZoneSettings.Count(),
            enterpriseSettings = _context.EnterpriseSettings.Count(),
            userStatusStats = _context.UserStatusStats.Count()
        };
    }

    /// <summary>Fetches captured development mailbox messages ordered newest-first.</summary>
    public async Task<List<DevMailMessageDto>> GetDevMailMessagesAsync(string? toEmail)
    {
        var query = _context.DevMailMessages.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(toEmail))
            query = query.Where(m => m.ToEmail.ToLower() == toEmail.Trim().ToLower());

        return await query
            .OrderByDescending(m => m.CreatedAt)
            .Take(50)
            .Select(m => m.ToDto())
            .ToListAsync();
    }

    /// <summary>Deletes all simulated mail previews from the DevMailMessages table.</summary>
    public async Task ClearDevMailMessagesAsync()
    {
        await _context.DevMailMessages.ExecuteDeleteAsync();
    }
}
