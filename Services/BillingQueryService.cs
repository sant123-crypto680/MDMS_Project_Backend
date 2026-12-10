using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Utils;

namespace MDMS_PRoject_Backend.Services;

public interface IBillingQueryService
{
    Task<object> GetBillsAsync(ClaimsPrincipal caller, string? userId, string? meterId, string? zoneId, string? billingMonth, string? status, string? search, decimal? minAmount, decimal? maxAmount, DateTime? dueFrom, DateTime? dueTo, string? sortBy, int? page, int pageSize);
    Task<object> GetUserBillSummaryAsync(ClaimsPrincipal caller, string userId);
    Task<BillDto> GetBillByIdAsync(ClaimsPrincipal caller, string id);
    Task<BillDto> CreateBillAsync(ClaimsPrincipal caller, CreateBillRequest request);
    Task UpdateBillAsync(ClaimsPrincipal caller, string id, UpdateBillRequest request);
    Task DeleteBillAsync(ClaimsPrincipal caller, string id);

    Task<List<BillDayDto>> GetBillDaysAsync(ClaimsPrincipal caller, string? billId);
    Task<BillDayDto> GetBillDayByIdAsync(ClaimsPrincipal caller, string id);
    Task<BillDayDto> CreateBillDayAsync(ClaimsPrincipal caller, CreateBillDayRequest request);
    Task UpdateBillDayAsync(ClaimsPrincipal caller, string id, CreateBillDayRequest request);
    Task DeleteBillDayAsync(ClaimsPrincipal caller, string id);

    Task<List<PaymentDto>> GetPaymentsAsync(ClaimsPrincipal caller, string? userId, string? billId, string? status);
    Task<PaymentDto> GetPaymentByIdAsync(ClaimsPrincipal caller, string id);
    Task<PaymentDto> CreatePaymentAsync(ClaimsPrincipal caller, CreatePaymentRequest request);
    Task UpdatePaymentAsync(ClaimsPrincipal caller, string id, CreatePaymentRequest request);
    Task DeletePaymentAsync(ClaimsPrincipal caller, string id);
}

public class BillingQueryService : IBillingQueryService
{
    private readonly ApplicationDbContext _context;
    private readonly AuditService _audit;

    public BillingQueryService(ApplicationDbContext context, AuditService audit)
    {
        _context = context;
        _audit = audit;
    }

    /// <summary>Queries bills with user/zone isolation, search, range filters, allow-listed sort, and paging.</summary>
    public async Task<object> GetBillsAsync(
        ClaimsPrincipal caller,
        string? userId,
        string? meterId,
        string? zoneId,
        string? billingMonth,
        string? status,
        string? search,
        decimal? minAmount,
        decimal? maxAmount,
        DateTime? dueFrom,
        DateTime? dueTo,
        string? sortBy,
        int? page,
        int pageSize)
    {
        var query = _context.Bills.AsNoTracking()
            .Include(b => b.User)
            .Include(b => b.Zone)
            .AsQueryable();

        if (caller.IsEndUser())
            userId = caller.GetUserId();
        else if (caller.IsZoneAdmin())
            zoneId = caller.GetZoneId();

        if (!string.IsNullOrEmpty(userId))       query = query.Where(b => b.UserId == userId);
        if (!string.IsNullOrEmpty(meterId))      query = query.Where(b => b.MeterId == meterId);
        if (!string.IsNullOrEmpty(zoneId))       query = query.Where(b => b.ZoneId == zoneId);
        if (!string.IsNullOrEmpty(billingMonth)) query = query.Where(b => b.BillingMonth == billingMonth);
        if (!string.IsNullOrEmpty(status))       query = query.Where(b => b.Status.ToLower() == status.ToLower());
        if (minAmount.HasValue)                  query = query.Where(b => b.Amount >= minAmount.Value);
        if (maxAmount.HasValue)                  query = query.Where(b => b.Amount <= maxAmount.Value);
        if (dueFrom.HasValue)                    query = query.Where(b => b.DueDate >= dueFrom.Value);
        if (dueTo.HasValue)                      query = query.Where(b => b.DueDate <= dueTo.Value);
        if (!string.IsNullOrEmpty(search))
        {
            var s = search.ToLower();
            query = query.Where(b =>
                b.Id.ToLower().Contains(s) ||
                b.MeterId.ToLower().Contains(s) ||
                (b.User != null && b.User.Name.ToLower().Contains(s)));
        }

        query = sortBy switch
        {
            "date_asc"      => query.OrderBy(b => b.BillingMonth),
            "amount_desc"   => query.OrderByDescending(b => b.Amount),
            "amount_asc"    => query.OrderBy(b => b.Amount),
            "due_asc"       => query.OrderBy(b => b.DueDate),
            "due_desc"      => query.OrderByDescending(b => b.DueDate),
            "customer_asc"  => query.OrderBy(b => b.User != null ? b.User.Name : b.UserId),
            "customer_desc" => query.OrderByDescending(b => b.User != null ? b.User.Name : b.UserId),
            _               => query.OrderByDescending(b => b.BillingMonth)
        };

        var dtoQuery = query.Select(b => new BillDto
        {
            Id = b.Id,
            UserId = b.UserId,
            UserName = b.User != null ? b.User.Name : null,
            MeterId = b.MeterId,
            ZoneId = b.ZoneId,
            ZoneName = b.Zone != null ? b.Zone.Name : null,
            BillingMonth = b.BillingMonth,
            PeriodStart = b.PeriodStart,
            PeriodEnd = b.PeriodEnd,
            GeneratedOn = b.GeneratedOn,
            DueDate = b.DueDate,
            OpeningReading = b.PreviousReading,
            ClosingReading = b.CurrentReading,
            Consumption = b.TotalUnits,
            TariffRate = b.TariffRate,
            PreviousReading = b.PreviousReading,
            CurrentReading = b.CurrentReading,
            TotalUnits = b.TotalUnits,
            EnergyCharge = b.EnergyCharge,
            FixedCharge = b.FixedCharge,
            TaxAmount = b.TaxAmount,
            Amount = b.Amount,
            Status = b.Status,
            PaidOn = b.PaidOn
        });

        if (page.HasValue)
            return await dtoQuery.ToPagedResultAsync(page.Value, pageSize);

        return await dtoQuery.ToListAsync();
    }

    /// <summary>Summarizes a user's latest bill, primary meter, outstanding balance, and last successful payment.</summary>
    public async Task<object> GetUserBillSummaryAsync(ClaimsPrincipal caller, string userId)
    {
        if (caller.IsEndUser() && caller.GetUserId() != userId)
            throw new ForbiddenException("You can only view your own bill summary.");

        var targetUser = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId)
            ?? throw new NotFoundException($"User '{userId}' not found.");

        if (!caller.CanAccessUser(targetUser.Id, targetUser.ZoneId))
            throw new ForbiddenException("You do not have permission to view this user's bill summary.");

        var latestBill = await _context.Bills.AsNoTracking()
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.BillingMonth)
            .FirstOrDefaultAsync()
            ?? throw new NotFoundException($"No bills found for user '{userId}'.");

        var primaryMeter = await _context.Meters.AsNoTracking()
            .Where(m => m.OwnerId == userId && m.IsPrimary)
            .FirstOrDefaultAsync()
            ?? await _context.Meters.AsNoTracking().Where(m => m.OwnerId == userId).FirstOrDefaultAsync();

        var outstandingBalance = await _context.Bills
            .Where(b => b.UserId == userId && b.Status != "Paid")
            .SumAsync(b => b.Amount);

        var lastPayment = await _context.Payments.AsNoTracking()
            .Where(p => p.UserId == userId && p.Status == "Success")
            .OrderByDescending(p => p.PaidOn)
            .FirstOrDefaultAsync();

        return new
        {
            UserId = userId,
            PrimaryMeterId = primaryMeter?.Id,
            CurrentConsumptionKwh = latestBill.TotalUnits,
            ThisMonthBillAmount = latestBill.Amount,
            DueDate = latestBill.DueDate,
            BillStatus = latestBill.Status,
            OutstandingBalance = outstandingBalance,
            LastPaymentAmount = lastPayment?.AmountPaid,
            LastPaymentDate = lastPayment?.PaidOn
        };
    }

    /// <summary>Returns a full bill DTO including daily breakdown and payment records after ownership check.</summary>
    public async Task<BillDto> GetBillByIdAsync(ClaimsPrincipal caller, string id)
    {
        var bill = await _context.Bills.AsNoTracking()
            .Include(b => b.User)
            .Include(b => b.Zone)
            .Include(b => b.BillDays)
            .Include(b => b.Payments)
                .ThenInclude(p => p.User)
            .FirstOrDefaultAsync(b => b.Id == id)
            ?? throw new NotFoundException($"Bill '{id}' not found.");

        if (!caller.CanAccessUser(bill.UserId, bill.ZoneId))
            throw new ForbiddenException("You do not have permission to view this bill.");

        return bill.ToDto(includeChildren: true);
    }

    /// <summary>Creates a bill record (Enterprise maintenance only) and records an audit entry.</summary>
    public async Task<BillDto> CreateBillAsync(ClaimsPrincipal caller, CreateBillRequest request)
    {
        var id = string.IsNullOrWhiteSpace(request.Id) ? $"BILL-{Guid.NewGuid().ToString("N")[..8].ToUpper()}" : request.Id.Trim();
        if (await _context.Bills.AnyAsync(b => b.Id == id))
            throw new ConflictException($"Bill '{id}' already exists.");
        var (periodStart, periodEnd) = ParseBillingPeriod(request.BillingMonth);
        if (await _context.Bills.AnyAsync(b =>
                b.MeterId == request.MeterId &&
                b.PeriodStart == periodStart &&
                b.PeriodEnd == periodEnd))
            throw new ConflictException($"A bill already exists for meter '{request.MeterId}' for {request.BillingMonth}.");

        var bill = new Bill
        {
            Id = id,
            UserId = request.UserId,
            MeterId = request.MeterId,
            ZoneId = request.ZoneId,
            BillingMonth = request.BillingMonth,
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            GeneratedOn = DateTime.UtcNow,
            DueDate = request.DueDate,
            TariffRate = request.TotalUnits > 0 ? request.EnergyCharge / (decimal)request.TotalUnits : 0,
            PreviousReading = request.PreviousReading,
            CurrentReading = request.CurrentReading,
            TotalUnits = request.TotalUnits,
            EnergyCharge = request.EnergyCharge,
            FixedCharge = request.FixedCharge,
            TaxAmount = request.TaxAmount,
            Amount = request.Amount,
            Status = request.Status,
            PaidOn = request.PaidOn
        };

        _context.Bills.Add(bill);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Created bill", $"Bill {bill.Id}");
        return bill.ToDto();
    }

    /// <summary>Updates a bill record (Enterprise maintenance only) and logs to audit trail.</summary>
    public async Task UpdateBillAsync(ClaimsPrincipal caller, string id, UpdateBillRequest request)
    {
        if (!string.IsNullOrEmpty(request.Id) && id != request.Id)
            throw new BusinessRuleException("ID mismatch.");

        var bill = await _context.Bills.FindAsync(id)
            ?? throw new NotFoundException($"Bill '{id}' not found.");

        bill.UserId = request.UserId;
        bill.MeterId = request.MeterId;
        bill.ZoneId = request.ZoneId;
        bill.BillingMonth = request.BillingMonth;
        var (periodStart, periodEnd) = ParseBillingPeriod(request.BillingMonth);
        if (await _context.Bills.AnyAsync(b =>
                b.Id != bill.Id &&
                b.MeterId == request.MeterId &&
                b.PeriodStart == periodStart &&
                b.PeriodEnd == periodEnd))
            throw new ConflictException($"A bill already exists for meter '{request.MeterId}' for {request.BillingMonth}.");
        bill.PeriodStart = periodStart;
        bill.PeriodEnd = periodEnd;
        bill.DueDate = request.DueDate;
        bill.TariffRate = request.TotalUnits > 0 ? request.EnergyCharge / (decimal)request.TotalUnits : 0;
        bill.PreviousReading = request.PreviousReading;
        bill.CurrentReading = request.CurrentReading;
        bill.TotalUnits = request.TotalUnits;
        bill.EnergyCharge = request.EnergyCharge;
        bill.FixedCharge = request.FixedCharge;
        bill.TaxAmount = request.TaxAmount;
        bill.Amount = request.Amount;
        bill.Status = request.Status;
        bill.PaidOn = request.PaidOn;

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated bill", $"Bill {bill.Id}");
    }

    /// <summary>Deletes a bill record (Enterprise maintenance only) and writes an audit entry.</summary>
    public async Task DeleteBillAsync(ClaimsPrincipal caller, string id)
    {
        var bill = await _context.Bills.FindAsync(id)
            ?? throw new NotFoundException($"Bill '{id}' not found.");

        _context.Bills.Remove(bill);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Deleted bill", $"Bill {bill.Id}");
    }

    /// <summary>Lists daily usage breakdowns filtered by caller ownership/zone scope.</summary>
    public async Task<List<BillDayDto>> GetBillDaysAsync(ClaimsPrincipal caller, string? billId)
    {
        if (!string.IsNullOrEmpty(billId))
        {
            var bill = await _context.Bills.AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == billId);
            if (bill is null)
                throw new NotFoundException($"Bill '{billId}' not found.");
            if (!caller.CanAccessUser(bill.UserId, bill.ZoneId))
                throw new ForbiddenException("You do not have permission to view this bill.");

            var storedDays = await _context.BillDays.AsNoTracking()
                .Where(day => day.BillId == billId)
                .OrderBy(day => day.Date)
                .ToListAsync();
            if (storedDays.Count > 0)
                return storedDays.Select(day => day.ToDto()).ToList();

            var rebuiltDays = await BillDayBuilder.BuildAsync(_context, bill);
            return rebuiltDays.Select(day => day.ToDto()).ToList();
        }

        var query = _context.BillDays.AsNoTracking().Include(d => d.Bill).AsQueryable();

        if (caller.IsEndUser())
        {
            var myUserId = caller.GetUserId();
            query = query.Where(d => d.Bill != null && d.Bill.UserId == myUserId);
        }
        else if (caller.IsZoneAdmin())
        {
            var myZoneId = caller.GetZoneId();
            query = query.Where(d => d.Bill != null && d.Bill.ZoneId == myZoneId);
        }

        if (!string.IsNullOrEmpty(billId))
            query = query.Where(d => d.BillId == billId);

        return await query.OrderBy(d => d.Date).Select(d => d.ToDto()).ToListAsync();
    }

    /// <summary>Returns a single BillDay DTO after validating parent bill access.</summary>
    public async Task<BillDayDto> GetBillDayByIdAsync(ClaimsPrincipal caller, string id)
    {
        var day = await _context.BillDays.AsNoTracking().Include(d => d.Bill).FirstOrDefaultAsync(d => d.Id == id)
            ?? throw new NotFoundException($"BillDay '{id}' not found.");

        if (day.Bill != null && !caller.CanAccessUser(day.Bill.UserId, day.Bill.ZoneId))
            throw new ForbiddenException("You do not have permission to view this bill day record.");

        return day.ToDto();
    }

    /// <summary>Creates a BillDay row (Enterprise maintenance only).</summary>
    public async Task<BillDayDto> CreateBillDayAsync(ClaimsPrincipal caller, CreateBillDayRequest request)
    {
        var billDay = new BillDay
        {
            Id = string.IsNullOrWhiteSpace(request.Id) ? $"BDY-{Guid.NewGuid().ToString("N")[..6].ToUpper()}" : request.Id.Trim(),
            BillId = request.BillId,
            Date = request.Date,
            Reading = request.Reading,
            Consumption = request.Consumption,
            Cost = request.Cost
        };
        _context.BillDays.Add(billDay);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Created bill day", $"BillDay {billDay.Id}");
        return billDay.ToDto();
    }

    /// <summary>Updates a BillDay row (Enterprise maintenance only).</summary>
    public async Task UpdateBillDayAsync(ClaimsPrincipal caller, string id, CreateBillDayRequest request)
    {
        if (!string.IsNullOrEmpty(request.Id) && id != request.Id)
            throw new BusinessRuleException("ID mismatch.");

        var billDay = await _context.BillDays.FindAsync(id)
            ?? throw new NotFoundException($"BillDay '{id}' not found.");

        billDay.BillId = request.BillId;
        billDay.Date = request.Date;
        billDay.Reading = request.Reading;
        billDay.Consumption = request.Consumption;
        billDay.Cost = request.Cost;

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated bill day", $"BillDay {billDay.Id}");
    }

    /// <summary>Deletes a BillDay row (Enterprise maintenance only).</summary>
    public async Task DeleteBillDayAsync(ClaimsPrincipal caller, string id)
    {
        var billDay = await _context.BillDays.FindAsync(id)
            ?? throw new NotFoundException($"BillDay '{id}' not found.");

        _context.BillDays.Remove(billDay);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Deleted bill day", $"BillDay {billDay.Id}");
    }

    /// <summary>Lists payment records strictly within caller user/zone/enterprise permissions.</summary>
    public async Task<List<PaymentDto>> GetPaymentsAsync(ClaimsPrincipal caller, string? userId, string? billId, string? status)
    {
        var query = _context.Payments.AsNoTracking()
            .Include(p => p.Bill)
            .Include(p => p.User)
            .AsQueryable();

        if (caller.IsEndUser())
            userId = caller.GetUserId();
        else if (caller.IsZoneAdmin())
        {
            var myZoneId = caller.GetZoneId();
            query = query.Where(p => p.Bill != null && p.Bill.ZoneId == myZoneId);
        }

        if (!string.IsNullOrEmpty(userId)) query = query.Where(p => p.UserId == userId);
        if (!string.IsNullOrEmpty(billId)) query = query.Where(p => p.BillId == billId);
        if (!string.IsNullOrEmpty(status)) query = query.Where(p => p.Status.ToLower() == status.ToLower());

        return await query.OrderByDescending(p => p.PaidOn).Select(p => p.ToDto()).ToListAsync();
    }

    /// <summary>Returns a payment DTO after checking owner/zone access.</summary>
    public async Task<PaymentDto> GetPaymentByIdAsync(ClaimsPrincipal caller, string id)
    {
        var payment = await _context.Payments.AsNoTracking()
            .Include(p => p.Bill)
            .Include(p => p.User)
            .FirstOrDefaultAsync(p => p.Id == id)
            ?? throw new NotFoundException($"Payment '{id}' not found.");

        var zoneId = payment.Bill?.ZoneId ?? payment.User?.ZoneId;
        if (!caller.CanAccessUser(payment.UserId, zoneId))
            throw new ForbiddenException("You do not have permission to view this payment.");

        return payment.ToDto();
    }

    /// <summary>Creates a payment record (Enterprise maintenance only) and records an audit entry.</summary>
    public async Task<PaymentDto> CreatePaymentAsync(ClaimsPrincipal caller, CreatePaymentRequest request)
    {
        var payment = new Payment
        {
            Id = string.IsNullOrWhiteSpace(request.Id) ? $"PAY-{Guid.NewGuid().ToString("N")[..6].ToUpper()}" : request.Id.Trim(),
            BillId = request.BillId,
            UserId = request.UserId,
            AmountPaid = request.AmountPaid,
            Method = request.Method,
            TransactionRef = request.TransactionRef,
            Status = request.Status,
            PaidOn = request.PaidOn ?? DateTime.UtcNow
        };
        _context.Payments.Add(payment);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Created payment", $"Payment {payment.Id}");
        return payment.ToDto();
    }

    /// <summary>Updates a payment record (Enterprise maintenance only) and writes an audit entry.</summary>
    public async Task UpdatePaymentAsync(ClaimsPrincipal caller, string id, CreatePaymentRequest request)
    {
        if (!string.IsNullOrEmpty(request.Id) && id != request.Id)
            throw new BusinessRuleException("ID mismatch.");

        var payment = await _context.Payments.FindAsync(id)
            ?? throw new NotFoundException($"Payment '{id}' not found.");

        payment.BillId = request.BillId;
        payment.UserId = request.UserId;
        payment.AmountPaid = request.AmountPaid;
        payment.Method = request.Method;
        payment.TransactionRef = request.TransactionRef;
        payment.Status = request.Status;
        if (request.PaidOn.HasValue) payment.PaidOn = request.PaidOn.Value;

        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Updated payment", $"Payment {payment.Id}");
    }

    /// <summary>Deletes a payment record (Enterprise maintenance only) and records an audit entry.</summary>
    public async Task DeletePaymentAsync(ClaimsPrincipal caller, string id)
    {
        var payment = await _context.Payments.FindAsync(id)
            ?? throw new NotFoundException($"Payment '{id}' not found.");

        _context.Payments.Remove(payment);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Deleted payment", $"Payment {payment.Id}");
    }

    private static (DateOnly PeriodStart, DateOnly PeriodEnd) ParseBillingPeriod(string billingMonth)
    {
        if (!DateOnly.TryParseExact(
                billingMonth,
                "yyyy-MM",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var periodStart))
            throw new BusinessRuleException("BillingMonth must use YYYY-MM format.");

        return (periodStart, periodStart.AddMonths(1).AddDays(-1));
    }
}
