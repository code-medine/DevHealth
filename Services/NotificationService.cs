using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace DevHealth.Services
{
    public class SmtpSettings
    {
        public string Host { get; set; } = "smtp.gmail.com";
        public int Port { get; set; } = 587;
        public bool EnableSsl { get; set; } = true;
        public string SenderEmail { get; set; } = string.Empty;
        public string SenderName { get; set; } = "DevHealth";
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    public class NotificationService : INotificationService
    {
        private readonly SmtpSettings _smtp;
        private readonly ILogger<NotificationService> _logger;

        public NotificationService(IOptions<SmtpSettings> smtpOptions, ILogger<NotificationService> logger)
        {
            _smtp = smtpOptions.Value;
            _logger = logger;
        }

        public async Task SendEmailAsync(string to, string subject, string body)
        {
            if (string.IsNullOrWhiteSpace(to) || to.EndsWith("@devhealth.local", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("Geçerli bir e-posta adresi bulunamadığı için e-posta gönderimi atlandı: {Email}", to ?? "-");
                return;
            }

            if (string.IsNullOrWhiteSpace(_smtp.Host) || string.IsNullOrWhiteSpace(_smtp.Username) || string.IsNullOrWhiteSpace(_smtp.Password))
            {
                _logger.LogWarning("SMTP ayarları tanımlanmadığı için e-posta gönderimi atlandı. E-posta: {Email}", to);
                return;
            }

            var fromAddress = string.IsNullOrWhiteSpace(_smtp.SenderEmail) ? _smtp.Username : _smtp.SenderEmail;

            using var mailMessage = new MailMessage
            {
                From = new MailAddress(fromAddress, _smtp.SenderName),
                Subject = subject,
                Body = body,
                IsBodyHtml = false
            };
            mailMessage.To.Add(to);

            using var smtpClient = new SmtpClient(_smtp.Host, _smtp.Port)
            {
                EnableSsl = _smtp.EnableSsl,
                Credentials = new NetworkCredential(_smtp.Username, _smtp.Password)
            };

            await smtpClient.SendMailAsync(mailMessage);
            _logger.LogInformation("Randevu hatırlatma e-postası gönderildi -> {Email}", to);
        }

        public Task SendSmsAsync(string phone, string message)
        {
            _logger.LogInformation("SMS bildirimi kaydedildi | Telefon: {Phone} | Mesaj: {Message}", phone ?? "-", message);
            return Task.CompletedTask;
        }

        public async Task SendAppointmentNotificationAsync(string? email, string? phone, string subject, string message)
        {
            if (!string.IsNullOrWhiteSpace(phone))
            {
                await SendSmsAsync(phone, message);
            }

            if (!string.IsNullOrWhiteSpace(email))
            {
                await SendEmailAsync(email, subject, message);
            }
        }
    }
}