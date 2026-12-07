using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Persisted per-user notifications inbox, header unread count, and Mark as Read workflows backed by PostgreSQL.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class NotificationsController : ControllerBase
{
    private readonly INotificationService _notifications;

    public NotificationsController(INotificationService notifications)
    {
        _notifications = notifications;
    }

    /// <summary>
    /// Lists notifications for the authenticated user (or target user for Enterprise) and emits X-Unread-Count header.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<NotificationDto>>> GetNotifications(
        [FromQuery] string? userId,
        [FromQuery] bool? isRead,
        [FromQuery] string? type)
    {
        var (items, unreadCount) = await _notifications.GetNotificationsAsync(User, userId, isRead, type);
        Response.Headers["X-Unread-Count"] = unreadCount.ToString();
        return Ok(items);
    }

    /// <summary>
    /// Returns a paginated notification inbox with unreadCount and All/Unread filtering for header bell dropdowns.
    /// </summary>
    [HttpGet("inbox")]
    public async Task<IActionResult> GetInbox(
        [FromQuery] bool? isRead,
        [FromQuery] string? type,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10)
    {
        return Ok(await _notifications.GetInboxAsync(User, isRead, type, page, pageSize));
    }

    /// <summary>
    /// Returns the total unread notification count for the authenticated user.
    /// </summary>
    [HttpGet("unread-count")]
    public async Task<IActionResult> GetUnreadCount()
    {
        return Ok(new { unreadCount = await _notifications.GetUnreadCountAsync(User) });
    }

    /// <summary>
    /// Returns a specific notification DTO if it belongs to the caller (or Enterprise Admin).
    /// </summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<NotificationDto>> GetNotification(string id)
    {
        return Ok(await _notifications.GetNotificationByIdAsync(User, id));
    }

    /// <summary>
    /// Sends a persisted notification to a recipient user (Zone Admins restricted to recipients in their own zone).
    /// </summary>
    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPost]
    public async Task<ActionResult<NotificationDto>> CreateNotification([FromBody] CreateNotificationRequest request)
    {
        var created = await _notifications.CreateNotificationAsync(User, request);
        return CreatedAtAction(nameof(GetNotification), new { id = created.Id }, created);
    }

    /// <summary>
    /// Marks a single notification as read in PostgreSQL after verifying ownership.
    /// </summary>
    [HttpPatch("{id}/read")]
    public async Task<IActionResult> MarkAsRead(string id)
    {
        await _notifications.MarkAsReadAsync(User, id);
        return NoContent();
    }

    /// <summary>
    /// Marks all unread notifications for the authenticated user as read and returns the updated count.
    /// </summary>
    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllAsRead()
    {
        var count = await _notifications.MarkAllAsReadAsync(User);
        return Ok(new { markedRead = count });
    }

    /// <summary>
    /// Deletes a notification after verifying caller ownership (or Enterprise Admin).
    /// </summary>
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteNotification(string id)
    {
        await _notifications.DeleteNotificationAsync(User, id);
        return NoContent();
    }
}
