using System.Net;
using System.Net.Mail;
using Aqua.Data;
using Aqua.Models;

namespace Aqua.Services
{
    public interface IEmailSender
    {
        // Saves an in-app notification and (if SMTP is enabled) sends a real email.
        // The caller must call SaveChangesAsync() afterwards.
        Task NotifyAsync(User to, string type, string subject, string body, int? projectId = null);

        // Sends an email immediately (verification codes, test email). Returns an error or null.
        Task<string?> SendNowAsync(string toEmail, string subject, string body);
    }

    // FR-17: email notifications. SMTP settings come from App Management → Email.
    public class EmailSender : IEmailSender
    {
        private readonly AppDbContext _db;
        private readonly SettingsService _settings;
        private readonly ILogger<EmailSender> _logger;

        public EmailSender(AppDbContext db, SettingsService settings, ILogger<EmailSender> logger)
        {
            _db = db;
            _settings = settings;
            _logger = logger;
        }

        public bool Enabled => _settings.GetBool("SmtpEnabled");

        public async Task NotifyAsync(User to, string type, string subject, string body, int? projectId = null)
        {
            var notification = new Notification
            {
                UserId = to.Id,
                ProjectId = projectId,
                Type = type,
                ToEmail = to.Email,
                Subject = Cut(subject, 200),
                Body = Cut(body, 2000),
                CreatedAt = DateTime.Now
            };

            if (Enabled)
                notification.EmailSent = await SendNowAsync(to.Email, "[AQUA] " + subject, body) == null;

            _db.Notifications.Add(notification);
        }

        public async Task<string?> SendNowAsync(string toEmail, string subject, string body)
        {
            if (!Enabled)
                return "Email sending is switched off (App Management → Email).";
            try
            {
                using var client = new SmtpClient(_settings.Get("SmtpHost"), _settings.GetInt("SmtpPort", 587))
                {
                    EnableSsl = true,
                    Credentials = new NetworkCredential(_settings.Get("SmtpUser"), _settings.Get("SmtpPassword"))
                };
                using var message = new MailMessage
                {
                    From = new MailAddress(_settings.Get("SmtpFrom", "noreply@aqua.local"), _settings.Get("SystemName", "AQUA")),
                    Subject = subject,
                    Body = body
                };
                message.To.Add(toEmail);
                await client.SendMailAsync(message);
                return null;
            }
            catch (Exception ex)
            {
                // Email problems must never stop the main action
                _logger.LogWarning(ex, "Email to {Email} could not be sent.", toEmail);
                return ex.Message;
            }
        }

        private static string Cut(string s, int max) => s.Length > max ? s[..max] : s;
    }
}
