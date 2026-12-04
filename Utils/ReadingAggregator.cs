using System.Globalization;
using MDMS_PRoject_Backend.Models.DTOs;

namespace MDMS_PRoject_Backend.Utils;

public readonly record struct ReadingPoint(DateTime Timestamp, double Consumption);

/// <summary>
/// Small, pure, side-effect-free grouping and summing functions over MeterReadings.
/// Produces Day (24h), Week (7d), Month (Week 1-5), Year (12m), and Heat-Map intensities.
/// </summary>
public static class ReadingAggregator
{
    public static ConsumptionGraphDto AggregateDay(
        IReadOnlyList<ReadingPoint> currentReadings,
        IReadOnlyList<ReadingPoint> previousReadings,
        DateTime targetDateUtc)
    {
        var dayStart = targetDateUtc.Date;
        var prevStart = dayStart.AddDays(-1);

        var curByHour = currentReadings
            .Where(r => r.Timestamp >= dayStart && r.Timestamp < dayStart.AddDays(1))
            .GroupBy(r => r.Timestamp.Hour)
            .ToDictionary(g => g.Key, g => Math.Round(g.Sum(x => x.Consumption), 2));

        var prevByHour = previousReadings
            .Where(r => r.Timestamp >= prevStart && r.Timestamp < dayStart)
            .GroupBy(r => r.Timestamp.Hour)
            .ToDictionary(g => g.Key, g => Math.Round(g.Sum(x => x.Consumption), 2));

        var labels = new List<string>(24);
        var current = new List<double>(24);
        var previous = new List<double>(24);

        for (int h = 0; h < 24; h++)
        {
            labels.Add($"{h:D2}:00");
            current.Add(curByHour.GetValueOrDefault(h, 0.0));
            previous.Add(prevByHour.GetValueOrDefault(h, 0.0));
        }

        return BuildGraphDto(labels, current, previous);
    }

    public static ConsumptionGraphDto AggregateWeek(
        IReadOnlyList<ReadingPoint> currentReadings,
        IReadOnlyList<ReadingPoint> previousReadings,
        DateTime endDateUtc)
    {
        var endDay = endDateUtc.Date;
        var startDay = endDay.AddDays(-6);
        var prevStart = startDay.AddDays(-7);

        var curByDate = currentReadings
            .Where(r => r.Timestamp >= startDay && r.Timestamp < endDay.AddDays(1))
            .GroupBy(r => r.Timestamp.Date)
            .ToDictionary(g => g.Key, g => Math.Round(g.Sum(x => x.Consumption), 2));

        var prevByDate = previousReadings
            .Where(r => r.Timestamp >= prevStart && r.Timestamp < startDay)
            .GroupBy(r => r.Timestamp.Date)
            .ToDictionary(g => g.Key, g => Math.Round(g.Sum(x => x.Consumption), 2));

        var labels = new List<string>(7);
        var current = new List<double>(7);
        var previous = new List<double>(7);

        for (int i = 0; i < 7; i++)
        {
            var d = startDay.AddDays(i);
            var prevD = prevStart.AddDays(i);
            labels.Add(d.ToString("ddd dd", CultureInfo.InvariantCulture));
            current.Add(curByDate.GetValueOrDefault(d, 0.0));
            previous.Add(prevByDate.GetValueOrDefault(prevD, 0.0));
        }

        return BuildGraphDto(labels, current, previous);
    }

    public static ConsumptionGraphDto AggregateMonth(
        IReadOnlyList<ReadingPoint> currentReadings,
        IReadOnlyList<ReadingPoint> previousReadings,
        int year,
        int month)
    {
        var monthStart = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
        var monthEnd = monthStart.AddMonths(1);
        var prevMonthStart = monthStart.AddMonths(-1);

        int daysInCur = DateTime.DaysInMonth(year, month);
        int daysInPrev = DateTime.DaysInMonth(prevMonthStart.Year, prevMonthStart.Month);
        int weekCount = (daysInCur > 28 || daysInPrev > 28) ? 5 : 4;

        var curByWeek = currentReadings
            .Where(r => r.Timestamp >= monthStart && r.Timestamp < monthEnd)
            .GroupBy(r => GetWeekOfMonthBucket(r.Timestamp.Day))
            .ToDictionary(g => g.Key, g => Math.Round(g.Sum(x => x.Consumption), 2));

        var prevByWeek = previousReadings
            .Where(r => r.Timestamp >= prevMonthStart && r.Timestamp < monthStart)
            .GroupBy(r => GetWeekOfMonthBucket(r.Timestamp.Day))
            .ToDictionary(g => g.Key, g => Math.Round(g.Sum(x => x.Consumption), 2));

        var labels = new List<string>(weekCount);
        var current = new List<double>(weekCount);
        var previous = new List<double>(weekCount);

        for (int w = 1; w <= weekCount; w++)
        {
            labels.Add($"Week {w}");
            current.Add(curByWeek.GetValueOrDefault(w, 0.0));
            previous.Add(prevByWeek.GetValueOrDefault(w, 0.0));
        }

        return BuildGraphDto(labels, current, previous);
    }

    public static ConsumptionGraphDto AggregateYear(
        IReadOnlyList<ReadingPoint> currentReadings,
        IReadOnlyList<ReadingPoint> previousReadings,
        DateTime referenceUtc)
    {
        var curEndMonth = new DateTime(referenceUtc.Year, referenceUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var curStartMonth = curEndMonth.AddMonths(-11);
        var prevStartMonth = curStartMonth.AddMonths(-12);

        var curByYm = currentReadings
            .Where(r => r.Timestamp >= curStartMonth && r.Timestamp < curEndMonth.AddMonths(1))
            .GroupBy(r => (r.Timestamp.Year, r.Timestamp.Month))
            .ToDictionary(g => g.Key, g => Math.Round(g.Sum(x => x.Consumption), 2));

        var prevByYm = previousReadings
            .Where(r => r.Timestamp >= prevStartMonth && r.Timestamp < curStartMonth)
            .GroupBy(r => (r.Timestamp.Year, r.Timestamp.Month))
            .ToDictionary(g => g.Key, g => Math.Round(g.Sum(x => x.Consumption), 2));

        var labels = new List<string>(12);
        var current = new List<double>(12);
        var previous = new List<double>(12);

        for (int i = 0; i < 12; i++)
        {
            var m = curStartMonth.AddMonths(i);
            var prevM = prevStartMonth.AddMonths(i);
            labels.Add(m.ToString("MMM yy", CultureInfo.InvariantCulture));
            current.Add(curByYm.GetValueOrDefault((m.Year, m.Month), 0.0));
            previous.Add(prevByYm.GetValueOrDefault((prevM.Year, prevM.Month), 0.0));
        }

        return BuildGraphDto(labels, current, previous);
    }

    public static int GetWeekOfMonthBucket(int dayOfMonth) => ((dayOfMonth - 1) / 7) + 1;

    public static ConsumptionGraphDto BuildGraphDto(List<string> labels, List<double> current, List<double> previous)
    {
        if (current.Count == 0)
        {
            return new ConsumptionGraphDto { Labels = labels, Current = current, Previous = previous };
        }

        return new ConsumptionGraphDto
        {
            Total = Math.Round(current.Sum(), 2),
            Average = Math.Round(current.Average(), 2),
            Max = Math.Round(current.Max(), 2),
            Min = Math.Round(current.Min(), 2),
            Labels = labels,
            Current = current,
            Previous = previous
        };
    }

    public static List<HeatMapZoneDto> ComputeHeatMap(IEnumerable<(string ZoneId, string ZoneName, double ConsumptionKwh)> zoneTotals)
    {
        var list = zoneTotals.OrderByDescending(z => z.ConsumptionKwh).ToList();
        double max = list.Count > 0 ? list.Max(z => z.ConsumptionKwh) : 0;

        return list.Select(z => new HeatMapZoneDto
        {
            ZoneId = z.ZoneId,
            ZoneName = z.ZoneName,
            ConsumptionKwh = Math.Round(z.ConsumptionKwh, 2),
            IntensityPercent = max > 0 ? Math.Round((z.ConsumptionKwh / max) * 100.0, 1) : 0.0
        }).ToList();
    }
}

public class HeatMapZoneDto
{
    public string ZoneId { get; set; } = string.Empty;
    public string ZoneName { get; set; } = string.Empty;
    public double ConsumptionKwh { get; set; }
    public double IntensityPercent { get; set; }
}
