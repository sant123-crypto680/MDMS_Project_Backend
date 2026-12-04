using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Utils;

namespace MDMS_PRoject_Backend.Services;

public interface INotificationService
{
    Task<(List<Notification> Items, int UnreadCount)> GetNotificationsAsync(ClaimsPrincipal caller, string? userId, bool? isRead, string? type);
    Task<object> GetInboxAsync(ClaimsPrincipal caller, bool? isRead, string? type, int page, int pageSize);
    Task<int> GetUnreadCountAsync(ClaimsPrincipal caller);
    Task MarkAsReadAsync(ClaimsPrincipal caller, string id);
    Task<int> MarkAllAsReadAsync(ClaimsPrincipal caller);
}

public class NotificationService : INotificationService
{
    private readonly ApplicationDbContext _context;

    public NotificationService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<(List<Notification> Items, int UnreadCount)> GetNotificationsAsync(ClaimsPrincipal caller, string? userId, bool? isRead, string? type)
    {
        var effectiveUserId = caller.IsEnterprise() && !string.IsNullOrEmpty(userId)
            ? userId
            : caller.GetUserId();

        var query = _context.Notifications.Where(n => n.UserId == effectiveUserId);
        var unreadCount = await query.CountAsync(n => !n.IsRead);

        if (isRead.HasValue) query = query.Where(n => n.IsRead == isRead.Value);
        if (!string.IsNullOrEmpty(type)) query = query.Where(n => n.Type.ToLower() == type.ToLower());

        var items = await query.OrderByDescending(n => n.CreatedAt).ToListAsync();
        return (items, unreadCount);
    }

    public async Task<object> GetInboxAsync(ClaimsPrincipal caller, bool? isRead, string? type, int page, int pageSize)
    {
        var myUserId = caller.GetUserId();
        var baseQuery = _context.Notifications.Where(n => n.UserId == myUserId);
        var unreadCount = await baseQuery.CountAsync(n => !n.IsRead);

        var filtered = baseQuery;
        if (isRead.HasValue) filtered = filtered.Where(n => n.IsRead == isRead.Value);
        if (!string.IsNullOrEmpty(type)) filtered = filtered.Where(n => n.Type.ToLower() == type.ToLower());

        var paged = await filtered.OrderByDescending(n => n.CreatedAt).ToPagedResultAsync(page, pageSize);
        return new
        {
            unreadCount,
            paged.Page,
            paged.PageSize,
            paged.TotalCount,
            paged.TotalPages,
            paged.HasPrevious,
            paged.HasNext,
            paged.Items
        };
    }

    public async Task<int> GetUnreadCountAsync(ClaimsPrincipal caller)
    {
        var myUserId = caller.GetUserId();
        return await _context.Notifications.CountAsync(n => n.UserId == myUserId && !n.IsRead);
    }

    public async Task MarkAsReadAsync(ClaimsPrincipal caller, string id)
    {
        var notification = await _context.Notifications.FindAsync(id)
            ?? throw new NotFoundException($"Notification '{id}' not found.");

        if (!caller.IsEnterprise() && notification.UserId != caller.GetUserId())
            throw new ForbiddenException("You can only mark your own notifications as read.");

        notification.IsRead = true;
        await _context.SaveChangesAsync();
    }

    public async Task<int> MarkAllAsReadAsync(ClaimsPrincipal caller)
    {
        var myUserId = caller.GetUserId();
        var unread = await _context.Notifications
            .Where(n => n.UserId == myUserId && !n.IsRead)
            .ToListAsync();

        foreach (var n in unread) n.IsRead = true;
        await _context.SaveChangesAsync();
        return unread.Count;
    }
}
