using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// CSV bulk import endpoints supporting validation preview, downloadable error CSVs, and transactional commits.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "zone_admin,enterprise")]
public class ImportsController : ControllerBase
{
    private readonly IDataTransferService _transfer;

    public ImportsController(IDataTransferService transfer)
    {
        _transfer = transfer;
    }

    /// <summary>
    /// Validates/previews or transactionally imports customers in the Zone Admin's assigned zone and sends onboarding emails.
    /// </summary>
    // POST /api/Imports/customers?preview=true&importValidOnly=true
    [Authorize(Roles = "zone_admin")]
    [HttpPost("customers")]
    public async Task<IActionResult> ImportCustomers(
        IFormFile file,
        [FromQuery] bool preview = true,
        [FromQuery] bool importValidOnly = true)
    {
        return Ok(await _transfer.ImportCustomersCsvAsync(User, file, preview, importValidOnly));
    }

    /// <summary>
    /// Validates/previews or transactionally imports meters within zone scope, checking owner-zone match and duplicate meter IDs.
    /// </summary>
    // POST /api/Imports/meters?preview=true&importValidOnly=true
    [HttpPost("meters")]
    public async Task<IActionResult> ImportMeters(
        IFormFile file,
        [FromQuery] bool preview = true,
        [FromQuery] bool importValidOnly = true)
    {
        return Ok(await _transfer.ImportMetersCsvAsync(User, file, preview, importValidOnly));
    }
}
