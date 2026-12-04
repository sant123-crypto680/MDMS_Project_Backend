using System.Text.Json.Serialization;

namespace MDMS_PRoject_Backend.Models;

/// <summary>
/// Stores long-lived refresh tokens in the database so users can get a new access token
/// without logging in again, and so sessions can be revoked on logout.
/// </summary>
public class RefreshToken
{
    public string Id { get; set; } = Guid.NewGuid().ToString(); // Unique record ID
    public string UserId { get; set; } = string.Empty;          // FK to Users.Id
    public string Token { get; set; } = string.Empty;           // Random refresh token string
    public DateTime ExpiresAt { get; set; }                     // UTC time when this refresh token expires
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;  // UTC time when this token was created
    public DateTime? RevokedAt { get; set; }                    // Null = active; set when logged out or rotated

    // Navigation property back to the user
    [JsonIgnore]
    public User? User { get; set; }
}
