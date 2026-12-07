using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.DTOs;

namespace MDMS_PRoject_Backend.Services;

public interface IUserStatsService
{
    Task<List<UserStatusStatsDto>> GetDynamicUserStatusStatsAsync(int? year, string? group);
    Task<UserStatusStatsDto> GetStatByIdAsync(string id);
    Task<UserStatusStatsDto> CreateStatAsync(UserStatusStatsDto request);
    Task UpdateStatAsync(string id, UserStatusStatsDto request);
    Task DeleteStatAsync(string id);
}

/// <summary>
/// Dynamically computes active vs. deactivated user counts for the donut chart
/// from live User.JoinedOn and User.DeactivatedOn dates per selected year.
/// </summary>
public class UserStatsService : IUserStatsService
{
    private readonly ApplicationDbContext _context;

    public UserStatsService(ApplicationDbContext context)
    {
        _context = context;
    }

    /// <summary>Dynamically counts active and deactivated admins/consumers per year from Users.JoinedOn and DeactivatedOn.</summary>
    public async Task<List<UserStatusStatsDto>> GetDynamicUserStatusStatsAsync(int? year, string? group)
    {
        var users = await _context.Users.AsNoTracking()
            .Select(u => new { u.Role, u.Status, u.JoinedOn, u.DeactivatedOn })
            .ToListAsync();

        var years = year.HasValue
            ? new List<int> { year.Value }
            : Enumerable.Range(2024, Math.Max(1, DateTime.UtcNow.Year - 2024 + 1)).ToList();

        var groups = string.IsNullOrWhiteSpace(group)
            ? new[] { "admin", "consumer" }
            : new[] { group.Trim().ToLower() };

        var results = new List<UserStatusStatsDto>();

        foreach (var y in years)
        {
            var endOfYear = new DateTime(y, 12, 31, 23, 59, 59, DateTimeKind.Utc);

            foreach (var grp in groups)
            {
                var matching = users.Where(u =>
                    u.JoinedOn <= endOfYear &&
                    (grp == "admin" ? u.Role != "end_user" : u.Role == "end_user"));

                int deactivated = matching.Count(u =>
                    (u.DeactivatedOn.HasValue && u.DeactivatedOn.Value.Year <= y) ||
                    (!u.DeactivatedOn.HasValue && u.Status.Equals("Deactivated", StringComparison.OrdinalIgnoreCase)));

                int active = matching.Count() - deactivated;

                results.Add(new UserStatusStatsDto
                {
                    Id = $"USS-{y}-{(grp == "admin" ? "ADM" : "CON")}",
                    Year = y,
                    Group = grp,
                    ActiveCount = active,
                    DeactivatedCount = deactivated
                });
            }
        }

        return results;
    }

    /// <summary>Returns a stored user-status stat snapshot DTO by ID.</summary>
    public async Task<UserStatusStatsDto> GetStatByIdAsync(string id)
    {
        var stat = await _context.UserStatusStats.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id)
            ?? throw new NotFoundException($"UserStatusStats '{id}' not found.");

        return new UserStatusStatsDto
        {
            Id = stat.Id,
            Year = stat.Year,
            Group = stat.Group,
            ActiveCount = stat.ActiveCount,
            DeactivatedCount = stat.DeactivatedCount
        };
    }

    /// <summary>Creates a manual user-status stat record.</summary>
    public async Task<UserStatusStatsDto> CreateStatAsync(UserStatusStatsDto request)
    {
        var stat = new UserStatusStats
        {
            Id = string.IsNullOrWhiteSpace(request.Id) ? $"USS-{request.Year}-{request.Group.ToUpper()}" : request.Id.Trim(),
            Year = request.Year,
            Group = request.Group,
            ActiveCount = request.ActiveCount,
            DeactivatedCount = request.DeactivatedCount
        };
        _context.UserStatusStats.Add(stat);
        await _context.SaveChangesAsync();
        request.Id = stat.Id;
        return request;
    }

    /// <summary>Updates a stored user-status stat record.</summary>
    public async Task UpdateStatAsync(string id, UserStatusStatsDto request)
    {
        if (!string.IsNullOrEmpty(request.Id) && id != request.Id)
            throw new BusinessRuleException("ID mismatch.");

        var stat = await _context.UserStatusStats.FindAsync(id)
            ?? throw new NotFoundException($"UserStatusStats '{id}' not found.");

        stat.Year = request.Year;
        stat.Group = request.Group;
        stat.ActiveCount = request.ActiveCount;
        stat.DeactivatedCount = request.DeactivatedCount;

        await _context.SaveChangesAsync();
    }

    /// <summary>Deletes a stored user-status stat record.</summary>
    public async Task DeleteStatAsync(string id)
    {
        var stat = await _context.UserStatusStats.FindAsync(id)
            ?? throw new NotFoundException($"UserStatusStats '{id}' not found.");

        _context.UserStatusStats.Remove(stat);
        await _context.SaveChangesAsync();
    }
}
