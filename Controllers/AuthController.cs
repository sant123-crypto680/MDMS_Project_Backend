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
    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<ActionResult<AuthResponse>> Refresh([FromBody] RefreshTokenRequest request)
    {
        return Ok(await _auth.RefreshAsync(request));
    }

    /// <summary>
    /// Revokes the caller's active refresh token on logout so it cannot be reused.
    /// </summary>
    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] RefreshTokenRequest request)
    {
        await _auth.LogoutAsync(User, request);
        return Ok(new { message = "Logged out successfully" });
    }

    /// <summary>
    /// Allows an authenticated user to change their own password after verifying their current password and password policy.
    /// </summary>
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
