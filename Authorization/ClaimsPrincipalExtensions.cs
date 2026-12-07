using System.Security.Claims;

namespace MDMS_PRoject_Backend.Authorization;

/// <summary>
/// Centralized JWT claim readers and role/zone scoping checks derived strictly from validated tokens.
/// </summary>
public static class ClaimsPrincipalExtensions
{
    public static string? GetUserId(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier);

    public static string? GetZoneId(this ClaimsPrincipal user) =>
        user.FindFirstValue("ZoneId");

    public static bool IsEnterprise(this ClaimsPrincipal user) =>
        user.IsInRole("enterprise");

    public static bool IsZoneAdmin(this ClaimsPrincipal user) =>
        user.IsInRole("zone_admin");

    public static bool IsEndUser(this ClaimsPrincipal user) =>
        user.IsInRole("end_user");

    /// <summary>
    /// Enterprise can access any zone; Zone Admin only their assigned zone; End-User cannot access zone scope directly.
    /// </summary>
    public static bool CanAccessZone(this ClaimsPrincipal user, string? targetZoneId)
    {
        if (user.IsEnterprise()) return true;
        if (user.IsZoneAdmin()) return !string.IsNullOrEmpty(targetZoneId) && user.GetZoneId() == targetZoneId;
        return false;
    }

    /// <summary>
    /// Enterprise can access any user; Zone Admin only users in their zone; End-User only themselves.
    /// </summary>
    public static bool CanAccessUser(this ClaimsPrincipal user, string targetUserId, string? targetUserZoneId)
    {
        if (user.IsEnterprise()) return true;
        if (user.IsZoneAdmin()) return !string.IsNullOrEmpty(targetUserZoneId) && user.GetZoneId() == targetUserZoneId;
        if (user.IsEndUser()) return user.GetUserId() == targetUserId;
        return false;
    }

    /// <summary>
    /// Enterprise can manage any user; Zone Admin can only modify/deactivate end_user accounts in their own zone.
    /// </summary>
    public static bool CanManageUserAccount(this ClaimsPrincipal user, string targetRole, string? targetUserZoneId)
    {
        if (user.IsEnterprise()) return true;
        if (user.IsZoneAdmin())
        {
            return targetRole.Equals("end_user", StringComparison.OrdinalIgnoreCase) &&
                   !string.IsNullOrEmpty(targetUserZoneId) &&
                   user.GetZoneId() == targetUserZoneId;
        }
        return false;
    }
}
