using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models.DTOs;

namespace MDMS_PRoject_Backend.Services;

public interface IDashboardService
{
    Task<EndUserDashboardDto> GetEndUserDashboardAsync(ClaimsPrincipal caller, string userId, string range);
    Task<ZoneAdminDashboardDto> GetZoneAdminDashboardAsync(ClaimsPrincipal caller, string zoneId, string range);
    Task<EnterpriseDashboardDto> GetEnterpriseDashboardAsync();
    Task<object> GetEnterpriseMapAsync(ClaimsPrincipal caller);
}

public class DashboardService : IDashboardService
{
    private readonly ApplicationDbContext _context;
    private readonly IAnalyticsService _analytics;

    public DashboardService(ApplicationDbContext context, IAnalyticsService analytics)
    {
        _context = context;
        _analytics = analytics;
    }

    /// <summary>Assembles meters, bills, outstanding balance, last payment, alerts, and reading-derived chart for an end-user.</summary>
    public async Task<EndUserDashboardDto> GetEndUserDashboardAsync(ClaimsPrincipal caller, string userId, string range)
    {
        if (caller.IsEndUser() && caller.GetUserId() != userId)
            throw new ForbiddenException("You can only view your own dashboard.");

        var user = await _context.Users.AsNoTracking()
            .Include(u => u.Zone)
            .FirstOrDefaultAsync(u => u.Id == userId)
            ?? throw new NotFoundException($"User '{userId}' not found.");

        if (!caller.CanAccessUser(user.Id, user.ZoneId))
            throw new ForbiddenException("You do not have permission to view this user's dashboard.");

        var meters = await _context.Meters.AsNoTracking()
            .Where(m => m.OwnerId == userId)
            .OrderByDescending(m => m.IsPrimary)
            .ToListAsync();

        var primaryMeter = meters.FirstOrDefault();
        MeterOverviewDto? primaryMeterDto = primaryMeter == null ? null : new MeterOverviewDto
        {
            Id = primaryMeter.Id,
            TariffCategory = primaryMeter.TariffCategory ?? "Standard",
            LastReading = primaryMeter.LastReading,
            LastReadingAt = primaryMeter.LastReadingAt,
            Status = primaryMeter.Status
        };

        var bills = await _context.Bills.AsNoTracking()
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.BillingMonth)
            .Take(6)
            .ToListAsync();

        var latestBill = bills.FirstOrDefault();
        var outstandingBalance = bills.Where(b => b.Status != "Paid").Sum(b => b.Amount);

        CurrentBillSummaryDto? currentBillDto = latestBill == null ? null : new CurrentBillSummaryDto
        {
            BillId = latestBill.Id,
            BillingMonth = latestBill.BillingMonth,
            ConsumptionUnits = latestBill.TotalUnits,
            Amount = latestBill.Amount,
            DueDate = latestBill.DueDate,
            Status = latestBill.Status
        };

        var lastPayment = await _context.Payments.AsNoTracking()
            .Where(p => p.UserId == userId && p.Status == "Success")
            .OrderByDescending(p => p.PaidOn)
            .FirstOrDefaultAsync();

        LastPaymentSummaryDto? lastPaymentDto = lastPayment == null ? null : new LastPaymentSummaryDto
        {
            PaymentId = lastPayment.Id,
            Amount = lastPayment.AmountPaid,
            Method = lastPayment.Method,
            PaidOn = lastPayment.PaidOn
        };

        var consumptionGraphDto = await _analytics.GetConsumptionChartAsync(caller, "user", userId, range, null);

        var recentBills = bills.Take(5).Select(b => new RecentBillDto
        {
            Id = b.Id,
            BillingMonth = b.BillingMonth,
            TotalUnits = b.TotalUnits,
            Amount = b.Amount,
            DueDate = b.DueDate,
            Status = b.Status,
            PaidOn = b.PaidOn
        }).ToList();

        var recentAlerts = new List<RecentAlertDto>();
        if (user.ZoneId != null)
        {
            recentAlerts = await _context.Alerts.AsNoTracking()
                .Where(a => a.ZoneId == user.ZoneId)
                .OrderByDescending(a => a.CreatedAt)
                .Take(5)
                .Select(a => new RecentAlertDto
                {
                    Id = a.Id,
                    Type = a.Type,
                    Severity = a.Severity,
                    Status = a.Status,
                    Message = a.Message,
                    CreatedAt = a.CreatedAt
                })
                .ToListAsync();
        }

        return new EndUserDashboardDto
        {
            UserId = user.Id,
            UserName = user.Name,
            ZoneId = user.ZoneId ?? "N/A",
            ZoneName = user.Zone?.Name ?? "N/A",
            TotalMeters = meters.Count,
            PrimaryMeter = primaryMeterDto,
            CurrentMonthBill = currentBillDto,
            OutstandingBalance = outstandingBalance,
            LastPayment = lastPaymentDto,
            ConsumptionGraph = consumptionGraphDto,
            RecentBills = recentBills,
            RecentAlerts = recentAlerts
        };
    }

    /// <summary>Assembles meter health, financials, alerts, and reading trends for the permitted zone.</summary>
    public async Task<ZoneAdminDashboardDto> GetZoneAdminDashboardAsync(ClaimsPrincipal caller, string zoneId, string range)
    {
        if (!caller.CanAccessZone(zoneId))
            throw new ForbiddenException("Zone Admins can only view their own zone dashboard.");

        var zone = await _context.Zones.AsNoTracking()
            .Include(z => z.Admin)
            .FirstOrDefaultAsync(z => z.Id == zoneId)
            ?? throw new NotFoundException($"Zone '{zoneId}' not found.");

        var meters = await _context.Meters.AsNoTracking()
            .Where(m => m.ZoneId == zoneId)
            .Select(m => new { m.Status })
            .ToListAsync();

        var totalMeters = meters.Count;
        var activeMeters = meters.Count(m => m.Status == "Active");
        var totalCustomers = await _context.Users.CountAsync(u => u.ZoneId == zoneId && u.Role == "end_user");

        var consumptionData = await _context.Bills
            .Where(b => b.ZoneId == zoneId)
            .GroupBy(b => 1)
            .Select(g => new { TotalUnits = g.Sum(b => b.TotalUnits) })
            .FirstOrDefaultAsync();

        double totalPowerKwh = consumptionData?.TotalUnits ?? 0;
        double avgPerCustomer = totalCustomers > 0 ? Math.Round(totalPowerKwh / totalCustomers, 2) : 0;

        var financials = await _context.Bills
            .Where(b => b.ZoneId == zoneId)
            .GroupBy(b => 1)
            .Select(g => new
            {
                TotalBilled = g.Sum(b => b.Amount),
                PendingCount = g.Count(b => b.Status != "Paid"),
                PendingAmt = g.Where(b => b.Status != "Paid").Sum(b => b.Amount)
            })
            .FirstOrDefaultAsync();

        var collectedRevenue = await _context.Payments
            .Where(p => _context.Bills
                .Where(b => b.ZoneId == zoneId)
                .Select(b => b.Id)
                .Contains(p.BillId) && p.Status == "Success")
            .SumAsync(p => p.AmountPaid);

        var alertCounts = await _context.Alerts
            .Where(a => a.ZoneId == zoneId)
            .GroupBy(a => a.Severity)
            .Select(g => new { Severity = g.Key, Count = g.Count() })
            .ToListAsync();

        var recentAlerts = await _context.Alerts.AsNoTracking()
            .Where(a => a.ZoneId == zoneId)
            .OrderByDescending(a => a.CreatedAt)
            .Take(5)
            .Select(a => new RecentAlertDto
            {
                Id = a.Id,
                Type = a.Type,
                Severity = a.Severity,
                Status = a.Status,
                Message = a.Message,
                CreatedAt = a.CreatedAt
            })
            .ToListAsync();

        var trendDto = await _analytics.GetConsumptionChartAsync(caller, "zone", zoneId, range, null);

        return new ZoneAdminDashboardDto
        {
            ZoneId = zone.Id,
            ZoneName = zone.Name,
            AdminName = zone.Admin?.Name ?? "N/A",
            MeterHealth = new ZoneMeterHealthDto
            {
                TotalMeters = totalMeters,
                ActiveMeters = activeMeters,
                InactiveMeters = totalMeters - activeMeters
            },
            TotalCustomers = totalCustomers,
            TotalPowerConsumptionKwh = Math.Round(totalPowerKwh, 2),
            AverageConsumptionPerCustomerKwh = avgPerCustomer,
            Financials = new ZoneFinancialsDto
            {
                TotalBilledRevenue = financials?.TotalBilled ?? 0,
                TotalCollectedRevenue = collectedRevenue,
                PendingBillsCount = financials?.PendingCount ?? 0,
                PendingBillsAmount = financials?.PendingAmt ?? 0
            },
            AlertsSummary = new ZoneAlertsSummaryDto
            {
                TotalAlerts = alertCounts.Sum(a => a.Count),
                CriticalAlertsCount = alertCounts.FirstOrDefault(a => a.Severity == "Critical")?.Count ?? 0,
                WarningAlertsCount = alertCounts.FirstOrDefault(a => a.Severity == "Warning")?.Count ?? 0,
                InfoAlertsCount = alertCounts.FirstOrDefault(a => a.Severity == "Info")?.Count ?? 0,
                RecentAlerts = recentAlerts
            },
            ConsumptionTrend = trendDto
        };
    }

    /// <summary>Assembles organization-wide KPIs, zone performance, and critical alerts for Enterprise Admins.</summary>
    public async Task<EnterpriseDashboardDto> GetEnterpriseDashboardAsync()
    {
        var totalZones = await _context.Zones.CountAsync();
        var totalMeters = await _context.Meters.CountAsync();
        var totalCustomers = await _context.Users.CountAsync(u => u.Role == "end_user");

        var billSummary = await _context.Bills
            .GroupBy(b => 1)
            .Select(g => new
            {
                TotalConsumption = g.Sum(b => b.TotalUnits),
                TotalRevenue = g.Sum(b => b.Amount),
                PendingPayments = g.Where(b => b.Status != "Paid").Sum(b => b.Amount)
            })
            .FirstOrDefaultAsync();

        var criticalAlertCount = await _context.Alerts.CountAsync(a => a.Severity == "Critical");
        var zones = await _context.Zones.AsNoTracking().Select(z => new { z.Id, z.Name }).ToListAsync();

        var zoneMeters = await _context.Meters
            .GroupBy(m => m.ZoneId)
            .Select(g => new { ZoneId = g.Key, Count = g.Count() })
            .ToListAsync();

        var zoneCustomers = await _context.Users
            .Where(u => u.Role == "end_user" && u.ZoneId != null)
            .GroupBy(u => u.ZoneId!)
            .Select(g => new { ZoneId = g.Key, Count = g.Count() })
            .ToListAsync();

        var zoneConsumption = await _context.Bills
            .GroupBy(b => b.ZoneId)
            .Select(g => new
            {
                ZoneId = g.Key,
                Consumption = g.Sum(b => b.TotalUnits),
                Revenue = g.Sum(b => b.Amount),
                PendingAmt = g.Where(b => b.Status != "Paid").Sum(b => b.Amount)
            })
            .ToListAsync();

        var zoneWisePerformance = zones.Select(z => new ZonePerformanceDto
        {
            ZoneId = z.Id,
            ZoneName = z.Name,
            MetersCount = zoneMeters.FirstOrDefault(m => m.ZoneId == z.Id)?.Count ?? 0,
            CustomersCount = zoneCustomers.FirstOrDefault(c => c.ZoneId == z.Id)?.Count ?? 0,
            ConsumptionKwh = Math.Round(zoneConsumption.FirstOrDefault(c => c.ZoneId == z.Id)?.Consumption ?? 0, 2),
            RevenueInr = zoneConsumption.FirstOrDefault(c => c.ZoneId == z.Id)?.Revenue ?? 0,
            PendingAmountInr = zoneConsumption.FirstOrDefault(c => c.ZoneId == z.Id)?.PendingAmt ?? 0
        }).ToList();

        var recentCriticalAlerts = await _context.Alerts.AsNoTracking()
            .Include(a => a.Zone)
            .Where(a => a.Severity == "Critical")
            .OrderByDescending(a => a.CreatedAt)
            .Take(5)
            .Select(a => new EnterpriseCriticalAlertDto
            {
                Id = a.Id,
                ZoneId = a.ZoneId,
                ZoneName = a.Zone != null ? a.Zone.Name : a.ZoneName ?? "Unknown",
                MeterId = a.MeterId,
                Type = a.Type,
                Severity = a.Severity,
                Status = a.Status,
                Message = a.Message,
                CreatedAt = a.CreatedAt
            })
            .ToListAsync();

        return new EnterpriseDashboardDto
        {
            TotalZones = totalZones,
            TotalMeters = totalMeters,
            TotalCustomers = totalCustomers,
            TotalElectricityConsumptionKwh = Math.Round(billSummary?.TotalConsumption ?? 0, 2),
            TotalRevenueInr = billSummary?.TotalRevenue ?? 0,
            TotalPendingPaymentsInr = billSummary?.PendingPayments ?? 0,
            CriticalAlertsCount = criticalAlertCount,
            ZoneWisePerformance = zoneWisePerformance,
            RecentCriticalAlerts = recentCriticalAlerts
        };
    }

    /// <summary>Builds dynamic zone coordinate markers with customer counts, consumption totals, and critical alert counts.</summary>
    public async Task<object> GetEnterpriseMapAsync(ClaimsPrincipal caller)
    {
        var query = _context.Zones.AsNoTracking().AsQueryable();

        if (caller.IsZoneAdmin())
        {
            var myZoneId = caller.GetZoneId();
            query = query.Where(z => z.Id == myZoneId);
        }

        var zones = await query.ToListAsync();
        var result = new List<object>();

        foreach (var z in zones)
        {
            var customersCount = await _context.Users.CountAsync(u => u.ZoneId == z.Id && u.Role == "end_user");
            var monthlyConsumption = await _context.Bills.Where(b => b.ZoneId == z.Id).SumAsync(b => b.TotalUnits);
            var criticalAlerts = await _context.Alerts.CountAsync(a => a.ZoneId == z.Id && a.Severity == "Critical");

            result.Add(new
            {
                z.Id,
                z.Name,
                z.Location,
                z.Status,
                z.Latitude,
                z.Longitude,
                GoogleMapsUrl = (z.Latitude.HasValue && z.Longitude.HasValue)
                    ? $"https://www.google.com/maps?q={z.Latitude},{z.Longitude}"
                    : null,
                TotalMeters = z.TotalMeters,
                CustomersCount = customersCount,
                MonthlyConsumptionKwh = Math.Round(monthlyConsumption, 2),
                CriticalAlertsCount = criticalAlerts
            });
        }

        return result;
    }
}
