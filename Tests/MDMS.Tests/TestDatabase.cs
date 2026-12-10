using System.Security.Claims;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;

namespace MDMS.Tests;

internal sealed class TestDatabase : IAsyncDisposable
{
    private readonly SqliteConnection _connection;

    private TestDatabase(SqliteConnection connection)
    {
        _connection = connection;
    }

    public static async Task<TestDatabase> CreateAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var database = new TestDatabase(connection);
        await using var context = database.CreateContext();
        await context.Database.EnsureCreatedAsync();
        await SeedBaseAsync(context);
        return database;
    }

    public ApplicationDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .Options);

    public async ValueTask DisposeAsync() => await _connection.DisposeAsync();

    public static ClaimsPrincipal Principal(string role, string userId, string? zoneId = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId),
            new(ClaimTypes.Role, role)
        };
        if (zoneId is not null)
            claims.Add(new Claim("ZoneId", zoneId));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    public static async Task SeedJanuaryReadingsAsync(ApplicationDbContext context)
    {
        context.MeterReadings.AddRange(
            new MeterReading
            {
                Id = "RDG-OPEN",
                MeterId = "MTR-1001",
                Timestamp = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                Reading = 100
            },
            new MeterReading
            {
                Id = "RDG-CLOSE",
                MeterId = "MTR-1001",
                Timestamp = new DateTime(2026, 1, 31, 23, 0, 0, DateTimeKind.Utc),
                Reading = 120
            });
        await context.SaveChangesAsync();
    }

    public static Bill CreateUnpaidBill(string id = "BILL-1001") => new()
    {
        Id = id,
        UserId = "USR-006",
        MeterId = "MTR-1001",
        ZoneId = "ZN-001",
        BillingMonth = "2026-01",
        PeriodStart = new DateOnly(2026, 1, 1),
        PeriodEnd = new DateOnly(2026, 1, 31),
        GeneratedOn = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
        DueDate = new DateTime(2026, 2, 15, 0, 0, 0, DateTimeKind.Utc),
        TariffRate = 5,
        PreviousReading = 100,
        CurrentReading = 120,
        TotalUnits = 20,
        EnergyCharge = 100,
        Amount = 100,
        Status = "Unpaid"
    };

    private static async Task SeedBaseAsync(ApplicationDbContext context)
    {
        context.Zones.AddRange(
            new Zone { Id = "ZN-001", Name = "Mangalore" },
            new Zone { Id = "ZN-002", Name = "Udupi" });
        context.Users.AddRange(
            new User { Id = "USR-001", Role = "enterprise", Name = "Enterprise", Email = "enterprise@test.local" },
            new User { Id = "USR-006", Role = "end_user", ZoneId = "ZN-001", Name = "Customer One", Email = "one@test.local" },
            new User { Id = "USR-007", Role = "end_user", ZoneId = "ZN-002", Name = "Customer Two", Email = "two@test.local" });
        context.Tariffs.Add(new Tariff { Id = "TRF-RES", Category = "Residential", FixedCharge = 0 });
        context.Meters.AddRange(
            new Meter { Id = "MTR-1001", OwnerId = "USR-006", ZoneId = "ZN-001", TariffId = "TRF-RES" },
            new Meter { Id = "MTR-1002", OwnerId = "USR-006", ZoneId = "ZN-001", TariffId = "TRF-RES" },
            new Meter { Id = "MTR-2001", OwnerId = "USR-007", ZoneId = "ZN-002", TariffId = "TRF-RES" });
        await context.SaveChangesAsync();
    }
}
