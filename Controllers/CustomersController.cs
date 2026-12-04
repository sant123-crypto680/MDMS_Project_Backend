using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.Common;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Dedicated Customers endpoint (/api/Customers) backed by IUserManagementService.
/// Zone Admins create/manage customers in their own zone; Enterprise views/edits/updates status only.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "zone_admin,enterprise")]
public class CustomersController : ControllerBase
{
    private readonly IUserManagementService _users;

    public CustomersController(IUserManagementService users)
    {
        _users = users;
    }

    [HttpGet]
    public async Task<IActionResult> GetCustomers(
        [FromQuery] string? zoneId,
        [FromQuery] string? status,
        [FromQuery] string? search,
        [FromQuery] string? sortBy = "name_asc",
        [FromQuery] int? page = null,
        [FromQuery] int pageSize = 10)
    {
        var result = await _users.GetUsersAsync(User, "end_user", zoneId, status, search, sortBy, page, pageSize);
        return Ok(result);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetCustomer(string id)
    {
        var customer = await _users.GetUserByIdAsync(User, id);
        return Ok(customer);
    }

    // Only Zone Admin creates customers; Enterprise has no Add Customer permission
    [Authorize(Roles = "zone_admin")]
    [HttpPost]
    public async Task<IActionResult> CreateCustomer([FromBody] CreateUserRequest request)
    {
        var created = await _users.CreateUserAsync(User, request, forceCustomerRole: true);
        return CreatedAtAction(nameof(GetCustomer), new { id = created.Id }, created);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateCustomer(string id, [FromBody] UpdateUserRequest request)
    {
        await _users.UpdateUserAsync(User, id, request);
        return NoContent();
    }

    [HttpPatch("{id}/status")]
    public async Task<IActionResult> UpdateCustomerStatus(string id, [FromBody] StatusUpdateRequest request)
    {
        var result = await _users.UpdateStatusAsync(User, id, request.Status);
        return Ok(result);
    }

    [HttpPost("bulk-deactivate")]
    public async Task<IActionResult> BulkDeactivateCustomers([FromBody] BulkIdsRequest request)
    {
        var result = await _users.BulkDeactivateAsync(User, request.Ids, requiredRole: "end_user");
        return Ok(result);
    }
}
