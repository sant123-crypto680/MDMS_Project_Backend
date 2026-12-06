namespace MDMS_PRoject_Backend.Models.DTOs;

// Request body for POST /api/Auth/refresh and POST /api/Auth/logout
public class RefreshTokenRequest
{
    public string RefreshToken { get; set; } = string.Empty;
}

// Response returned on successful login or token refresh
// Note: RefreshToken is NOT returned in JSON; it is sent only via HttpOnly cookie.
public class AuthResponse
{
    public string AccessToken { get; set; } = string.Empty;
    public DateTime AccessTokenExpiresAt { get; set; }
    public User? User { get; set; }
}

// PHASE 2: Request body for POST /api/Auth/change-password
public class ChangePasswordRequest
{
    public string CurrentPassword { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}
