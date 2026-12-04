using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly TokenService _tokenService;
    private readonly IConfiguration _config;

    public AuthController(ApplicationDbContext context, TokenService tokenService, IConfiguration config)
    {
        _context = context;
        _tokenService = tokenService;
        _config = config;
    }

    // POST: api/Auth/login
    // Public endpoint: verifies email, role, and password, then returns Access Token + Refresh Token
    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest request)
    {
        // STEP 1: Check whether email exists
        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Email.ToLower() == request.Email.ToLower());

        if (user == null)
        {
            return NotFound(new { message = "Email not found" });
        }

        // PHASE 2: Block deactivated accounts from logging in (real-world security rule)
        if (user.Status.Equals("Deactivated", StringComparison.OrdinalIgnoreCase))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Your account is deactivated. Please contact an administrator." });
        }

        // STEP 2: Check whether role matches
        if (user.Role.ToLower() != request.Role.ToLower())
        {
            return BadRequest(new { message = "Role does not match" });
        }

        // STEP 3: Verify the plain-text password against the stored PasswordHash
        var hasher = new PasswordHasher<User>();
        var verifyResult = hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verifyResult == PasswordVerificationResult.Failed)
        {
            return Unauthorized(new { message = "Invalid password" });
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

        // STEP 6: Return tokens + user details (PasswordHash is excluded via [JsonIgnore])
        return Ok(new AuthResponse
        {
            AccessToken = accessToken,
            RefreshToken = refreshTokenString,
            AccessTokenExpiresAt = accessExpiresAt,
            User = user
        });
    }

    // POST: api/Auth/refresh
    // Public endpoint: exchanges a valid (non-expired, non-revoked) Refresh Token for a new Access + Refresh Token
    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<ActionResult<AuthResponse>> Refresh([FromBody] RefreshTokenRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return BadRequest(new { message = "Refresh token is required" });
        }

        // Look up the refresh token and its owner in the database
        var storedToken = await _context.RefreshTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.Token == request.RefreshToken);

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

        return Ok(new AuthResponse
        {
            AccessToken = newAccessToken,
            RefreshToken = newRefreshTokenString,
            AccessTokenExpiresAt = accessExpiresAt,
            User = storedToken.User
        });
    }

    // POST: api/Auth/logout
    // Protected endpoint: revokes the user's refresh token so it can no longer be used
    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] RefreshTokenRequest request)
    {
        var storedToken = await _context.RefreshTokens
            .FirstOrDefaultAsync(rt => rt.Token == request.RefreshToken && rt.RevokedAt == null);

        if (storedToken != null)
        {
            storedToken.RevokedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
        }

        return Ok(new { message = "Logged out successfully" });
    }

    // PHASE 2: POST /api/Auth/change-password
    // Protected endpoint: lets any logged-in user change their own password after verifying their current password
    [Authorize]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 5)
        {
            return BadRequest(new { message = "New password must be at least 5 characters long." });
        }

        var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var user = await _context.Users.FindAsync(userId);
        if (user == null) return NotFound(new { message = "User not found." });

        var hasher = new PasswordHasher<User>();
        var verify = hasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword);
        if (verify == PasswordVerificationResult.Failed)
        {
            return BadRequest(new { message = "Current password is incorrect." });
        }

        user.PasswordHash = hasher.HashPassword(user, request.NewPassword);
        await _context.SaveChangesAsync();

        return Ok(new { message = "Password changed successfully." });
    }
}
