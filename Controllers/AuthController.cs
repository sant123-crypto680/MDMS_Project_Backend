using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

/// <summary>
/// Handles authentication, JWT access/refresh token issuance, logout revocation, password changes, and password reset workflows.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _auth;

    public AuthController(IAuthService auth)
    {
        _auth = auth;
    }

    /// <summary>
    /// Authenticates an active user with email/password (rejecting deactivated accounts) and returns a signed JWT + refresh token.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest request)
    {
        return Ok(await _auth.LoginAsync(request));
    }

    /// <summary>
    /// Rotates a valid, unrevoked refresh token for a fresh JWT access token and new refresh token.
    /// </summary>
        // STEP 1: Check whether email exists
        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Email.ToLower() == request.Email.ToLower());

        if (user == null)
        {
            return Unauthorized(new { message = "Invalid email or password" });
        }

        // PHASE 2: Block deactivated accounts from logging in (real-world security rule)
        if (user.Status.Equals("Deactivated", StringComparison.OrdinalIgnoreCase))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Your account is deactivated. Please contact an administrator." });
        }

        // STEP 2: Verify the plain-text password against the stored PasswordHash
        var hasher = new PasswordHasher<User>();
        var verifyResult = hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verifyResult == PasswordVerificationResult.Failed)
        {
            return Unauthorized(new { message = "Invalid email or password" });
        }

        // STEP 4: Generate short-lived Access Token (JWT) and long-lived Refresh Token
        var (accessToken, accessExpiresAt) = _tokenService.GenerateAccessToken(user);
        var refreshTokenString = _tokenService.GenerateRefreshToken();

        int refreshDays = int.TryParse(_config["Jwt:RefreshTokenExpirationDays"], out var days) ? days : 7;

        // STEP 5: Save the Refresh Token in the RefreshTokens table
        var refreshToken = new RefreshToken
        {
            Id = Guid.NewGuid().ToString(),
            UserId = user.Id,
            Token = refreshTokenString,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(refreshDays)
        };
        _context.RefreshTokens.Add(refreshToken);
        await _context.SaveChangesAsync();

        // PHASE 2: Store refreshToken in an HttpOnly cookie so JavaScript cannot read it,
        // and the browser sends it automatically on /api/Auth/refresh (survives F5 page refresh).
        SetRefreshTokenCookie(refreshTokenString, refreshToken.ExpiresAt);

        // STEP 6: Return Access Token + user details (Refresh Token is in HttpOnly cookie only)
        return Ok(new AuthResponse
        {
            AccessToken = accessToken,
            AccessTokenExpiresAt = accessExpiresAt,
            User = user
        });
    }

    // POST: api/Auth/refresh
    // Public endpoint: reads Refresh Token from HttpOnly cookie and issues a new Access Token + rotated cookie

    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<ActionResult<AuthResponse>> Refresh()
    {

        return Ok(await _auth.RefreshAsync(request));
    }

    /// <summary>
    /// Revokes the caller's active refresh token on logout so it cannot be reused.
    /// </summary>

        var incomingToken = Request.Cookies["refreshToken"];

        if (string.IsNullOrWhiteSpace(incomingToken))
        {
            return Unauthorized(new { message = "Refresh token cookie is missing" });
        }

        // Look up the refresh token and its owner in the database
        var storedToken = await _context.RefreshTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.Token == incomingToken);

        // If token doesn't exist, was already revoked, or is expired -> 401 Unauthorized (user must log in again)
        if (storedToken == null || storedToken.RevokedAt != null || storedToken.ExpiresAt <= DateTime.UtcNow || storedToken.User == null)
        {
            return Unauthorized(new { message = "Invalid or expired refresh token. Please log in again." });
        }

        // PHASE 2: Also block deactivated accounts from refreshing tokens
        if (storedToken.User.Status.Equals("Deactivated", StringComparison.OrdinalIgnoreCase))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Your account is deactivated." });
        }

        // Rotate: revoke the old refresh token so it cannot be reused
        storedToken.RevokedAt = DateTime.UtcNow;

        // Issue a brand-new Access Token and a brand-new Refresh Token
        var (newAccessToken, accessExpiresAt) = _tokenService.GenerateAccessToken(storedToken.User);
        var newRefreshTokenString = _tokenService.GenerateRefreshToken();

        int refreshDays = int.TryParse(_config["Jwt:RefreshTokenExpirationDays"], out var days) ? days : 7;

        var newRefreshToken = new RefreshToken
        {
            Id = Guid.NewGuid().ToString(),
            UserId = storedToken.User.Id,
            Token = newRefreshTokenString,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(refreshDays)
        };
        _context.RefreshTokens.Add(newRefreshToken);
        await _context.SaveChangesAsync();

        // Update the HttpOnly cookie with the rotated refresh token
        SetRefreshTokenCookie(newRefreshTokenString, newRefreshToken.ExpiresAt);

        return Ok(new AuthResponse
        {
            AccessToken = newAccessToken,
            AccessTokenExpiresAt = accessExpiresAt,
            User = storedToken.User
        });
    }

    // POST: api/Auth/logout
    // Protected endpoint: revokes the user's refresh token and deletes the HttpOnly cookie
    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await _auth.LogoutAsync(User, request);
        return Ok(new { message = "Logged out successfully" });
    }

    /// <summary>
    /// Allows an authenticated user to change their own password after verifying their current password and password policy.
    /// </summary>

        var incomingToken = Request.Cookies["refreshToken"];
        if (!string.IsNullOrWhiteSpace(incomingToken))
        {
            var storedToken = await _context.RefreshTokens
                .FirstOrDefaultAsync(rt => rt.Token == incomingToken && rt.RevokedAt == null);

            if (storedToken != null)
            {
                storedToken.RevokedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync();
            }
        }

        // Delete cookie using matching options so the browser removes it cleanly
        Response.Cookies.Delete("refreshToken", BuildRefreshCookieOptions());
        return Ok(new { message = "Logged out successfully" });
    }

    private CookieOptions BuildRefreshCookieOptions(DateTime? expiresAt = null) => new()
    {
        HttpOnly = true,               // JavaScript cannot read this cookie (protects against XSS)
        Secure = Request.IsHttps,      // True on HTTPS in production, false on http://localhost in dev
        SameSite = SameSiteMode.Lax,   // Allows cookie to be sent across localhost ports (5173 -> 5178)
        Path = "/",
        Expires = expiresAt
    };

    // Helper: attaches the refresh token as an HttpOnly cookie
    private void SetRefreshTokenCookie(string token, DateTime expiresAt)
    {
        Response.Cookies.Append("refreshToken", token, BuildRefreshCookieOptions(expiresAt));
    }

    // PHASE 2: POST /api/Auth/change-password
    // Protected endpoint: lets any logged-in user change their own password after verifying their current password
    [Authorize]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        await _auth.ChangePasswordAsync(User, request);
        return Ok(new { message = "Password changed successfully." });
    }

    /// <summary>
    /// Generates a single-use expiring reset link and dispatches an email if an active account exists (without leaking email existence).
    /// </summary>
    [AllowAnonymous]
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request)
    {
        await _auth.ForgotPasswordAsync(request);
        return Ok(new { message = "Check your email. If an account exists, a password reset link has been sent (valid for 30 minutes)." });
    }

    /// <summary>
    /// Validates a single-use password reset/setup token, sets the new password, marks the token used, and revokes active refresh tokens.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request)
    {
        await _auth.ResetPasswordAsync(request);
        return Ok(new { message = "Password has been reset successfully. You can now log in." });
    }
}
