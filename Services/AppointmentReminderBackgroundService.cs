using DevHealth.Data;
using Microsoft.EntityFrameworkCore;

namespace DevHealth.Services
{
    public class AppointmentReminderBackgroundService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<AppointmentReminderBackgroundService> _logger;

        public AppointmentReminderBackgroundService(
            IServiceScopeFactory scopeFactory,
            ILogger<AppointmentReminderBackgroundService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("DevHealth 1 Gün Kala Randevu Hatırlatma Servisi başlatıldı.");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await CheckAndSendRemindersAsync(stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Randevu hatırlatma kontrolü sırasında hata oluştu.");
                }

                await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
            }
        }

        private async Task CheckAndSendRemindersAsync(CancellationToken stoppingToken)
        {
            using var scope = _scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var notificationService = scope.ServiceProvider.GetRequiredService<INotificationService>();

            var now = DateTime.Now;
            var tomorrow = now.AddHours(24);

            var dueAppointments = await dbContext.Appointments
                .Include(a => a.Patient)
                    .ThenInclude(p => p.User)
                .Include(a => a.Doctor)
                    .ThenInclude(d => d.User)
                .Include(a => a.Clinic)
                .Where(a =>
                    a.ReminderSentAt == null &&
                    (a.Status == "Beklemede" || a.Status == "Onaylandı") &&
                    a.AppointmentDate > now &&
                    a.AppointmentDate <= tomorrow)
                .ToListAsync(stoppingToken);

            var updatedCount = 0;

            foreach (var appointment in dueAppointments)
            {
                var patientName = appointment.Patient?.User?.FullName ?? "Sayın Hastamız";
                var email = appointment.Patient?.User?.Email;
                var phone = appointment.Patient?.PhoneNumber;
                var clinicName = appointment.Clinic?.Name ?? "Poliklinik";
                var doctorName = appointment.Doctor?.User?.FullName ?? "Hekim";

                var subject = "DevHealth - Yarınki Randevu Hatırlatması";
                var message =
                    $"Merhaba {patientName}, {appointment.AppointmentDate:dd.MM.yyyy HH:mm} tarihinde " +
                    $"{clinicName} ({doctorName}) için randevunuz bulunmaktadır. " +
                    $"Randevuya gelemeyecekseniz diğer hastalara yer açmak için lütfen Hasta Panelinden randevunuzu iptal ediniz.";

                await notificationService.SendAppointmentNotificationAsync(email, phone, subject, message);

                appointment.ReminderSentAt = DateTime.Now;
                updatedCount++;
            }

            if (updatedCount > 0)
            {
                await dbContext.SaveChangesAsync(stoppingToken);
                _logger.LogInformation("{Count} adet yaklaşan randevu için hatırlatma bildirimi işlendi.", updatedCount);
            }
        }
    }
}