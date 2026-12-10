using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;

namespace MDMS.Tests;

public sealed class DbInitializerTests
{
    [Fact]
    public async Task Initialize_PreservesExistingRecordsForSmallDatabase()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        context.MeterReadings.Add(new MeterReading
        {
            Id = "RDG-CUSTOM",
            MeterId = "MTR-1001",
            Timestamp = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc),
            Reading = 432.1
        });
        await context.SaveChangesAsync();

        DbInitializer.Initialize(context);

        Assert.Equal(3, context.Users.Count());
        var savedReading = Assert.Single(context.MeterReadings);
        Assert.Equal("RDG-CUSTOM", savedReading.Id);
        Assert.Equal(432.1, savedReading.Reading);
    }
}
