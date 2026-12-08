using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.Common;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Dedicated Customers endpoint (/api/Customers).
/// Zone Admins create and manage customers strictly within their assigned zone; Enterprise views/manages status without Add Customer access.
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

    /// <summary>
    /// Searches, filters, sorts, and paginates customer (end_user) accounts within caller zone scope.
    /// </summary>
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

    /// <summary>
    /// Returns a customer profile DTO by ID after verifying zone scope.
    /// </summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> GetCustomer(string id)
    {
        var customer = await _users.GetUserByIdAsync(User, id);
        return Ok(customer);
    }

    /// <summary>
    /// Creates a new customer in the Zone Admin's assigned zone and sends an onboarding setup link email.
    /// Blocked for Enterprise Admins per Phase 2 business rules.
    /// </summary>
    [Authorize(Roles = "zone_admin")]
    [HttpPost]
    public async Task<IActionResult> CreateCustomer([FromBody] CreateUserRequest request)
    {
        var created = await _users.CreateUserAsync(User, request, forceCustomerRole: true);
        return CreatedAtAction(nameof(GetCustomer), new { id = created.Id }, created);
    }

    /// <summary>
    /// Updates an existing customer's profile details within the caller's permitted zone scope.
    /// </summary>
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateCustomer(string id, [FromBody] UpdateUserRequest request)
    {
        await _users.UpdateUserAsync(User, id, request, requiredRole: "end_user");
        return NoContent();
    }

    /// <summary>
    /// Activates or deactivates a customer account and revokes active refresh tokens upon deactivation.
    /// </summary>
    [HttpPatch("{id}/status")]
    public async Task<IActionResult> UpdateCustomerStatus(string id, [FromBody] StatusUpdateRequest request)
    {
        var result = await _users.UpdateStatusAsync(User, id, request.Status, requiredRole: "end_user");
        return Ok(result);
    }

    /// <summary>
    /// Bulk-deactivates multiple customers inside a transaction and returns per-ID success and failure details.
    /// </summary>
    [HttpPost("bulk-deactivate")]
    public async Task<IActionResult> BulkDeactivateCustomers([FromBody] BulkIdsRequest request)
    {
        var result = await _users.BulkDeactivateAsync(User, request.Ids, requiredRole: "end_user");
        return Ok(result);
    }
}
