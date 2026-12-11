namespace DevHealth.Services
{
    public interface INotificationService
    {
        Task SendEmailAsync(string toEmail, string subject, string body);
        Task SendSmsAsync(string phoneNumber, string message);
        Task SendAppointmentNotificationAsync(string? email, string? phoneNumber, string subject, string message);
    }
}