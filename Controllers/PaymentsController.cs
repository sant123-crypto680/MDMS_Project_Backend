using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Read-only Phase 2 payment history endpoints scoped by user/zone ownership, plus Enterprise maintenance endpoints.
/// Payment gateway/settlement belongs to Phase 3.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class PaymentsController : ControllerBase
{
    private readonly IBillingQueryService _billing;

    public PaymentsController(IBillingQueryService billing)
    {
        _billing = billing;
    }

    /// <summary>
    /// Lists payment records permitted for the caller (End-user: own payments; Zone Admin: own zone; Enterprise: all).
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<PaymentDto>>> GetPayments(
        [FromQuery] string? userId,
        [FromQuery] string? billId,
        [FromQuery] string? status)
    {
        return Ok(await _billing.GetPaymentsAsync(User, userId, billId, status));
    }

    /// <summary>
    /// Retrieves a single payment DTO after verifying owner or zone scope.
    /// </summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<PaymentDto>> GetPayment(string id)
    {
        return Ok(await _billing.GetPaymentByIdAsync(User, id));
    }

    /// <summary>
    /// Creates a payment record (Enterprise maintenance only; live settlement is Phase 3).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPost]
    public async Task<ActionResult<PaymentDto>> CreatePayment([FromBody] CreatePaymentRequest request)
    {
        var created = await _billing.CreatePaymentAsync(User, request);
        return CreatedAtAction(nameof(GetPayment), new { id = created.Id }, created);
    }

    /// <summary>
    /// Updates a payment record (Enterprise maintenance only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdatePayment(string id, [FromBody] CreatePaymentRequest request)
    {
        await _billing.UpdatePaymentAsync(User, id, request);
        return NoContent();
    }

    /// <summary>
    /// Deletes a payment record (Enterprise maintenance only).
    /// </summary>
    [Authorize(Roles = "enterprise")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeletePayment(string id)
    {
        await _billing.DeletePaymentAsync(User, id);
        return NoContent();
    }
}
