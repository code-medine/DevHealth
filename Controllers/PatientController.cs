using DevHealth.Data;
using DevHealth.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DevHealth.Controllers
{
    public class PatientController : Controller
    {
        private readonly AppDbContext _context;

        public PatientController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            var role = HttpContext.Session.GetString("UserRole");

            if (userId == null)
            {
                return RedirectToAction("Login", "Account");
            }

            if (!string.Equals(role, "Patient", StringComparison.OrdinalIgnoreCase))
            {
                return RedirectToAction("Index", "Doctor");
            }

            var patient = await _context.Patients
                .Include(p => p.User)
                .FirstOrDefaultAsync(p => p.UserId == userId.Value);

            var clinics = await _context.Clinics
                .OrderBy(c => c.Name)
                .ToListAsync();

            var doctors = await _context.Doctors
                .Include(d => d.User)
                .Include(d => d.Clinic)
                .OrderBy(d => d.User.FullName)
                .ToListAsync();

            var appointments = patient != null
                ? await _context.Appointments
                    .Include(a => a.Doctor)
                        .ThenInclude(d => d.User)
                    .Include(a => a.Doctor)
                        .ThenInclude(d => d.Clinic)
                    .Include(a => a.Clinic)
                    .Include(a => a.Prescription)
                    .Where(a => a.PatientId == patient.Id)
                    .OrderByDescending(a => a.AppointmentDate)
                    .ToListAsync()
                : new List<Appointment>();

            var now = DateTime.Now;
            var upcomingReminders = appointments
                .Where(a =>
                    (a.Status == "Beklemede" || a.Status == "Onaylandı") &&
                    a.AppointmentDate > now &&
                    a.AppointmentDate <= now.AddHours(24))
                .OrderBy(a => a.AppointmentDate)
                .ToList();

            ViewBag.PatientName = HttpContext.Session.GetString("UserFullName") ?? patient?.User?.FullName ?? "Hasta";
            ViewBag.TcNo = patient?.TcNo ?? "-";
            ViewBag.PhoneNumber = patient?.PhoneNumber ?? "-";
            ViewBag.EmailAddress = patient?.User?.Email ?? "-";
            ViewBag.Clinics = clinics;
            ViewBag.Doctors = doctors;
            ViewBag.Appointments = appointments;
            ViewBag.UpcomingReminders = upcomingReminders;
            ViewBag.TotalAppointmentCount = appointments.Count;
            ViewBag.ActiveAppointmentCount = appointments.Count(a => a.Status == "Beklemede" || a.Status == "Onaylandı");

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateAppointment(int clinicId, int doctorId, DateTime appointmentDate, string? notes)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            var role = HttpContext.Session.GetString("UserRole");

            if (userId == null)
            {
                return RedirectToAction("Login", "Account");
            }

            if (!string.Equals(role, "Patient", StringComparison.OrdinalIgnoreCase))
            {
                return RedirectToAction("Index", "Doctor");
            }

            var patient = await _context.Patients.FirstOrDefaultAsync(p => p.UserId == userId.Value);
            if (patient == null)
            {
                TempData["PatientError"] = "Hasta profil kaydı bulunamadı.";
                return RedirectToAction(nameof(Index));
            }

            var clinic = await _context.Clinics.FirstOrDefaultAsync(c => c.Id == clinicId);
            if (clinic == null)
            {
                TempData["PatientError"] = "Geçerli bir klinik seçin.";
                return RedirectToAction(nameof(Index));
            }

            var doctor = await _context.Doctors
                .Include(d => d.User)
                .FirstOrDefaultAsync(d => d.Id == doctorId);

            if (doctor == null)
            {
                TempData["PatientError"] = "Geçerli bir hekim seçin.";
                return RedirectToAction(nameof(Index));
            }

            if (doctor.ClinicId != clinic.Id)
            {
                TempData["PatientError"] = "Seçilen hekim bu polikliniğe bağlı değil; lütfen uygun bir hekim seçin.";
                return RedirectToAction(nameof(Index));
            }

            if (appointmentDate == default || appointmentDate < DateTime.Now.AddMinutes(-1))
            {
                TempData["PatientError"] = "Geçmiş bir tarih veya saat için randevu oluşturamazsınız.";
                return RedirectToAction(nameof(Index));
            }

            var hasDoctorConflict = await _context.Appointments.AnyAsync(a =>
                a.DoctorId == doctor.Id &&
                a.Status != "İptal Edildi" &&
                a.AppointmentDate == appointmentDate);

            if (hasDoctorConflict)
            {
                TempData["PatientError"] = "Seçilen hekimin bu tarih ve saatte başka bir aktif randevusu bulunuyor.";
                return RedirectToAction(nameof(Index));
            }

            var cleanNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

            var appointment = new Appointment
            {
                PatientId = patient.Id,
                DoctorId = doctor.Id,
                ClinicId = clinic.Id,
                AppointmentDate = appointmentDate,
                Status = "Beklemede",
                Notes = cleanNotes
            };

            _context.Appointments.Add(appointment);
            await _context.SaveChangesAsync();

            TempData["PatientSuccess"] = $"{clinic.Name} biriminde {doctor.User.FullName} için {appointmentDate:dd.MM.yyyy HH:mm} tarihli randevunuz oluşturuldu. Randevudan 1 gün önce kayıtlı iletişim bilgilerinize hatırlatma bildirimi oluşturulacaktır.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelAppointment(int appointmentId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            var role = HttpContext.Session.GetString("UserRole");

            if (userId == null)
            {
                return RedirectToAction("Login", "Account");
            }

            if (!string.Equals(role, "Patient", StringComparison.OrdinalIgnoreCase))
            {
                return RedirectToAction("Index", "Doctor");
            }

            var patient = await _context.Patients.FirstOrDefaultAsync(p => p.UserId == userId.Value);
            if (patient == null)
            {
                TempData["PatientError"] = "Hasta profil kaydı bulunamadı.";
                return RedirectToAction(nameof(Index));
            }

            var appointment = await _context.Appointments
                .FirstOrDefaultAsync(a => a.Id == appointmentId && a.PatientId == patient.Id);

            if (appointment == null)
            {
                TempData["PatientError"] = "İlgili randevu bulunamadı.";
                return RedirectToAction(nameof(Index));
            }

            if (appointment.Status == "Tamamlandı")
            {
                TempData["PatientError"] = "Tamamlanmış bir randevu iptal edilemez.";
                return RedirectToAction(nameof(Index));
            }

            appointment.Status = "İptal Edildi";
            await _context.SaveChangesAsync();

            TempData["PatientSuccess"] = $"Randevu #{appointment.Id} iptal edildi.";
            return RedirectToAction(nameof(Index));
        }
    }
}