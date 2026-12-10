using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>Generates calendar-month bills for meters within the caller's authorized zone scope.</summary>
[ApiController]
[Route("api/billing")]
[Authorize(Roles = "zone_admin,enterprise")]
public sealed class BillingController : ControllerBase
{
    private readonly IBillingGenerationService _billing;

    public BillingController(IBillingGenerationService billing)
    {
        _billing = billing;
    }

    /// <summary>Generates a fixed-tariff bill for one meter and month.</summary>
    [HttpPost("generate")]
    [ProducesResponseType(typeof(BillDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BillDto>> Generate(
        [FromBody] GenerateBillRequest request,
        CancellationToken cancellationToken)
    {
        var bill = await _billing.GenerateAsync(User, request, cancellationToken);
        return CreatedAtAction(nameof(BillsController.GetBill), "Bills", new { id = bill.Id }, bill);
    }
}
