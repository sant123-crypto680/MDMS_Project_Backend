using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;

namespace MDMS_PRoject_Backend.Utils;

/// <summary>Builds daily bill rows from the meter's cumulative readings for the bill period.</summary>
public static class BillDayBuilder
{
    public static async Task<List<BillDay>> BuildAsync(
        ApplicationDbContext context,
        Bill bill,
        CancellationToken cancellationToken = default)
    {
        var start = DateTime.SpecifyKind(bill.PeriodStart.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
        var endExclusive = DateTime.SpecifyKind(bill.PeriodEnd.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
        var readings = await context.MeterReadings.AsNoTracking()
            .Where(reading => reading.MeterId == bill.MeterId &&
                              reading.Timestamp >= start && reading.Timestamp < endExclusive)
            .OrderBy(reading => reading.Timestamp)
            .Select(reading => new { reading.Timestamp, reading.Reading })
            .ToListAsync(cancellationToken);

        var dailyReadings = readings
            .GroupBy(reading => DateOnly.FromDateTime(reading.Timestamp))
            .Select(group => new
            {
                Date = group.Key,
                Reading = group.OrderBy(reading => reading.Timestamp).Last().Reading
            })
            .OrderBy(day => day.Date)
            .ToList();

        var days = new List<BillDay>(dailyReadings.Count);
        var previousReading = bill.OpeningReading;
        var totalConsumption = bill.ClosingReading - bill.OpeningReading;
        decimal assignedCost = 0;

        for (var index = 0; index < dailyReadings.Count; index++)
        {
            var daily = dailyReadings[index];
            var consumption = daily.Reading - previousReading;
            var cost = index == dailyReadings.Count - 1
                ? bill.EnergyCharge - assignedCost
                : totalConsumption > 0
                    ? decimal.Round(bill.EnergyCharge * (decimal)(consumption / totalConsumption), 2)
                    : 0;

            days.Add(new BillDay
            {
                Id = $"BDAY-{Guid.NewGuid():N}",
                BillId = bill.Id,
                Date = DateTime.SpecifyKind(daily.Date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc),
                Reading = daily.Reading,
                Consumption = consumption,
                Cost = cost
            });

            assignedCost += cost;
            previousReading = daily.Reading;
        }

        return days;
    }
}
