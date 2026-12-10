using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Application.Billing;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Utils;
using Npgsql;

namespace MDMS_PRoject_Backend.Services;

public interface IBillingGenerationService
{
    Task<BillDto> GenerateAsync(ClaimsPrincipal caller, GenerateBillRequest request, CancellationToken cancellationToken);
}

public sealed class BillingGenerationService : IBillingGenerationService
{
    private const string PeriodUniqueIndex = "IX_Bills_MeterId_PeriodStart_PeriodEnd";
    private const string AlertPeriodUniqueIndex = "UX_Alerts_MeterId_PeriodStart_PeriodEnd";
    private readonly ApplicationDbContext _context;
    private readonly IConfiguration _configuration;
    private readonly IFixedTariffBillingCalculator _calculator;

    public BillingGenerationService(
        ApplicationDbContext context,
        IConfiguration configuration,
        IFixedTariffBillingCalculator calculator)
    {
        _context = context;
        _configuration = configuration;
        _calculator = calculator;
    }

    public async Task<BillDto> GenerateAsync(
        ClaimsPrincipal caller,
        GenerateBillRequest request,
        CancellationToken cancellationToken)
    {
        if (!DateOnly.TryParseExact(
                request.BillingMonth,
                "yyyy-MM",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var periodStart))
        {
            throw new BusinessRuleException("BillingMonth must use YYYY-MM format.");
        }

        var periodEnd = periodStart.AddMonths(1).AddDays(-1);
        var meter = await _context.Meters.AsNoTracking()
            .Where(m => m.Id == request.MeterId)
            .Select(m => new { m.Id, m.OwnerId, m.ZoneId })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException($"Meter '{request.MeterId}' not found.");

        if (!caller.CanAccessZone(meter.ZoneId))
            throw new ForbiddenException("You do not have permission to generate a bill for this meter.");

        var tariffRate = _configuration.GetValue<decimal?>("Billing:RatePerUnit");
        if (!tariffRate.HasValue || tariffRate.Value <= 0)
            throw new InvalidOperationException("Billing:RatePerUnit must be configured as a positive amount.");

        if (await _context.Bills.AnyAsync(
                b => b.MeterId == meter.Id &&
                     b.PeriodStart == periodStart &&
                     b.PeriodEnd == periodEnd,
                cancellationToken))
        {
            throw new ConflictException($"A bill already exists for meter '{meter.Id}' for {request.BillingMonth}.");
        }

        var periodStartUtc = DateTime.SpecifyKind(periodStart.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
        var periodEndExclusiveUtc = DateTime.SpecifyKind(
            periodStart.AddMonths(1).ToDateTime(TimeOnly.MinValue),
            DateTimeKind.Utc);

        var openingReading = await _context.MeterReadings.AsNoTracking()
            .Where(r => r.MeterId == meter.Id && r.Timestamp <= periodStartUtc)
            .OrderByDescending(r => r.Timestamp)
            .Select(r => (double?)r.Reading)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleException($"No meter reading exists on or before the start of {request.BillingMonth}.");

        var closingReading = await _context.MeterReadings.AsNoTracking()
            .Where(r => r.MeterId == meter.Id && r.Timestamp < periodEndExclusiveUtc)
            .OrderByDescending(r => r.Timestamp)
            .Select(r => (double?)r.Reading)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleException($"No meter reading exists during {request.BillingMonth}.");

        var calculation = _calculator.Calculate(openingReading, closingReading, tariffRate.Value);
        var highConsumptionThreshold = _configuration.GetValue<double?>("Alerts:HighConsumptionThreshold");
        if (!highConsumptionThreshold.HasValue ||
            !double.IsFinite(highConsumptionThreshold.Value) ||
            highConsumptionThreshold.Value <= 0)
            throw new InvalidOperationException("Alerts:HighConsumptionThreshold must be configured as a positive value.");

        var bill = new Bill
        {
            Id = $"BILL-{periodStart:yyyyMM}-{Guid.NewGuid():N}"[..22],
            UserId = meter.OwnerId,
            MeterId = meter.Id,
            ZoneId = meter.ZoneId,
            BillingMonth = request.BillingMonth,
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            GeneratedOn = DateTime.UtcNow,
            DueDate = periodEnd.AddDays(15).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            TariffRate = calculation.TariffRate,
            OpeningReading = calculation.OpeningReading,
            ClosingReading = calculation.ClosingReading,
            Consumption = calculation.Consumption,
            EnergyCharge = calculation.Amount,
            Amount = calculation.Amount,
            Status = "Unpaid"
        };

        Alert? highConsumptionAlert = null;
        if (calculation.Consumption > highConsumptionThreshold.Value &&
            !await _context.Alerts.AnyAsync(
                alert => alert.MeterId == meter.Id &&
                         alert.PeriodStart == periodStart &&
                         alert.PeriodEnd == periodEnd,
                cancellationToken))
        {
            highConsumptionAlert = new Alert
            {
                Id = $"ALT-{Guid.NewGuid():N}"[..16],
                ZoneId = meter.ZoneId,
                MeterId = meter.Id,
                CustomerId = meter.OwnerId,
                Type = "High consumption",
                Severity = "Warning",
                Status = "Pending",
                Message = $"Consumption for meter '{meter.Id}' was {calculation.Consumption} kWh, above the configured threshold of {highConsumptionThreshold.Value} kWh for {request.BillingMonth}.",
                Consumption = calculation.Consumption,
                Threshold = highConsumptionThreshold.Value,
                PeriodStart = periodStart,
                PeriodEnd = periodEnd,
                CreatedAt = DateTime.UtcNow
            };
            _context.Alerts.Add(highConsumptionAlert);
        }

        bill.BillDays = await BillDayBuilder.BuildAsync(_context, bill, cancellationToken);
        _context.Bills.Add(bill);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);

            var zoneAdmins = await _context.Users
                .AsNoTracking()
                .Where(u => u.Role == "zone_admin" && u.ZoneId == meter.ZoneId)
                .Select(u => u.Id)
                .ToListAsync(cancellationToken);

            foreach (var zoneAdminId in zoneAdmins)
            {
                _context.Notifications.Add(new Notification
                {
                    Id = $"NOTIF-{Guid.NewGuid():N}"[..22],
                    UserId = zoneAdminId,
                    Type = "bill_generated",
                    Title = "Monthly bill generated",
                    Message = $"A bill for meter {meter.Id} was generated for {request.BillingMonth}.",
                    IsRead = false,
                    CreatedAt = DateTime.UtcNow
                });
            }

            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: AlertPeriodUniqueIndex
            } && highConsumptionAlert is not null)
        {
            _context.Entry(highConsumptionAlert).State = EntityState.Detached;
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: PeriodUniqueIndex
            })
        {
            throw new ConflictException($"A bill already exists for meter '{meter.Id}' for {request.BillingMonth}.");
        }

        return new BillDto
        {
            Id = bill.Id,
            UserId = bill.UserId,
            MeterId = bill.MeterId,
            ZoneId = bill.ZoneId,
            BillingMonth = bill.BillingMonth,
            PeriodStart = bill.PeriodStart,
            PeriodEnd = bill.PeriodEnd,
            GeneratedOn = bill.GeneratedOn,
            DueDate = bill.DueDate,
            OpeningReading = bill.OpeningReading,
            ClosingReading = bill.ClosingReading,
            Consumption = bill.Consumption,
            TariffRate = bill.TariffRate,
            PreviousReading = bill.PreviousReading,
            CurrentReading = bill.CurrentReading,
            TotalUnits = bill.TotalUnits,
            EnergyCharge = bill.EnergyCharge,
            FixedCharge = bill.FixedCharge,
            TaxAmount = bill.TaxAmount,
            Amount = bill.Amount,
            Status = bill.Status,
            PaidOn = bill.PaidOn
        };
    }
}
