using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;

namespace MDMS_PRoject_Backend.Services;

public interface IUserStatsService
{
    Task<List<UserStatusStats>> GetDynamicUserStatusStatsAsync(int? year, string? group);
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

    public async Task<List<UserStatusStats>> GetDynamicUserStatusStatsAsync(int? year, string? group)
    {
        var users = await _context.Users
            .Select(u => new { u.Role, u.Status, u.JoinedOn, u.DeactivatedOn })
            .ToListAsync();

        var years = year.HasValue
            ? new List<int> { year.Value }
            : Enumerable.Range(2024, Math.Max(1, DateTime.UtcNow.Year - 2024 + 1)).ToList();

        var groups = string.IsNullOrWhiteSpace(group)
            ? new[] { "admin", "consumer" }
            : new[] { group.Trim().ToLower() };

        var results = new List<UserStatusStats>();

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

                results.Add(new UserStatusStats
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
}
