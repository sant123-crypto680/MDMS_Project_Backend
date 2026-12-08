using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.DTOs;

namespace MDMS_PRoject_Backend.Services;

public interface IAuthService
{
    Task<AuthResponse> LoginAsync(LoginRequest request);
    Task<AuthResponse> RefreshAsync(RefreshTokenRequest request);
    Task LogoutAsync(ClaimsPrincipal caller, RefreshTokenRequest request);
    Task ChangePasswordAsync(ClaimsPrincipal caller, ChangePasswordRequest request);
    Task ForgotPasswordAsync(ForgotPasswordRequest request);
    Task ResetPasswordAsync(ResetPasswordRequest request);
}

public class AuthService : IAuthService
{
    private readonly ApplicationDbContext _context;
    private readonly TokenService _tokenService;
    private readonly IConfiguration _config;
    private readonly IEmailService _emailService;
    private readonly AuditService _audit;

    public AuthService(
        ApplicationDbContext context,
        TokenService tokenService,
        IConfiguration config,
        IEmailService emailService,
        AuditService audit)
    {
        _context = context;
        _tokenService = tokenService;
        _config = config;
        _emailService = emailService;
        _audit = audit;
    }

    /// <summary>Verifies user credentials via Identity PasswordHasher, blocks deactivated accounts, and issues JWT + refresh tokens.</summary>
    public async Task<AuthResponse> LoginAsync(LoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            throw new BusinessRuleException("Email and password are required.");

        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Email.ToLower() == request.Email.Trim().ToLower())
            ?? throw new NotFoundException("Email not found.");

        if (user.Status.Equals("Deactivated", StringComparison.OrdinalIgnoreCase))
            throw new ForbiddenException("Your account is deactivated. Please contact an administrator.");

        if (!string.IsNullOrWhiteSpace(request.Role) &&
            !user.Role.Equals(request.Role.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException("Role does not match.");
        }

        var hasher = new PasswordHasher<User>();
        var verifyResult = hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verifyResult == PasswordVerificationResult.Failed)
            throw new UnauthorizedDomainException("Invalid password.");

        return await IssueTokenPairAsync(user);
    }

    /// <summary>Rotates a valid, unrevoked refresh token for a fresh access/refresh token pair.</summary>
    public async Task<AuthResponse> RefreshAsync(RefreshTokenRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            throw new BusinessRuleException("Refresh token is required.");

        var storedToken = await _context.RefreshTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.Token == request.RefreshToken);

        if (storedToken == null || storedToken.RevokedAt != null || storedToken.ExpiresAt <= DateTime.UtcNow || storedToken.User == null)
            throw new UnauthorizedDomainException("Invalid or expired refresh token. Please log in again.");

        if (storedToken.User.Status.Equals("Deactivated", StringComparison.OrdinalIgnoreCase))
            throw new ForbiddenException("Your account is deactivated.");

        storedToken.RevokedAt = DateTime.UtcNow;
        return await IssueTokenPairAsync(storedToken.User);
    }

    /// <summary>Revokes the caller's refresh token so the terminated session cannot mint new access tokens.</summary>
    public async Task LogoutAsync(ClaimsPrincipal caller, RefreshTokenRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return;

        var myUserId = caller.GetUserId();
        var storedToken = await _context.RefreshTokens
            .FirstOrDefaultAsync(rt => rt.Token == request.RefreshToken && rt.RevokedAt == null);

        if (storedToken != null && (caller.IsEnterprise() || storedToken.UserId == myUserId))
        {
            storedToken.RevokedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
        }
    }

    /// <summary>Changes the authenticated user's password after verifying current password and policy rules.</summary>
    public async Task ChangePasswordAsync(ClaimsPrincipal caller, ChangePasswordRequest request)
    {
        ValidatePasswordPolicy(request.NewPassword);

        if (request.CurrentPassword == request.NewPassword)
            throw new BusinessRuleException("New password must be different from your current password.");

        var userId = caller.GetUserId();
        var user = await _context.Users.FindAsync(userId)
            ?? throw new NotFoundException("User not found.");

        var hasher = new PasswordHasher<User>();
        var verify = hasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword);
        if (verify == PasswordVerificationResult.Failed)
            throw new BusinessRuleException("Current password is incorrect.");

        user.PasswordHash = hasher.HashPassword(user, request.NewPassword);
        await _context.SaveChangesAsync();
        await _audit.LogAsync(caller, "Changed password", $"User {user.Id}");
    }

    /// <summary>Generates a single-use expiring reset link and dispatches it via EmailService if the account exists and is active.</summary>
    public async Task ForgotPasswordAsync(ForgotPasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email))
            throw new BusinessRuleException("Email is required.");

        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Email.ToLower() == request.Email.Trim().ToLower());

        if (user != null && !user.Status.Equals("Deactivated", StringComparison.OrdinalIgnoreCase))
        {
            var (_, resetLink) = await _tokenService.CreateActionTokenAsync(_context, user.Id, "reset", expiryMinutes: 30);
            await _emailService.SendPasswordResetEmailAsync(user.Email, user.Name, resetLink);
        }
    }

    /// <summary>Validates a single-use reset/setup token, updates the password hash, invalidates the token, and revokes sessions.</summary>
    public async Task ResetPasswordAsync(ResetPasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Token) || string.IsNullOrWhiteSpace(request.NewPassword))
            throw new BusinessRuleException("Token and new password are required.");

        ValidatePasswordPolicy(request.NewPassword);

        var tokenHash = TokenService.HashToken(request.Token.Trim());
        var resetRecord = await _context.PasswordResetTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash);

        if (resetRecord == null || resetRecord.UsedAt != null || resetRecord.ExpiresAt <= DateTime.UtcNow || resetRecord.User == null)
            throw new BusinessRuleException("This reset link is invalid, expired, or has already been used.");

        if (!string.IsNullOrWhiteSpace(request.Email) &&
            !resetRecord.User.Email.Equals(request.Email.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException("This reset link does not match the provided email.");
        }

        if (resetRecord.User.Status.Equals("Deactivated", StringComparison.OrdinalIgnoreCase))
            throw new ForbiddenException("Your account is deactivated.");

        await using var tx = await _context.Database.BeginTransactionAsync();

        var hasher = new PasswordHasher<User>();
        resetRecord.User.PasswordHash = hasher.HashPassword(resetRecord.User, request.NewPassword);
        resetRecord.UsedAt = DateTime.UtcNow;

        var activeRefreshTokens = await _context.RefreshTokens
            .Where(rt => rt.UserId == resetRecord.UserId && rt.RevokedAt == null)
            .ToListAsync();
        foreach (var rt in activeRefreshTokens)
        {
            rt.RevokedAt = DateTime.UtcNow;
        }

        await _context.SaveChangesAsync();
        await _audit.LogForUserAsync(resetRecord.User.Id, resetRecord.User.Name, "Reset password", $"User {resetRecord.User.Id}");
        await tx.CommitAsync();
    }

    private async Task<AuthResponse> IssueTokenPairAsync(User user)
    {
        var (accessToken, accessExpiresAt) = _tokenService.GenerateAccessToken(user);
        var refreshTokenString = _tokenService.GenerateRefreshToken();
        int refreshDays = int.TryParse(_config["Jwt:RefreshTokenExpirationDays"], out var days) ? days : 7;

        _context.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid().ToString(),
            UserId = user.Id,
            Token = refreshTokenString,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(refreshDays)
        });
        await _context.SaveChangesAsync();

        return new AuthResponse
        {
            AccessToken = accessToken,
            RefreshToken = refreshTokenString,
            AccessTokenExpiresAt = accessExpiresAt,
            User = user.ToDto()
        };
    }

    private static void ValidatePasswordPolicy(string? password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < 6)
            throw new BusinessRuleException("New password must be at least 6 non-whitespace characters long.");
    }
}
