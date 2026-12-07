using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Utils;

namespace MDMS_PRoject_Backend.Services;

public interface INotificationService
{
    Task<(List<NotificationDto> Items, int UnreadCount)> GetNotificationsAsync(ClaimsPrincipal caller, string? userId, bool? isRead, string? type);
    Task<object> GetInboxAsync(ClaimsPrincipal caller, bool? isRead, string? type, int page, int pageSize);
    Task<int> GetUnreadCountAsync(ClaimsPrincipal caller);
    Task<NotificationDto> GetNotificationByIdAsync(ClaimsPrincipal caller, string id);
    Task<NotificationDto> CreateNotificationAsync(ClaimsPrincipal caller, CreateNotificationRequest request);
    Task MarkAsReadAsync(ClaimsPrincipal caller, string id);
    Task<int> MarkAllAsReadAsync(ClaimsPrincipal caller);
    Task DeleteNotificationAsync(ClaimsPrincipal caller, string id);
}

public class NotificationService : INotificationService
{
    private readonly ApplicationDbContext _context;
    private readonly AuditService _audit;

    public NotificationService(ApplicationDbContext context, AuditService audit)
    {
        _context = context;
        _audit = audit;
    }

    /// <summary>Returns filtered notifications and the user's total unread count.</summary>
    public async Task<(List<NotificationDto> Items, int UnreadCount)> GetNotificationsAsync(ClaimsPrincipal caller, string? userId, bool? isRead, string? type)
    {
        var effectiveUserId = caller.IsEnterprise() && !string.IsNullOrEmpty(userId)
            ? userId
            : caller.GetUserId();

        var query = _context.Notifications.AsNoTracking().Where(n => n.UserId == effectiveUserId);
        var unreadCount = await query.CountAsync(n => !n.IsRead);

        if (isRead.HasValue) query = query.Where(n => n.IsRead == isRead.Value);
        if (!string.IsNullOrEmpty(type)) query = query.Where(n => n.Type.ToLower() == type.ToLower());

        var items = await query.OrderByDescending(n => n.CreatedAt).Select(n => n.ToDto()).ToListAsync();
        return (items, unreadCount);
    }

    /// <summary>Returns a paginated notification inbox along with total unreadCount.</summary>
    public async Task<object> GetInboxAsync(ClaimsPrincipal caller, bool? isRead, string? type, int page, int pageSize)
    {
        var myUserId = caller.GetUserId();
        var baseQuery = _context.Notifications.AsNoTracking().Where(n => n.UserId == myUserId);
        var unreadCount = await baseQuery.CountAsync(n => !n.IsRead);

        var filtered = baseQuery;
        if (isRead.HasValue) filtered = filtered.Where(n => n.IsRead == isRead.Value);
        if (!string.IsNullOrEmpty(type)) filtered = filtered.Where(n => n.Type.ToLower() == type.ToLower());

        var dtoQuery = filtered.OrderByDescending(n => n.CreatedAt).Select(n => new NotificationDto
        {
            Id = n.Id,
            UserId = n.UserId,
            Type = n.Type,
            Title = n.Title,
            Message = n.Message,
            IsRead = n.IsRead,
            CreatedAt = n.CreatedAt
        });

        var paged = await dtoQuery.ToPagedResultAsync(page, pageSize);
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

    /// <summary>Counts unread notifications belonging to the authenticated caller.</summary>
    public async Task<int> GetUnreadCountAsync(ClaimsPrincipal caller)
    {
        var myUserId = caller.GetUserId();
        return await _context.Notifications.CountAsync(n => n.UserId == myUserId && !n.IsRead);
    }

    /// <summary>Returns a single notification DTO if owned by caller (or Enterprise Admin).</summary>
    public async Task<NotificationDto> GetNotificationByIdAsync(ClaimsPrincipal caller, string id)
    {
        var notification = await _context.Notifications.AsNoTracking().FirstOrDefaultAsync(n => n.Id == id)
            ?? throw new NotFoundException($"Notification '{id}' not found.");

        if (!caller.IsEnterprise() && notification.UserId != caller.GetUserId())
            throw new ForbiddenException("You can only view your own notifications.");

        return notification.ToDto();
    }

    /// <summary>Persists a notification to a recipient user, blocking Zone Admins from targeting outside their zone.</summary>
    public async Task<NotificationDto> CreateNotificationAsync(ClaimsPrincipal caller, CreateNotificationRequest request)
    {
        var recipient = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == request.UserId)
            ?? throw new BusinessRuleException($"Recipient user '{request.UserId}' not found.");

        if (caller.IsZoneAdmin() && recipient.ZoneId != caller.GetZoneId())
            throw new ForbiddenException("Zone Admins can only send notifications to users in their assigned zone.");

        var notification = new Notification
        {
            Id = string.IsNullOrWhiteSpace(request.Id) ? $"NTF-{Guid.NewGuid().ToString("N")[..6].ToUpper()}" : request.Id.Trim(),
            UserId = recipient.Id,
            Type = string.IsNullOrWhiteSpace(request.Type) ? "maintenance" : request.Type.Trim(),
            Title = request.Title,
            Message = request.Message,
            IsRead = false,
            CreatedAt = DateTime.UtcNow
        };

        _context.Notifications.Add(notification);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Created notification", $"Notification {notification.Id} (User {recipient.Id})");
        return notification.ToDto();
    }

    /// <summary>Marks a single owned notification as read in PostgreSQL.</summary>
    public async Task MarkAsReadAsync(ClaimsPrincipal caller, string id)
    {
        var notification = await _context.Notifications.FindAsync(id)
            ?? throw new NotFoundException($"Notification '{id}' not found.");

        if (!caller.IsEnterprise() && notification.UserId != caller.GetUserId())
            throw new ForbiddenException("You can only mark your own notifications as read.");

        notification.IsRead = true;
        await _context.SaveChangesAsync();
    }

    /// <summary>Marks all unread notifications belonging to the authenticated caller as read.</summary>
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

    /// <summary>Deletes a notification after confirming ownership or Enterprise authority.</summary>
    public async Task DeleteNotificationAsync(ClaimsPrincipal caller, string id)
    {
        var notification = await _context.Notifications.FindAsync(id)
            ?? throw new NotFoundException($"Notification '{id}' not found.");

        if (!caller.IsEnterprise() && notification.UserId != caller.GetUserId())
            throw new ForbiddenException("You can only delete your own notifications.");

        _context.Notifications.Remove(notification);
        await _context.SaveChangesAsync();
    }
}
