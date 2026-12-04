using MDMS_PRoject_Backend.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS_PRoject_Backend.Data;

public static class DbInitializer
{
    public static void Initialize(ApplicationDbContext context)
    {
        // Apply pending EF Core migrations automatically
        context.Database.Migrate();

        // Check if data already exists
        if (context.Zones.Any())
        {
            // Backfill default password ("12345") for any existing users that don't have a PasswordHash yet
            var usersWithoutPassword = context.Users.Where(u => string.IsNullOrEmpty(u.PasswordHash)).ToList();
            if (usersWithoutPassword.Count > 0)
            {
                var hasher = new PasswordHasher<User>();
                foreach (var u in usersWithoutPassword)
                {
                    u.PasswordHash = hasher.HashPassword(u, "12345");
                }
                context.SaveChanges();
            }

            // PHASE 2: Backfill Latitude & Longitude for existing zones if they are still null
            var defaultCoords = new Dictionary<string, (double Lat, double Lng)>
            {
                ["ZN-001"] = (12.9141, 74.8560),
                ["ZN-002"] = (13.3409, 74.7421),
                ["ZN-003"] = (13.0085, 74.7937),
                ["ZN-004"] = (13.0913, 74.7932)
            };
            var zonesMissingCoords = context.Zones.Where(z => z.Latitude == null || z.Longitude == null).ToList();
            if (zonesMissingCoords.Count > 0)
            {
                foreach (var z in zonesMissingCoords)
                {
                    if (defaultCoords.TryGetValue(z.Id, out var c))
                    {
                        z.Latitude = c.Lat;
                        z.Longitude = c.Lng;
                    }
                }
                context.SaveChanges();
            }

            // PHASE 2: Non-destructive upgrade if MeterReadings still has only the small starter (< 100 rows)
            if (context.MeterReadings.Count() < 100)
            {
                var meters = context.Meters.AsNoTracking().ToList();
                if (meters.Count > 0)
                {
                    context.MeterReadings.ExecuteDelete();
                    var expandedReadings = DataGenerator.GenerateMultiMonthMeterReadings(meters);
                    context.MeterReadings.AddRange(expandedReadings);
                    context.SaveChanges();
                }
            }

            return; // Already seeded
        }

        // Delegate entire dynamic algorithmic generation to DataGenerator
        DataGenerator.SeedAll(context);
    }

    public static void ResetAndSeed(ApplicationDbContext context)
    {
        // Clear child-to-parent tables in foreign key order
        context.PasswordResetTokens.ExecuteDelete();
        context.RefreshTokens.ExecuteDelete();
        context.DevMailMessages.ExecuteDelete();
        context.BillDays.ExecuteDelete();
        context.Payments.ExecuteDelete();
        context.Bills.ExecuteDelete();
        context.MeterReadings.ExecuteDelete();
        context.Alerts.ExecuteDelete();
        context.Notifications.ExecuteDelete();
        context.AuditLogs.ExecuteDelete();
        context.ZoneSettings.ExecuteDelete();
        context.Meters.ExecuteDelete();
        context.TariffSlabs.ExecuteDelete();
        context.Tariffs.ExecuteDelete();

        // Break circular Zone-User link before deleting
        foreach (var z in context.Zones.ToList())
        {
            z.AdminId = null;
        }
        context.SaveChanges();

        context.RefreshTokens.ExecuteDelete(); // Delete refresh tokens before deleting users
        context.Users.ExecuteDelete();
        context.Zones.ExecuteDelete();
        context.ConsumptionSeries.ExecuteDelete();
        context.EnterpriseSettings.ExecuteDelete();
        context.UserStatusStats.ExecuteDelete();

        // Clear EF Core change tracker memory so new instances can be tracked without conflict
        context.ChangeTracker.Clear();

        // Re-seed cleanly
        DataGenerator.SeedAll(context);
    }
}
