using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Exposes daily usage breakdowns associated with existing bills, scoped strictly by user/zone permissions.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class BillDaysController : ControllerBase
{
    private readonly IBillingQueryService _billing;

    public BillDaysController(IBillingQueryService billing)
    {
        _billing = billing;
    }

    /// <summary>
    /// Lists daily bill breakdown rows permitted for the caller, optionally filtered by parent billId.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<BillDayDto>>> GetBillDays([FromQuery] string? billId)
    {
        return Ok(await _billing.GetBillDaysAsync(User, billId));
    }

    /// <summary>
    /// Returns a specific daily breakdown entry after verifying the caller can access its parent bill.
    /// </summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<BillDayDto>> GetBillDay(string id)
    {
        return Ok(await _billing.GetBillDayByIdAsync(User, id));
    }

    /// <summary>
    /// Creates a bill-day record (Enterprise Admin maintenance only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPost]
    public async Task<ActionResult<BillDayDto>> CreateBillDay([FromBody] CreateBillDayRequest request)
    {
        var created = await _billing.CreateBillDayAsync(User, request);
        return CreatedAtAction(nameof(GetBillDay), new { id = created.Id }, created);
    }

    /// <summary>
    /// Updates an existing bill-day record (Enterprise Admin maintenance only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateBillDay(string id, [FromBody] CreateBillDayRequest request)
    {
        await _billing.UpdateBillDayAsync(User, id, request);
        return NoContent();
    }

    /// <summary>
    /// Deletes a bill-day record (Enterprise Admin maintenance only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteBillDay(string id)
    {
        await _billing.DeleteBillDayAsync(User, id);
        return NoContent();
    }
}
