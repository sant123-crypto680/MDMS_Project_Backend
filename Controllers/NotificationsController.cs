using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;

namespace MDMS_PRoject_Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class NotificationsController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public NotificationsController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<Notification>>> GetNotifications(
        [FromQuery] string? userId,
        [FromQuery] bool? isRead,
        [FromQuery] string? type)
    {
        var query = _context.Notifications.AsQueryable();

        // Non-enterprise callers can only read their own notifications
        if (!User.IsEnterprise())
        {
            userId = User.GetUserId();
        }

        if (!string.IsNullOrEmpty(userId))
        {
            query = query.Where(n => n.UserId == userId);
        }
        if (isRead.HasValue)
        {
            query = query.Where(n => n.IsRead == isRead.Value);
        }
        if (!string.IsNullOrEmpty(type))
        {
            query = query.Where(n => n.Type.ToLower() == type.ToLower());
        }

        return await query.OrderByDescending(n => n.CreatedAt).ToListAsync();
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

    [Authorize(Roles = "zone_admin,enterprise")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateNotification(string id, Notification notification)
    {
        if (id != notification.Id) return BadRequest("ID mismatch");

        _context.Entry(notification).State = EntityState.Modified;
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            if (!_context.Notifications.Any(e => e.Id == id)) return NotFound();
            throw;
        }

        return NoContent();
    }

    [HttpPatch("{id}/read")]
    public async Task<IActionResult> MarkAsRead(string id)
    {
        var notification = await _context.Notifications.FindAsync(id);
        if (notification == null) return NotFound();
        if (!User.IsEnterprise() && notification.UserId != User.GetUserId())
            return Forbid();

        notification.IsRead = true;
        await _context.SaveChangesAsync();
        return NoContent();
    }

    // PHASE 2: POST /api/Notifications/read-all - Marks all unread notifications for the logged-in user as read
    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllAsRead()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var unread = await _context.Notifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ToListAsync();

        foreach (var n in unread)
        {
            n.IsRead = true;
        }
        await _context.SaveChangesAsync();
        return Ok(new { markedRead = unread.Count });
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
