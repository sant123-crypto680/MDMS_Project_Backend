namespace MDMS_PRoject_Backend.Models;

// Request body for POST /api/Auth/login
public class LoginRequest
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty; // Plain-text password sent by client (verified against PasswordHash)
    public string Role { get; set; } = string.Empty;     // Expected role: enterprise, zone_admin, or end_user
}
