using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Utils;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MDMS_PRoject_Backend.Services;

public interface IReportPdfService
{
    Task<object> GetConsumptionSummaryAsync(ClaimsPrincipal caller, string? zoneId, string? billingMonth);
    Task<(byte[] Bytes, string FileName)> GenerateBillPdfAsync(ClaimsPrincipal caller, string billId);
    Task<ReportPayload> GenerateZoneConsumptionReportAsync(ClaimsPrincipal caller, string? zoneId, DateTime? from, DateTime? to, List<string>? meterIds, string format);
    Task<ReportPayload> GenerateMeterReportAsync(ClaimsPrincipal caller, string meterId, DateTime? from, DateTime? to, string format);
    Task<ReportPayload> GenerateEnterpriseComparisonReportAsync(DateTime? from, DateTime? to, string format);
    Task<ReportPayload> GenerateAuditLogsReportAsync(string? userId, string? action, string? resource, string? status, DateTime? from, DateTime? to, string format);
}

public class ReportPayload
{
    public string Format { get; set; } = "json";
    public object? JsonData { get; set; }
    public byte[]? FileBytes { get; set; }
    public string ContentType { get; set; } = "application/json";
    public string FileName { get; set; } = "report";
}

public class ReportPdfService : IReportPdfService
{
    private readonly ApplicationDbContext _context;

    public ReportPdfService(ApplicationDbContext context)
    {
        _context = context;
    }

    /// <summary>Aggregates billed monthly consumption and revenue grouped by zone within caller scope.</summary>
    public async Task<object> GetConsumptionSummaryAsync(ClaimsPrincipal caller, string? zoneId, string? billingMonth)
    {
        var query = _context.Bills.AsNoTracking().AsQueryable();

        if (caller.IsZoneAdmin())
            zoneId = caller.GetZoneId();

        if (!string.IsNullOrEmpty(zoneId))
            query = query.Where(b => b.ZoneId == zoneId);

        if (!string.IsNullOrEmpty(billingMonth))
            query = query.Where(b => b.BillingMonth == billingMonth);

        var rawSummary = await query
            .GroupBy(b => new { b.ZoneId, b.BillingMonth })
            .Select(g => new
            {
                g.Key.ZoneId,
                g.Key.BillingMonth,
                TotalBills = g.Count(),
                TotalUnitsKwh = g.Sum(b => b.TotalUnits),
                TotalAmountInr = g.Sum(b => b.Amount)
            })
            .OrderByDescending(x => x.BillingMonth)
            .ToListAsync();

        return rawSummary.Select(x => new
        {
            x.ZoneId,
            x.BillingMonth,
            x.TotalBills,
            TotalUnitsKwh = Math.Round(x.TotalUnitsKwh, 2),
            x.TotalAmountInr
        }).ToList();
    }

    /// <summary>Renders a PDF invoice for a stored bill and its persisted BillDays without recalculating tariffs.</summary>
    public async Task<(byte[] Bytes, string FileName)> GenerateBillPdfAsync(ClaimsPrincipal caller, string billId)
    {
        var bill = await _context.Bills
            .Include(b => b.User)
            .Include(b => b.Meter)
            .Include(b => b.Zone)
            .Include(b => b.BillDays)
            .FirstOrDefaultAsync(b => b.Id == billId)
            ?? throw new NotFoundException($"Bill '{billId}' not found.");

        if (!caller.CanAccessUser(bill.UserId, bill.ZoneId))
            throw new ForbiddenException("You do not have permission to download this bill PDF.");

        var orderedDays = bill.BillDays.OrderBy(d => d.Date).ToList();
        if (orderedDays.Count == 0)
            orderedDays = await BillDayBuilder.BuildAsync(_context, bill);

        var pdfBytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(9.5f));

                page.Header().Column(h =>
                {
                    h.Item().Text($"MDMS Electricity Bill — {bill.Id}").FontSize(16).Bold().FontColor(Colors.Blue.Darken3);
                    h.Item().Text($"Billing Period: {bill.BillingMonth} | Zone: {bill.Zone?.Name ?? bill.ZoneId} | Meter: {bill.MeterId}")
                        .FontSize(9.5f).FontColor(Colors.Grey.Darken2);
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(8);

                    col.Item().Table(summary =>
                    {
                        summary.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn();
                            c.RelativeColumn();
                        });

                        summary.Cell().Padding(4).Text($"Customer: {bill.User?.Name ?? bill.UserId}");
                        summary.Cell().Padding(4).Text($"Status: {bill.Status}").Bold();
                        summary.Cell().Padding(4).Text($"Previous Reading: {bill.PreviousReading} kWh");
                        summary.Cell().Padding(4).Text($"Current Reading: {bill.CurrentReading} kWh");
                        summary.Cell().Padding(4).Text($"Total Units: {bill.TotalUnits} kWh");
                        summary.Cell().Padding(4).Text($"Due Date: {bill.DueDate:yyyy-MM-dd}");
                        summary.Cell().Padding(4).Text($"Energy Charge: INR {bill.EnergyCharge:F2}");
                        summary.Cell().Padding(4).Text($"Fixed Charge: INR {bill.FixedCharge:F2}");
                        summary.Cell().Padding(4).Text($"Tax: INR {bill.TaxAmount:F2}");
                        summary.Cell().Padding(4).Text($"Total Payable: INR {bill.Amount:F2}").Bold().FontSize(11);
                    });

                    if (orderedDays.Count > 0)
                    {
                        col.Item().PaddingTop(8).Text("Daily Breakdown").FontSize(11).Bold();
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(2);
                                c.RelativeColumn(1.5f);
                                c.RelativeColumn(1.5f);
                                c.RelativeColumn(1.5f);
                            });

                            table.Header(header =>
                            {
                                header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("Date").Bold();
                                header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("Reading (kWh)").Bold();
                                header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("Usage (kWh)").Bold();
                                header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("Cost (INR)").Bold();
                            });

                            foreach (var day in orderedDays)
                            {
                                table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text(day.Date.ToString("yyyy-MM-dd"));
                                table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text($"{day.Reading:F1}");
                                table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text($"{day.Consumption:F1}");
                                table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text($"{day.Cost:F2}");
                            }
                        });
                    }
                });

                page.Footer().AlignCenter().Text($"Generated on {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC | Scope: {bill.MeterId}");
            });
        }).GeneratePdf();

        return (pdfBytes, $"{bill.Id}.pdf");
    }

    /// <summary>Builds a Zone Consumption report (PDF, CSV, or JSON) aggregated from persisted MeterReadings inside zone scope.</summary>
    public async Task<ReportPayload> GenerateZoneConsumptionReportAsync(
        ClaimsPrincipal caller,
        string? zoneId,
        DateTime? from,
        DateTime? to,
        List<string>? meterIds,
        string format)
    {
        var effectiveZoneId = caller.IsZoneAdmin() ? caller.GetZoneId() : zoneId;
        if (caller.IsZoneAdmin() && !string.IsNullOrEmpty(zoneId) && zoneId != effectiveZoneId)
            throw new ForbiddenException("Zone Admins can only generate reports for their own zone.");

        var startUtc = (from ?? DateTime.UtcNow.AddDays(-30)).ToUniversalTime();
        var endUtc = (to ?? DateTime.UtcNow).ToUniversalTime();
        if (endUtc < startUtc)
            throw new BusinessRuleException("'to' date must be greater than or equal to 'from' date.");

        var query = _context.MeterReadings
            .Include(r => r.Meter)
            .Where(r => r.Timestamp >= startUtc && r.Timestamp <= endUtc && r.Meter != null);

        if (!string.IsNullOrWhiteSpace(effectiveZoneId))
            query = query.Where(r => r.Meter!.ZoneId == effectiveZoneId);

        if (meterIds is { Count: > 0 })
            query = query.Where(r => meterIds.Contains(r.MeterId));

        var rawRows = await query
            .GroupBy(r => new { r.MeterId, ZoneName = r.Meter!.ZoneName ?? r.Meter.ZoneId, OwnerName = r.Meter.OwnerName ?? r.Meter.OwnerId })
            .Select(g => new
            {
                g.Key.MeterId,
                g.Key.ZoneName,
                g.Key.OwnerName,
                ReadingCount = g.Count(),
                TotalConsumptionKwh = g.Sum(x => x.Consumption),
                AverageConsumptionKwh = g.Average(x => x.Consumption),
                PeakReadingKwh = g.Max(x => x.Consumption)
            })
            .ToListAsync();

        var rows = rawRows.Select(r => new
        {
            r.MeterId,
            r.ZoneName,
            r.OwnerName,
            r.ReadingCount,
            TotalConsumptionKwh = Math.Round(r.TotalConsumptionKwh, 2),
            AverageConsumptionKwh = Math.Round(r.AverageConsumptionKwh, 2),
            PeakReadingKwh = Math.Round(r.PeakReadingKwh, 2)
        })
        .OrderByDescending(x => x.TotalConsumptionKwh)
        .ToList();

        var scopeLabel = string.IsNullOrWhiteSpace(effectiveZoneId) ? "All Zones" : $"Zone {effectiveZoneId}";
        var periodLabel = $"{startUtc:yyyy-MM-dd} to {endUtc:yyyy-MM-dd}";
        var normFormat = (format ?? "json").Trim().ToLower();

        if (normFormat == "csv")
        {
            var sb = new StringBuilder();
            sb.AppendLine("MeterId,ZoneName,OwnerName,ReadingCount,TotalConsumptionKwh,AverageConsumptionKwh,PeakReadingKwh");
            foreach (var r in rows)
            {
                sb.AppendLine($"{CsvHelperUtils.SafeCsv(r.MeterId)},{CsvHelperUtils.SafeCsv(r.ZoneName)},{CsvHelperUtils.SafeCsv(r.OwnerName)},{r.ReadingCount},{r.TotalConsumptionKwh},{r.AverageConsumptionKwh},{r.PeakReadingKwh}");
            }
            return new ReportPayload
            {
                Format = "csv",
                FileBytes = Encoding.UTF8.GetBytes(sb.ToString()),
                ContentType = "text/csv",
                FileName = $"zone_consumption_{effectiveZoneId ?? "all"}.csv"
            };
        }

        if (normFormat == "pdf")
        {
            var pdfBytes = BuildTablePdf(
                "MDMS Zone Consumption Report",
                periodLabel,
                scopeLabel,
                new[] { "Meter ID", "Zone", "Customer", "Readings", "Total (kWh)", "Avg (kWh)", "Peak (kWh)" },
                rows.Select(r => new[] { r.MeterId, r.ZoneName, r.OwnerName, r.ReadingCount.ToString(), $"{r.TotalConsumptionKwh:F2}", $"{r.AverageConsumptionKwh:F2}", $"{r.PeakReadingKwh:F2}" }).ToList()
            );
            return new ReportPayload
            {
                Format = "pdf",
                FileBytes = pdfBytes,
                ContentType = "application/pdf",
                FileName = $"zone_consumption_{effectiveZoneId ?? "all"}.pdf"
            };
        }

        return new ReportPayload { Format = "json", JsonData = new { period = periodLabel, scope = scopeLabel, items = rows } };
    }

    /// <summary>Generates a Meter-Specific report (PDF, CSV, or JSON) over a validated date range within caller permissions.</summary>
    public async Task<ReportPayload> GenerateMeterReportAsync(ClaimsPrincipal caller, string meterId, DateTime? from, DateTime? to, string format)
    {
        var meter = await _context.Meters.Include(m => m.Zone).FirstOrDefaultAsync(m => m.Id == meterId)
            ?? throw new NotFoundException($"Meter '{meterId}' not found.");

        if (!caller.CanAccessUser(meter.OwnerId, meter.ZoneId))
            throw new ForbiddenException("You do not have permission to access this meter report.");

        var startUtc = (from ?? DateTime.UtcNow.AddDays(-7)).ToUniversalTime();
        var endUtc = (to ?? DateTime.UtcNow).ToUniversalTime();
        if (endUtc < startUtc)
            throw new BusinessRuleException("'to' date must be greater than or equal to 'from' date.");

        var readings = await _context.MeterReadings
            .Where(r => r.MeterId == meterId && r.Timestamp >= startUtc && r.Timestamp <= endUtc)
            .OrderByDescending(r => r.Timestamp)
            .Take(500)
            .ToListAsync();

        var periodLabel = $"{startUtc:yyyy-MM-dd} to {endUtc:yyyy-MM-dd}";
        var scopeLabel = $"Meter {meter.Id} ({meter.Zone?.Name ?? meter.ZoneId})";
        var normFormat = (format ?? "json").Trim().ToLower();

        if (normFormat == "csv")
        {
            var sb = new StringBuilder();
            sb.AppendLine("ReadingId,MeterId,TimestampUtc,Granularity,CumulativeReadingKwh,ConsumptionKwh,Note");
            foreach (var r in readings)
            {
                sb.AppendLine($"{CsvHelperUtils.SafeCsv(r.Id)},{CsvHelperUtils.SafeCsv(r.MeterId)},{CsvHelperUtils.SafeCsv(r.Timestamp.ToString("O"))},{CsvHelperUtils.SafeCsv(r.Granularity)},{r.Reading},{r.Consumption},{CsvHelperUtils.SafeCsv(r.Note)}");
            }
            return new ReportPayload
            {
                Format = "csv",
                FileBytes = Encoding.UTF8.GetBytes(sb.ToString()),
                ContentType = "text/csv",
                FileName = $"meter_report_{meterId}.csv"
            };
        }

        if (normFormat == "pdf")
        {
            var pdfBytes = BuildTablePdf(
                $"MDMS Meter Readings Report — {meter.Id}",
                periodLabel,
                scopeLabel,
                new[] { "Timestamp (UTC)", "Granularity", "Reading (kWh)", "Usage (kWh)", "Note" },
                readings.Take(120).Select(r => new[] { r.Timestamp.ToString("yyyy-MM-dd HH:mm"), r.Granularity, $"{r.Reading:F2}", $"{r.Consumption:F2}", r.Note ?? "-" }).ToList()
            );
            return new ReportPayload
            {
                Format = "pdf",
                FileBytes = pdfBytes,
                ContentType = "application/pdf",
                FileName = $"meter_report_{meterId}.pdf"
            };
        }

        return new ReportPayload
        {
            Format = "json",
            JsonData = new
            {
                period = periodLabel,
                scope = scopeLabel,
                totalConsumptionKwh = Math.Round(readings.Sum(r => r.Consumption), 2),
                readingsCount = readings.Count,
                readings
            }
        };
    }

    /// <summary>Generates an Enterprise cross-zone comparison report (PDF, CSV, or JSON) from persisted readings and counts.</summary>
    public async Task<ReportPayload> GenerateEnterpriseComparisonReportAsync(DateTime? from, DateTime? to, string format)
    {
        var startUtc = (from ?? DateTime.UtcNow.AddDays(-30)).ToUniversalTime();
        var endUtc = (to ?? DateTime.UtcNow).ToUniversalTime();
        if (endUtc < startUtc)
            throw new BusinessRuleException("'to' date must be greater than or equal to 'from' date.");

        var zones = await _context.Zones.AsNoTracking().ToListAsync();
        var readingByZone = await _context.MeterReadings
            .Where(r => r.Timestamp >= startUtc && r.Timestamp <= endUtc && r.Meter != null)
            .GroupBy(r => r.Meter!.ZoneId)
            .Select(g => new { ZoneId = g.Key, Consumption = g.Sum(r => r.Consumption) })
            .ToListAsync();

        var customerCounts = await _context.Users
            .Where(u => u.Role == "end_user" && u.ZoneId != null)
            .GroupBy(u => u.ZoneId!)
            .Select(g => new { ZoneId = g.Key, Count = g.Count() })
            .ToListAsync();

        var rows = zones.Select(z => new
        {
            z.Id,
            z.Name,
            z.Status,
            z.TotalMeters,
            CustomersCount = customerCounts.FirstOrDefault(c => c.ZoneId == z.Id)?.Count ?? 0,
            ReadingConsumptionKwh = Math.Round(readingByZone.FirstOrDefault(r => r.ZoneId == z.Id)?.Consumption ?? 0.0, 2)
        }).OrderByDescending(x => x.ReadingConsumptionKwh).ToList();

        var periodLabel = $"{startUtc:yyyy-MM-dd} to {endUtc:yyyy-MM-dd}";
        var normFormat = (format ?? "json").Trim().ToLower();

        if (normFormat == "csv")
        {
            var sb = new StringBuilder();
            sb.AppendLine("ZoneId,ZoneName,Status,TotalMeters,CustomersCount,ReadingConsumptionKwh");
            foreach (var r in rows)
            {
                sb.AppendLine($"{CsvHelperUtils.SafeCsv(r.Id)},{CsvHelperUtils.SafeCsv(r.Name)},{CsvHelperUtils.SafeCsv(r.Status)},{r.TotalMeters},{r.CustomersCount},{r.ReadingConsumptionKwh}");
            }
            return new ReportPayload
            {
                Format = "csv",
                FileBytes = Encoding.UTF8.GetBytes(sb.ToString()),
                ContentType = "text/csv",
                FileName = "enterprise_zone_comparison.csv"
            };
        }

        if (normFormat == "pdf")
        {
            var pdfBytes = BuildTablePdf(
                "MDMS Enterprise Zone Comparison Report",
                periodLabel,
                "Organization-Wide",
                new[] { "Zone ID", "Zone Name", "Status", "Meters", "Customers", "Reading Usage (kWh)" },
                rows.Select(r => new[] { r.Id, r.Name, r.Status, r.TotalMeters.ToString(), r.CustomersCount.ToString(), $"{r.ReadingConsumptionKwh:F2}" }).ToList()
            );
            return new ReportPayload
            {
                Format = "pdf",
                FileBytes = pdfBytes,
                ContentType = "application/pdf",
                FileName = "enterprise_zone_comparison.pdf"
            };
        }

        return new ReportPayload { Format = "json", JsonData = new { period = periodLabel, scope = "Organization-Wide", zones = rows } };
    }

    /// <summary>Exports filtered audit log entries into formula-safe CSV or formatted QuestPDF report payloads.</summary>
    public async Task<ReportPayload> GenerateAuditLogsReportAsync(
        string? userId,
        string? action,
        string? resource,
        string? status,
        DateTime? from,
        DateTime? to,
        string format)
    {
        var query = _context.AuditLogs.AsQueryable();

        if (!string.IsNullOrEmpty(userId))   query = query.Where(a => a.UserId == userId);
        if (!string.IsNullOrEmpty(action))   query = query.Where(a => a.Action.ToLower().Contains(action.ToLower()));
        if (!string.IsNullOrEmpty(resource)) query = query.Where(a => a.Resource != null && a.Resource.ToLower().Contains(resource.ToLower()));
        if (!string.IsNullOrEmpty(status))   query = query.Where(a => a.Status.ToLower() == status.ToLower());
        if (from.HasValue)                   query = query.Where(a => a.Timestamp >= from.Value);
        if (to.HasValue)                     query = query.Where(a => a.Timestamp <= to.Value);

        var logs = await query.OrderByDescending(a => a.Timestamp).ToListAsync();
        var periodLabel = $"{(from?.ToString("yyyy-MM-dd") ?? "Start")} to {(to?.ToString("yyyy-MM-dd") ?? "Now")}";
        var normFormat = (format ?? "csv").Trim().ToLower();

        if (normFormat == "pdf")
        {
            var pdfBytes = BuildTablePdf(
                "MDMS Enterprise Audit Logs Report",
                periodLabel,
                "Organization-Wide",
                new[] { "Timestamp (UTC)", "User", "Action", "Resource", "Status" },
                logs.Take(250).Select(l => new[] { l.Timestamp.ToString("yyyy-MM-dd HH:mm"), l.UserName ?? "-", l.Action, l.Resource ?? "-", l.Status }).ToList()
            );
            return new ReportPayload
            {
                Format = "pdf",
                FileBytes = pdfBytes,
                ContentType = "application/pdf",
                FileName = "audit_logs.pdf"
            };
        }

        var sb = new StringBuilder();
        sb.AppendLine("Id,Timestamp,UserId,UserName,Action,Resource,Status");
        foreach (var l in logs)
        {
            sb.AppendLine($"{CsvHelperUtils.SafeCsv(l.Id)},{CsvHelperUtils.SafeCsv(l.Timestamp.ToString("O"))},{CsvHelperUtils.SafeCsv(l.UserId)},{CsvHelperUtils.SafeCsv(l.UserName)},{CsvHelperUtils.SafeCsv(l.Action)},{CsvHelperUtils.SafeCsv(l.Resource)},{CsvHelperUtils.SafeCsv(l.Status)}");
        }
        return new ReportPayload
        {
            Format = "csv",
            FileBytes = Encoding.UTF8.GetBytes(sb.ToString()),
            ContentType = "text/csv",
            FileName = "audit_logs.csv"
        };
    }

    /// <summary>Renders a consistent branded QuestPDF table report with title, selected period, scope, and UTC timestamp.</summary>
    private static byte[] BuildTablePdf(string title, string period, string scope, string[] headers, List<string[]> rows)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(24);
                page.DefaultTextStyle(x => x.FontSize(8.8f));

                page.Header().Column(h =>
                {
                    h.Item().Text(title).FontSize(15).Bold().FontColor(Colors.Blue.Darken3);
                    h.Item().Text($"Selected Period: {period} | Context: {scope}").FontSize(9).FontColor(Colors.Grey.Darken2);
                });

                page.Content().PaddingVertical(10).Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        for (int i = 0; i < headers.Length; i++) c.RelativeColumn();
                    });

                    table.Header(h =>
                    {
                        foreach (var col in headers)
                            h.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text(col).Bold();
                    });

                    foreach (var row in rows)
                    {
                        foreach (var cell in row)
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(cell);
                    }
                });

                page.Footer().AlignCenter().Text($"Generated on {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC | {scope}");
            });
        }).GeneratePdf();
    }
}
