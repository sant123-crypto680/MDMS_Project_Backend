using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using MDMS_PRoject_Backend.Models;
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

        // Claims are embedded inside the JWT so middleware knows who the user is and what role they have
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Email, user.Email),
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
}
