using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>Allows bill owners to make simulated payments and view their payment history.</summary>
[ApiController]
[Route("api/bills/{billId}/payments")]
[Authorize]
public sealed class BillPaymentsController : ControllerBase
{
    private readonly IMockPaymentService _payments;

    public BillPaymentsController(IMockPaymentService payments)
    {
        _payments = payments;
    }

    /// <summary>Records a mock UPI, Card, or NetBanking payment attempt.</summary>
    [HttpPost("mock")]
    [ProducesResponseType(typeof(PaymentTransactionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PaymentTransactionResponse>> Pay(
        string billId,
        [FromBody] MockPaymentRequest request,
        CancellationToken cancellationToken)
    {
        var payment = await _payments.PayAsync(User, billId, request, cancellationToken);
        return CreatedAtAction(nameof(GetHistory), new { billId }, payment);
    }

    /// <summary>Returns payment attempts for a bill, visible only to its owner.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<PaymentTransactionResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<PaymentTransactionResponse>>> GetHistory(
        string billId,
        CancellationToken cancellationToken)
    {
        return Ok(await _payments.GetHistoryAsync(User, billId, cancellationToken));
    }
}
