using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MDMS_PRoject_Backend.Application.Billing;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS.Tests;

public sealed class BillingTests
{
    [Fact]
    public void CalculatorUsesConsumptionAndFixedTariff()
    {
        var result = new FixedTariffBillingCalculator().Calculate(100, 120, 5);

        Assert.Equal(20d, result.Consumption);
        Assert.Equal(100m, result.Amount);
    }

    [Fact]
    public async Task GenerationRejectsDuplicateMeterPeriod()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await TestDatabase.SeedJanuaryReadingsAsync(context);
        var service = CreateBillingService(context, threshold: 35);
        var caller = TestDatabase.Principal("enterprise", "USR-001");
        var request = new GenerateBillRequest { MeterId = "MTR-1001", BillingMonth = "2026-01" };

        var bill = await service.GenerateAsync(caller, request, CancellationToken.None);
        var exception = await Assert.ThrowsAsync<ConflictException>(
            () => service.GenerateAsync(caller, request, CancellationToken.None));

        Assert.Equal(20d, bill.Consumption);
        Assert.Contains("already exists", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, await context.Bills.CountAsync());
    }

    [Theory]
    [InlineData(19, true)]
    [InlineData(20, false)]
    [InlineData(21, false)]
    public async Task GenerationCreatesAlertOnlyWhenConsumptionExceedsThreshold(
        double threshold,
        bool expectedAlert)
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await TestDatabase.SeedJanuaryReadingsAsync(context);
        var service = CreateBillingService(context, threshold);

        var bill = await service.GenerateAsync(
            TestDatabase.Principal("enterprise", "USR-001"),
            new GenerateBillRequest { MeterId = "MTR-1001", BillingMonth = "2026-01" },
            CancellationToken.None);

        var alerts = await context.Alerts.ToListAsync();
        Assert.Equal(20d, bill.Consumption);
        Assert.Equal(expectedAlert, alerts.Count == 1);
        if (expectedAlert)
        {
            Assert.Equal(19d, alerts[0].Threshold!.Value);
            Assert.Equal(20d, alerts[0].Consumption!.Value);
            Assert.Equal(new DateOnly(2026, 1, 1), alerts[0].PeriodStart);
            Assert.Equal(new DateOnly(2026, 1, 31), alerts[0].PeriodEnd);
        }
    }

    private static BillingGenerationService CreateBillingService(
        ApplicationDbContext context,
        double threshold)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Billing:RatePerUnit"] = "5",
                ["Alerts:HighConsumptionThreshold"] = threshold.ToString(System.Globalization.CultureInfo.InvariantCulture)
            })
            .Build();

        return new BillingGenerationService(context, configuration, new FixedTariffBillingCalculator());
    }
}
