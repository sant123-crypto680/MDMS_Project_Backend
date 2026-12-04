using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class NotificationsController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly INotificationService _notifications;

    public NotificationsController(ApplicationDbContext context, INotificationService notifications)
    {
        _context = context;
        _notifications = notifications;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<Notification>>> GetNotifications(
        [FromQuery] string? userId,
        [FromQuery] bool? isRead,
        [FromQuery] string? type)
    {
        var (items, unreadCount) = await _notifications.GetNotificationsAsync(User, userId, isRead, type);
        Response.Headers["X-Unread-Count"] = unreadCount.ToString();
        return Ok(items);
    }

    // GET /api/Notifications/inbox?isRead=&type=&page=1&pageSize=10
    [HttpGet("inbox")]
    public async Task<IActionResult> GetInbox(
        [FromQuery] bool? isRead,
        [FromQuery] string? type,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10)
    {
        return Ok(await _notifications.GetInboxAsync(User, isRead, type, page, pageSize));
    }

    [HttpGet("unread-count")]
    public async Task<IActionResult> GetUnreadCount()
    {
        return Ok(new { unreadCount = await _notifications.GetUnreadCountAsync(User) });
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<Notification>> GetNotification(string id)
    {
        var notification = await _context.Notifications.FindAsync(id);
        if (notification == null) return NotFound();
        if (!User.IsEnterprise() && notification.UserId != User.GetUserId())
            return Forbid();

        return notification;
    }

    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPost]
    public async Task<ActionResult<Notification>> CreateNotification(Notification notification)
    {
        _context.Notifications.Add(notification);
        await _context.SaveChangesAsync();
        return CreatedAtAction(nameof(GetNotification), new { id = notification.Id }, notification);
    }

    [HttpPatch("{id}/read")]
    public async Task<IActionResult> MarkAsRead(string id)
    {
        await _notifications.MarkAsReadAsync(User, id);
        return NoContent();
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllAsRead()
    {
        var count = await _notifications.MarkAllAsReadAsync(User);
        return Ok(new { markedRead = count });
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteNotification(string id)
    {
        var notification = await _context.Notifications.FindAsync(id);
        if (notification == null) return NotFound();
        if (!User.IsEnterprise() && notification.UserId != User.GetUserId())
            return Forbid();

        _context.Notifications.Remove(notification);
        await _context.SaveChangesAsync();
        return NoContent();
    }
}
