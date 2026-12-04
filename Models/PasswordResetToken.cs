using System.Text.Json.Serialization;

namespace MDMS_PRoject_Backend.Models;

/// <summary>
/// Single-use, time-limited token (stored hashed via SHA-256) for account setup and password reset links.
/// </summary>
public class PasswordResetToken
{
    public string Id { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty; // FK to User
    public string TokenHash { get; set; } = string.Empty;
    public string Purpose { get; set; } = "reset"; // "reset" or "setup"
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [JsonIgnore]
    public User? User { get; set; }
}
