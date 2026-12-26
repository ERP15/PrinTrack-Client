using System.Net;
using System.Net.Mail;

namespace PrintTrack.Services
{
    public class EmailServices : IEmailServices
    {
        private const int MaxAttempts = 2;
        private readonly IConfiguration _configuration;
        private readonly ILogger<EmailServices> _logger;

        public EmailServices(IConfiguration configuration, ILogger<EmailServices> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        public async Task SendEmailAsync(string recipientEmail, string subject, string body)
        {
            var fromEmail = _configuration["EmailSettings:From"]?.Trim();
            var smtpServer = _configuration["EmailSettings:SmtpServer"]?.Trim();
            var portStr = _configuration["EmailSettings:Port"]?.Trim();
            var username = _configuration["EmailSettings:Username"]?.Trim();
            var rawPassword = _configuration["EmailSettings:Password"];
            var password = string.IsNullOrWhiteSpace(rawPassword)
                ? rawPassword
                : (smtpServer?.Contains("gmail.com", StringComparison.OrdinalIgnoreCase) == true
                    ? string.Concat(rawPassword.Where(c => !char.IsWhiteSpace(c)))
                    : rawPassword.Trim());

            // Validate configuration
            if (string.IsNullOrWhiteSpace(fromEmail) || string.IsNullOrWhiteSpace(smtpServer) ||
                string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                _logger.LogError("EmailSettings configuration is missing or incomplete. Check appsettings.json EmailSettings section.");
                throw new InvalidOperationException("Email configuration is not properly set up. Please configure EmailSettings in appsettings.json");
            }

            if (!int.TryParse(portStr, out int port))
            {
                _logger.LogError("EmailSettings:Port is not a valid integer. Current value: {Port}", portStr);
                throw new InvalidOperationException("SMTP port configuration is invalid.");
            }

            for (int attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                try
                {
                    using var message = new MailMessage(fromEmail, recipientEmail.Trim(), subject, body)
                    {
                        IsBodyHtml = true
                    };

                    using var client = new SmtpClient(smtpServer, port)
                    {
                        DeliveryMethod = SmtpDeliveryMethod.Network,
                        UseDefaultCredentials = false,
                        Credentials = new NetworkCredential(username, password),
                        EnableSsl = true,
                        Timeout = 30000 // 30 second timeout
                    };

                    // Prevent SmtpClient from reusing stale pooled connections closed by the SMTP server (e.g. Gmail)
                    client.ServicePoint.MaxIdleTime = 1;

                    await client.SendMailAsync(message);
                    _logger.LogInformation("Email sent successfully to {RecipientEmail}", recipientEmail);
                    return;
                }
                catch (SmtpException ex) when (attempt < MaxAttempts)
                {
                    _logger.LogWarning(ex,
                        "Transient SMTP error sending email to {RecipientEmail} (attempt {Attempt}/{MaxAttempts}). Retrying...",
                        recipientEmail, attempt, MaxAttempts);
                    await Task.Delay(500);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to send email to {RecipientEmail}. Error: {ErrorMessage}",
                        recipientEmail, ex.Message);
                    throw; // Re-throw so the caller knows it failed
                }
            }
        }
    }
}
