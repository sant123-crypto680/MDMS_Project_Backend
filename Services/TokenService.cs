using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.Tokens;

namespace MDMS_PRoject_Backend.Services;

/// <summary>
/// Helper service that creates signed JWT access tokens and random refresh tokens.
/// </summary>
public class TokenService
{
    private readonly IConfiguration _config;

    public TokenService(IConfiguration config)
    {
        _config = config;
    }

    /// <summary>
    /// Generates a short-lived JWT access token containing the user's ID, email, role, and zone.
    /// </summary>
    public (string Token, DateTime ExpiresAt) GenerateAccessToken(User user)
    {
        var jwtSection = _config.GetSection("Jwt");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSection["Key"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        int expiryMinutes = int.TryParse(jwtSection["AccessTokenExpirationMinutes"], out var mins) ? mins : 15;
        var expiresAt = DateTime.UtcNow.AddMinutes(expiryMinutes);

        // Minimal required claims only (avoid sensitive personal data like email/phone inside JWT)
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(ClaimTypes.NameIdentifier, user.Id),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(ClaimTypes.Name, user.Name),
            new(ClaimTypes.Role, user.Role) // Used by [Authorize(Roles = "...")]
        };

        if (!string.IsNullOrEmpty(user.ZoneId))
        {
            claims.Add(new Claim("ZoneId", user.ZoneId));
        }

        var token = new JwtSecurityToken(
            issuer: jwtSection["Issuer"],
            audience: jwtSection["Audience"],
            claims: claims,
            expires: expiresAt,
            signingCredentials: creds
        );

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }

    /// <summary>
    /// Generates a cryptographically secure random string to use as a refresh token.
    /// </summary>
    public string GenerateRefreshToken()
    {
        var randomBytes = new byte[64];
        using var rng = RandomNumberGenerator.Create();
        rng.GetBytes(randomBytes);
        return Convert.ToBase64String(randomBytes);
    }

    /// <summary>
    /// Creates a cryptographically random URL-safe token, persists its SHA-256 hash in PasswordResetTokens,
    /// and returns the raw token + full frontend link for email dispatch.
    /// </summary>
    public async Task<(string RawToken, string ActionLink)> CreateActionTokenAsync(
        ApplicationDbContext db,
        string userId,
        string purpose = "reset",
        int expiryMinutes = 30)
    {
        var rawBytes = RandomNumberGenerator.GetBytes(32);
        var rawToken = WebEncoders.Base64UrlEncode(rawBytes);

        db.PasswordResetTokens.Add(new PasswordResetToken
        {
            Id = Guid.NewGuid().ToString(),
            UserId = userId,
            TokenHash = HashToken(rawToken),
            Purpose = purpose,
            ExpiresAt = DateTime.UtcNow.AddMinutes(expiryMinutes),
            CreatedAt = DateTime.UtcNow
        });

        await db.SaveChangesAsync();

        var frontendBase = (_config["FrontendBaseUrl"] ?? "http://localhost:3000").TrimEnd('/');
        var link = $"{frontendBase}/reset-password/{rawToken}";
        return (rawToken, link);
    }

    public static string HashToken(string rawToken)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexString(bytes);
    }
}
