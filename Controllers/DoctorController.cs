using DevHealth.Data;
using DevHealth.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DevHealth.Controllers
{
    public class DoctorController : Controller
    {
        private readonly AppDbContext _context;

        public DoctorController(AppDbContext context)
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

            if (!string.Equals(role, "Doctor", StringComparison.OrdinalIgnoreCase))
            {
                return RedirectToAction("Index", "Patient");
            }

            var doctor = await _context.Doctors
                .Include(d => d.User)
                .Include(d => d.Clinic)
                .FirstOrDefaultAsync(d => d.UserId == userId.Value);

            var totalPatients = await _context.Patients.CountAsync();
            var totalAppointments = await _context.Appointments.CountAsync();

            var doctorAppointments = doctor != null
                ? await _context.Appointments
                    .Include(a => a.Patient)
                        .ThenInclude(p => p.User)
                    .Include(a => a.Doctor)
                        .ThenInclude(d => d.Clinic)
                    .Include(a => a.Clinic)
                    .Include(a => a.Prescription)
                    .Where(a => a.DoctorId == doctor.Id)
                    .OrderByDescending(a => a.AppointmentDate)
                    .ToListAsync()
                : new List<Appointment>();

            ViewBag.DoctorName = HttpContext.Session.GetString("UserFullName") ?? doctor?.User?.FullName ?? "Doktor";
            ViewBag.TitleText = doctor?.Title ?? "Dr.";
            ViewBag.ClinicName = doctor?.Clinic?.Name ?? "Genel Poliklinik";
            ViewBag.TotalPatients = totalPatients;
            ViewBag.TotalAppointments = totalAppointments;
            ViewBag.DoctorAppointmentCount = doctorAppointments.Count;
            ViewBag.PendingAppointmentCount = doctorAppointments.Count(a => a.Status == "Beklemede" || a.Status == "Onaylandı");
            ViewBag.DoctorAppointments = doctorAppointments;

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateAppointmentStatus(int appointmentId, string status)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            var role = HttpContext.Session.GetString("UserRole");

            if (userId == null)
            {
                return RedirectToAction("Login", "Account");
            }

            if (!string.Equals(role, "Doctor", StringComparison.OrdinalIgnoreCase))
            {
                return RedirectToAction("Index", "Patient");
            }

            var allowedStatuses = new[] { "Beklemede", "Onaylandı", "Tamamlandı", "İptal Edildi" };
            if (!allowedStatuses.Contains(status))
            {
                TempData["DoctorError"] = "Geçersiz randevu durumu seçildi.";
                return RedirectToAction(nameof(Index));
            }

            var doctor = await _context.Doctors.FirstOrDefaultAsync(d => d.UserId == userId.Value);
            if (doctor == null)
            {
                TempData["DoctorError"] = "Hekim profili bulunamadı.";
                return RedirectToAction(nameof(Index));
            }

            var appointment = await _context.Appointments
                .FirstOrDefaultAsync(a => a.Id == appointmentId && a.DoctorId == doctor.Id);

            if (appointment == null)
            {
                TempData["DoctorError"] = "İlgili randevu kaydı bulunamadı.";
                return RedirectToAction(nameof(Index));
            }

            appointment.Status = status;
            await _context.SaveChangesAsync();

            TempData["DoctorSuccess"] = $"Randevu #{appointment.Id} durumu '{status}' olarak güncellendi.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SavePrescription(int appointmentId, string diagnosis, string medicines, string? notes)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            var role = HttpContext.Session.GetString("UserRole");

            if (userId == null)
            {
                return RedirectToAction("Login", "Account");
            }

            if (!string.Equals(role, "Doctor", StringComparison.OrdinalIgnoreCase))
            {
                return RedirectToAction("Index", "Patient");
            }

            var cleanDiagnosis = (diagnosis ?? string.Empty).Trim();
            var cleanMedicines = (medicines ?? string.Empty).Trim();
            var cleanNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

            if (string.IsNullOrWhiteSpace(cleanDiagnosis) || string.IsNullOrWhiteSpace(cleanMedicines))
            {
                TempData["DoctorError"] = "Reçete oluşturmak için tanı ve ilaç alanlarını doldurun.";
                return RedirectToAction(nameof(Index));
            }

            var doctor = await _context.Doctors.FirstOrDefaultAsync(d => d.UserId == userId.Value);
            if (doctor == null)
            {
                TempData["DoctorError"] = "Hekim profili bulunamadı.";
                return RedirectToAction(nameof(Index));
            }

            var appointment = await _context.Appointments
                .Include(a => a.Prescription)
                .FirstOrDefaultAsync(a => a.Id == appointmentId && a.DoctorId == doctor.Id);

            if (appointment == null)
            {
                TempData["DoctorError"] = "Seçilen randevu kaydı bulunamadı.";
                return RedirectToAction(nameof(Index));
            }

            if (appointment.Prescription != null)
            {
                appointment.Prescription.Diagnosis = cleanDiagnosis;
                appointment.Prescription.Medicines = cleanMedicines;
                appointment.Prescription.Notes = cleanNotes;
                appointment.Prescription.IssuedDate = DateTime.Now;
            }
            else
            {
                var prescription = new Prescription
                {
                    AppointmentId = appointment.Id,
                    Diagnosis = cleanDiagnosis,
                    Medicines = cleanMedicines,
                    Notes = cleanNotes,
                    IssuedDate = DateTime.Now
                };
                _context.Prescriptions.Add(prescription);
            }

            appointment.Status = "Tamamlandı";
            await _context.SaveChangesAsync();

            TempData["DoctorSuccess"] = $"Randevu #{appointment.Id} için reçete kaydedildi ve muayene 'Tamamlandı' olarak işaretlendi.";
            return RedirectToAction(nameof(Index));
        }
    }
}