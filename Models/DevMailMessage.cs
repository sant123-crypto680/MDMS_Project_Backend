namespace MDMS_PRoject_Backend.Models;

/// <summary>
/// Development mailbox preview record when SMTP is not configured locally.
/// Allows testing account setup and password reset links via /api/DevMailbox in Development.
/// </summary>
public class DevMailMessage
{
    public string Id { get; set; } = string.Empty;
    public string ToEmail { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string? ActionLink { get; set; }
    public string Category { get; set; } = "general"; // "account_setup" or "password_reset"
    public bool SentViaSmtp { get; set; } = false;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
