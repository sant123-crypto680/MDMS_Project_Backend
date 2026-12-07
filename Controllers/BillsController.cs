using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Read-only Phase 2 bill lookup and PDF invoice download endpoints, plus Enterprise maintenance routes.
/// Automatic tariff calculation belongs to Phase 3.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class BillsController : ControllerBase
{
    private readonly IBillingQueryService _billing;
    private readonly IReportPdfService _reports;

    public BillsController(IBillingQueryService billing, IReportPdfService reports)
    {
        _billing = billing;
        _reports = reports;
    }

    /// <summary>
    /// Searches, filters, sorts, and paginates bills on the server within the caller's role/zone/customer scope.
    /// </summary>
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
        return Ok(await _billing.GetBillsAsync(User, userId, meterId, zoneId, billingMonth, status, search, minAmount, maxAmount, dueFrom, dueTo, sortBy, page, pageSize));
    }

    /// <summary>
    /// Returns latest bill, outstanding balance, and last payment summary for the specified user within caller permissions.
    /// </summary>
    [HttpGet("user-summary/{userId}")]
    public async Task<IActionResult> GetUserBillSummary(string userId)
    {
        return Ok(await _billing.GetUserBillSummaryAsync(User, userId));
    }

    /// <summary>
    /// Generates and streams a downloadable PDF invoice for an existing bill including its stored daily breakdown.
    /// </summary>
    [HttpGet("{id}/pdf")]
    public async Task<IActionResult> DownloadBillPdf(string id)
    {
        var (pdfBytes, fileName) = await _reports.GenerateBillPdfAsync(User, id);
        return File(pdfBytes, "application/pdf", fileName);
    }

    /// <summary>
    /// Returns detailed bill DTO including stored daily breakdown and payment history within permitted scope.
    /// </summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<BillDto>> GetBill(string id)
    {
        return Ok(await _billing.GetBillByIdAsync(User, id));
    }

    /// <summary>
    /// Creates a bill record (Enterprise Admin maintenance only; live bill generation is Phase 3).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPost]
    public async Task<ActionResult<BillDto>> CreateBill([FromBody] CreateBillRequest request)
    {
        var created = await _billing.CreateBillAsync(User, request);
        return CreatedAtAction(nameof(GetBill), new { id = created.Id }, created);
    }

    /// <summary>
    /// Updates an existing bill record (Enterprise Admin maintenance only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateBill(string id, [FromBody] UpdateBillRequest request)
    {
        await _billing.UpdateBillAsync(User, id, request);
        return NoContent();
    }

    /// <summary>
    /// Deletes a bill record (Enterprise Admin maintenance only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteBill(string id)
    {
        await _billing.DeleteBillAsync(User, id);
        return NoContent();
    }
}
