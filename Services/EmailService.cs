using System.Net;
using System.Net.Mail;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;

namespace MDMS_PRoject_Backend.Services;

/// <summary>
/// Sends transactional onboarding and password-reset emails via SMTP when configured,
/// and records a safe preview in DevMailMessages in Development when SMTP is not configured.
/// Never logs secrets, passwords, or raw tokens to application logs.
/// </summary>
public class EmailService : IEmailService
{
    private readonly IConfiguration _config;
    private readonly ApplicationDbContext _context;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<EmailService> _logger;

    public EmailService(
        IConfiguration config,
        ApplicationDbContext context,
        IWebHostEnvironment env,
        ILogger<EmailService> logger)
    {
        _config = config;
        _context = context;
        _env = env;
        _logger = logger;
    }

    public async Task SendPasswordResetEmailAsync(string toEmail, string userName, string resetLink)
    {
        var subject = "MDMS — Reset Your Password";
        var body = $"""
            Hello {userName},

            We received a request to reset your MDMS account password.
            Please open the link below within 30 minutes to set a new password (single-use link):

            {resetLink}

            If you did not request this change, you can safely ignore this email.
            """;

        await DispatchAsync(toEmail, subject, body, resetLink, "password_reset");
    }

    public async Task SendAccountSetupEmailAsync(string toEmail, string userName, string role, string? zoneName, string setupLink)
    {
        var zoneLine = string.IsNullOrWhiteSpace(zoneName) ? string.Empty : $"Assigned Zone: {zoneName}\n";
        var subject = "MDMS — Welcome & Account Setup";
        var body = $"""
            Hello {userName},

            Your MDMS account has been created.
            Login Email: {toEmail}
            Role: {role}
            {zoneLine}
            For security, please set your password using this single-use setup link:

            {setupLink}
            """;

        await DispatchAsync(toEmail, subject, body, setupLink, "account_setup");
    }

    private async Task DispatchAsync(string toEmail, string subject, string body, string actionLink, string category)
    {
        var smtp = _config.GetSection("Smtp");
        var host = smtp["Host"];
        var fromAddress = smtp["FromAddress"] ?? "noreply@mdms.local";
        bool sentViaSmtp = false;

        if (!string.IsNullOrWhiteSpace(host))
        {
            try
            {
                int port = int.TryParse(smtp["Port"], out var p) ? p : 587;
                bool enableSsl = !bool.TryParse(smtp["EnableSsl"], out var ssl) || ssl;
                var username = smtp["Username"];
                var password = smtp["Password"];

                using var client = new SmtpClient(host, port) { EnableSsl = enableSsl };
                if (!string.IsNullOrWhiteSpace(username))
                {
                    client.Credentials = new NetworkCredential(username, password);
                }

                using var message = new MailMessage(fromAddress, toEmail, subject, body);
                await client.SendMailAsync(message);
                sentViaSmtp = true;
            }
            catch (Exception ex)
            {
                // Log only non-sensitive failure info
                _logger.LogWarning(ex, "SMTP delivery failed for category {Category}. Falling back to DevMailbox if in Development.", category);
            }
        }

        // In Development (or when SMTP is unconfigured), store preview for /api/DevMailbox
        if (_env.IsDevelopment() || !sentViaSmtp)
        {
            _context.DevMailMessages.Add(new DevMailMessage
            {
                Id = Guid.NewGuid().ToString(),
                ToEmail = toEmail,
                Subject = subject,
                Body = body,
                ActionLink = _env.IsDevelopment() ? actionLink : null,
                Category = category,
                SentViaSmtp = sentViaSmtp,
                CreatedAt = DateTime.UtcNow
            });
            await _context.SaveChangesAsync();
        }
    }
}
