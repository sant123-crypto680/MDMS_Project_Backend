namespace MDMS_PRoject_Backend.Services;

public interface IEmailService
{
    Task SendPasswordResetEmailAsync(string toEmail, string userName, string resetLink);
    Task SendAccountSetupEmailAsync(string toEmail, string userName, string role, string? zoneName, string setupLink);
}
