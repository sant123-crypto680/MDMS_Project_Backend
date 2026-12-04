using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.Common;
using MDMS_PRoject_Backend.Utils;
using QuestPDF.Fluent;
using QuestPDF.Helpers;

namespace MDMS_PRoject_Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class BillsController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public BillsController(ApplicationDbContext context)
    {
        _context = context;
    }

    // GET /api/Bills?userId=&meterId=&zoneId=&billingMonth=&status=&search=&minAmount=&maxAmount=&dueFrom=&dueTo=&sortBy=date_desc&page=1&pageSize=10
    [HttpGet]
    public async Task<IActionResult> GetBills(
        [FromQuery] string? userId,
        [FromQuery] string? meterId,
        [FromQuery] string? zoneId,
        [FromQuery] string? billingMonth,
        [FromQuery] string? status,
        [FromQuery] string? search,
        [FromQuery] decimal? minAmount,
        [FromQuery] decimal? maxAmount,
        [FromQuery] DateTime? dueFrom,
        [FromQuery] DateTime? dueTo,
        [FromQuery] string? sortBy = "date_desc",
        [FromQuery] int? page = null,
        [FromQuery] int pageSize = 10)
    {
        var query = _context.Bills
            .Include(b => b.User)
            .Include(b => b.Meter)
            .Include(b => b.Zone)
            .AsQueryable();

        if (User.IsEndUser())
        {
            userId = User.GetUserId();
        }
        else if (User.IsZoneAdmin())
        {
            zoneId = User.GetZoneId();
        }

        if (!string.IsNullOrEmpty(userId))        query = query.Where(b => b.UserId == userId);
        if (!string.IsNullOrEmpty(meterId))       query = query.Where(b => b.MeterId == meterId);
        if (!string.IsNullOrEmpty(zoneId))        query = query.Where(b => b.ZoneId == zoneId);
        if (!string.IsNullOrEmpty(billingMonth))  query = query.Where(b => b.BillingMonth == billingMonth);
        if (!string.IsNullOrEmpty(status))        query = query.Where(b => b.Status.ToLower() == status.ToLower());
        if (minAmount.HasValue)                   query = query.Where(b => b.Amount >= minAmount.Value);
        if (maxAmount.HasValue)                   query = query.Where(b => b.Amount <= maxAmount.Value);
        if (dueFrom.HasValue)                     query = query.Where(b => b.DueDate >= dueFrom.Value);
        if (dueTo.HasValue)                       query = query.Where(b => b.DueDate <= dueTo.Value);
        if (!string.IsNullOrEmpty(search))
        {
            var s = search.ToLower();
            query = query.Where(b =>
                b.Id.ToLower().Contains(s) ||
                b.MeterId.ToLower().Contains(s) ||
                (b.User != null && b.User.Name.ToLower().Contains(s)));
        }

        // ── Allow-listed Sorting ──
        query = sortBy switch
        {
            "date_asc"    => query.OrderBy(b => b.BillingMonth),
            "amount_desc" => query.OrderByDescending(b => b.Amount),
            "amount_asc"  => query.OrderBy(b => b.Amount),
            "due_asc"     => query.OrderBy(b => b.DueDate),
            "due_desc"    => query.OrderByDescending(b => b.DueDate),
            _             => query.OrderByDescending(b => b.BillingMonth)
        };

        if (page.HasValue)
            return Ok(await query.ToPagedResultAsync(page.Value, pageSize));

        return Ok(await query.ToListAsync());
    }

    // GET /api/Bills/user-summary/{userId}  — quick overview for end-user dashboard cards
    [HttpGet("user-summary/{userId}")]
    public async Task<IActionResult> GetUserBillSummary(string userId)
    {
        if (User.IsEndUser() && User.GetUserId() != userId)
            return Forbid();

        if (User.IsZoneAdmin())
        {
            var targetUser = await _context.Users.FindAsync(userId);
            if (targetUser == null)
                return NotFound(new { message = $"User '{userId}' not found." });
            if (targetUser.ZoneId != User.GetZoneId())
                return Forbid();
        }

        var latestBill = await _context.Bills
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.BillingMonth)
            .FirstOrDefaultAsync();

        if (latestBill == null)
            return NotFound(new { message = $"No bills found for user '{userId}'." });

        var primaryMeter = await _context.Meters
            .Where(m => m.OwnerId == userId && m.IsPrimary)
            .FirstOrDefaultAsync()
            ?? await _context.Meters.Where(m => m.OwnerId == userId).FirstOrDefaultAsync();

        var outstandingBalance = await _context.Bills
            .Where(b => b.UserId == userId && b.Status != "Paid")
            .SumAsync(b => b.Amount);

        var lastPayment = await _context.Payments
            .Where(p => p.UserId == userId && p.Status == "Success")
            .OrderByDescending(p => p.PaidOn)
            .FirstOrDefaultAsync();

        return Ok(new
        {
            UserId                 = userId,
            PrimaryMeterId         = primaryMeter?.Id,
            CurrentConsumptionKwh  = latestBill.TotalUnits,
            ThisMonthBillAmount    = latestBill.Amount,
            DueDate                = latestBill.DueDate,
            BillStatus             = latestBill.Status,
            OutstandingBalance     = outstandingBalance,
            LastPaymentAmount      = lastPayment?.AmountPaid,
            LastPaymentDate        = lastPayment?.PaidOn
        });
    }

    // PHASE 2: GET /api/Bills/{id}/pdf - Generates a downloadable PDF invoice for a bill
    [HttpGet("{id}/pdf")]
    public async Task<IActionResult> DownloadBillPdf(string id)
    {
        var bill = await _context.Bills
            .Include(b => b.User)
            .Include(b => b.Meter)
            .Include(b => b.Zone)
            .FirstOrDefaultAsync(b => b.Id == id);

        if (bill == null) return NotFound();

        // Enforce ownership/zone scope so users cannot download another customer's bill PDF
        if (User.IsInRole("end_user") && bill.UserId != User.FindFirstValue(ClaimTypes.NameIdentifier))
            return Forbid();
        if (User.IsInRole("zone_admin") && bill.ZoneId != User.FindFirstValue("ZoneId"))
            return Forbid();

        var pdfBytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(30);
                page.Header().Text($"MDMS Electricity Bill - {bill.Id}").FontSize(18).Bold();
                page.Content().PaddingVertical(15).Column(col =>
                {
                    col.Spacing(6);
                    col.Item().Text($"Customer: {bill.User?.Name ?? bill.UserId}");
                    col.Item().Text($"Zone: {bill.Zone?.Name ?? bill.ZoneId}");
                    col.Item().Text($"Meter ID: {bill.MeterId}");
                    col.Item().Text($"Billing Month: {bill.BillingMonth}");
                    col.Item().Text($"Due Date: {bill.DueDate:yyyy-MM-dd}");
                    col.Item().Text($"Units Consumed: {bill.TotalUnits} kWh");
                    col.Item().Text($"Energy Charge: INR {bill.EnergyCharge}");
                    col.Item().Text($"Fixed Charge: INR {bill.FixedCharge}");
                    col.Item().Text($"Tax: INR {bill.TaxAmount}");
                    col.Item().Text($"Total Amount: INR {bill.Amount}").Bold().FontSize(14);
                    col.Item().Text($"Status: {bill.Status}");
                });
                page.Footer().AlignCenter().Text($"Generated on {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC");
            });
        }).GeneratePdf();

        return File(pdfBytes, "application/pdf", $"{bill.Id}.pdf");
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<Bill>> GetBill(string id)
    {
        var bill = await _context.Bills
            .Include(b => b.User)
            .Include(b => b.Meter)
            .Include(b => b.Zone)
            .Include(b => b.BillDays)
            .Include(b => b.Payments)
            .FirstOrDefaultAsync(b => b.Id == id);

        if (bill == null) return NotFound();
        if (!User.CanAccessUser(bill.UserId, bill.ZoneId))
            return Forbid();

        return bill;
    }

    [Authorize(Roles = "enterprise")] // Bills are read-only in Phase 2
    [HttpPost]
    public async Task<ActionResult<Bill>> CreateBill(Bill bill)
    {
        _context.Bills.Add(bill);
        await _context.SaveChangesAsync();
        return CreatedAtAction(nameof(GetBill), new { id = bill.Id }, bill);
    }

    [Authorize(Roles = "enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateBill(string id, Bill bill)
    {
        if (id != bill.Id) return BadRequest("ID mismatch");

        _context.Entry(bill).State = EntityState.Modified;
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            if (!_context.Bills.Any(e => e.Id == id)) return NotFound();
            throw;
        }

        return NoContent();
    }

    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteBill(string id)
    {
        var bill = await _context.Bills.FindAsync(id);
        if (bill == null) return NotFound();

        _context.Bills.Remove(bill);
        await _context.SaveChangesAsync();
        return NoContent();
    }
}
