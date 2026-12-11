using System.Security.Cryptography;
using System.Text;
using DevHealth.Data;
using DevHealth.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DevHealth.Controllers
{
    public class AccountController : Controller
    {
        private readonly AppDbContext _context;
        private static readonly Dictionary<string, string> ResetCodes = new();
        private static readonly Dictionary<string, (string Question, string Answer)> SecuritySecrets = new();

        public AccountController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public IActionResult Login()
        {
            if (TempData["ResetQuestion"] is string q && !string.IsNullOrWhiteSpace(q))
            {
                ViewBag.SecurityQuestion = q;
            }
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string TcNo, string FullName, string Password)
        {
            var identifier = (TcNo ?? string.Empty).Trim();
            var normalizedName = (FullName ?? string.Empty).Trim();
            var rawPassword = Password ?? string.Empty;

            if (string.IsNullOrWhiteSpace(normalizedName) || string.IsNullOrWhiteSpace(rawPassword))
            {
                ViewBag.ErrorMessage = "Lütfen Ad Soyad ve şifrenizi eksiksiz girin.";
                return View();
            }

            var passwordHash = HashPassword(rawPassword);
            var lowerName = normalizedName.ToLower();
            var lowerIdentifier = identifier.ToLower();

            var patientByTc = !string.IsNullOrWhiteSpace(identifier)
                ? await _context.Patients
                    .Include(p => p.User)
                    .FirstOrDefaultAsync(p => p.TcNo == identifier)
                : null;

            User? matchedUser = null;

            if (patientByTc?.User != null &&
                patientByTc.User.FullName.ToLower() == lowerName &&
                patientByTc.User.PasswordHash == passwordHash)
            {
                matchedUser = patientByTc.User;
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(identifier))
                {
                    matchedUser = await _context.Users.FirstOrDefaultAsync(u =>
                        (u.Email.ToLower() == lowerIdentifier || u.FullName.ToLower() == lowerIdentifier) &&
                        u.FullName.ToLower() == lowerName &&
                        u.PasswordHash == passwordHash);

                    if (matchedUser == null)
                    {
                        matchedUser = await _context.Users.FirstOrDefaultAsync(u =>
                            u.Role.ToLower() == "doctor" &&
                            u.Email.ToLower() == lowerIdentifier &&
                            u.FullName.ToLower() == lowerName &&
                            u.PasswordHash == passwordHash);
                    }
                }

                if (matchedUser == null)
                {
                    matchedUser = await _context.Users.FirstOrDefaultAsync(u =>
                        u.FullName.ToLower() == lowerName &&
                        u.PasswordHash == passwordHash);
                }
            }

            if (matchedUser == null)
            {
                var existingByName = await _context.Users
                    .FirstOrDefaultAsync(u => u.FullName.ToLower() == lowerName);

                var existingByEmail = !string.IsNullOrWhiteSpace(lowerIdentifier)
                    ? await _context.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == lowerIdentifier)
                    : null;

                if (existingByName != null)
                {
                    ViewBag.ErrorMessage = $"'{existingByName.FullName}' adına kayıtlı hesap bulundu (Rol: {existingByName.Role}, E-posta: {existingByName.Email}), ancak girdiğiniz şifre veya kimlik/e-posta alanı eşleşmedi.";
                }
                else if (existingByEmail != null)
                {
                    ViewBag.ErrorMessage = $"'{existingByEmail.Email}' e-postasına kayıtlı hesap bulundu (Ad Soyad: {existingByEmail.FullName}, Rol: {existingByEmail.Role}), ancak Ad Soyad veya şifre eşleşmedi.";
                }
                else
                {
                    ViewBag.ErrorMessage = "Bilgiler eşleşmedi. Kayıtlı değilseniz 'Yeni Kayıt' sekmesinden hesap oluşturabilirsiniz.";
                }

                return View();
            }

            HttpContext.Session.SetInt32("UserId", matchedUser.Id);
            HttpContext.Session.SetString("UserFullName", matchedUser.FullName);
            HttpContext.Session.SetString("UserRole", matchedUser.Role);

            if (matchedUser.Role.ToLower() == "doctor")
            {
                return RedirectToAction("Index", "Doctor");
            }

            return RedirectToAction("Index", "Patient");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(
            string Role,
            string TcNo,
            string FullName,
            string ContactInfo,
            string Password,
            string ConfirmPassword,
            string SecurityQuestion,
            string SecurityAnswer)
        {
            var normalizedTc = (TcNo ?? string.Empty).Trim();
            var normalizedName = (FullName ?? string.Empty).Trim();
            var normalizedContact = (ContactInfo ?? string.Empty).Trim();
            var roleInput = (Role ?? string.Empty).Trim().ToLower();
            var normalizedRole = (roleInput == "doctor" || roleInput == "doktor") ? "Doctor" : "Patient";
            var normalizedQuestion = string.IsNullOrWhiteSpace(SecurityQuestion)
                ? "İlk evcil hayvanınızın veya çocukluk lakabınızın adı nedir?"
                : SecurityQuestion.Trim();
            var normalizedAnswer = (SecurityAnswer ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(normalizedName) ||
                string.IsNullOrWhiteSpace(normalizedContact) ||
                string.IsNullOrWhiteSpace(Password) ||
                string.IsNullOrWhiteSpace(normalizedAnswer))
            {
                ViewBag.ErrorMessage = "Kayıt için tüm zorunlu alanları doldurun.";
                return View("Login");
            }

            if (normalizedRole == "Patient" && normalizedTc.Length != 11)
            {
                ViewBag.ErrorMessage = "Hasta kaydı için 11 haneli T.C. Kimlik No girilmelidir.";
                return View("Login");
            }

            if (Password.Length < 6)
            {
                ViewBag.ErrorMessage = "Şifre en az 6 karakter olmalıdır.";
                return View("Login");
            }

            if (Password != ConfirmPassword)
            {
                ViewBag.ErrorMessage = "Şifre tekrarı uyuşmuyor.";
                return View("Login");
            }

            var emailValue = normalizedContact.Contains('@')
                ? normalizedContact
                : $"{(!string.IsNullOrWhiteSpace(normalizedTc) ? normalizedTc : Guid.NewGuid().ToString("N")[..8])}@devhealth.local";

            var existingUserWithEmail = await _context.Users
                .FirstOrDefaultAsync(u => u.Email.ToLower() == emailValue.ToLower());

            if (existingUserWithEmail != null)
            {
                ViewBag.ErrorMessage = $"'{emailValue}' iletişim adresi ile zaten kayıtlı bir {existingUserWithEmail.Role} hesabı ({existingUserWithEmail.FullName}) bulunuyor. Farklı bir e-posta/iletişim adresi girin veya mevcut hesapla giriş yapın.";
                return View("Login");
            }

            if (!string.IsNullOrWhiteSpace(normalizedTc) && await _context.Patients.AnyAsync(p => p.TcNo == normalizedTc))
            {
                ViewBag.ErrorMessage = "Bu T.C. Kimlik No ile zaten kayıtlı bir hasta bulunuyor.";
                return View("Login");
            }

            var user = new User
            {
                FullName = normalizedName,
                Email = emailValue,
                PasswordHash = HashPassword(Password),
                Role = normalizedRole,
                CreatedAt = DateTime.Now
            };

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            if (normalizedRole == "Doctor")
            {
                var defaultClinic = await _context.Clinics.FirstOrDefaultAsync();
                if (defaultClinic == null)
                {
                    defaultClinic = new Clinic
                    {
                        Name = "Genel Poliklinik",
                        Description = "Varsayılan klinik birimi"
                    };
                    _context.Clinics.Add(defaultClinic);
                    await _context.SaveChangesAsync();
                }

                var doctor = new Doctor
                {
                    UserId = user.Id,
                    ClinicId = defaultClinic.Id,
                    Title = "Dr."
                };
                _context.Doctors.Add(doctor);
            }
            else
            {
                var phoneValue = normalizedContact.Contains('@')
                    ? "05000000000"
                    : new string(normalizedContact.Where(char.IsDigit).Take(15).ToArray());

                if (string.IsNullOrWhiteSpace(phoneValue))
                {
                    phoneValue = "05000000000";
                }

                var patient = new Patient
                {
                    UserId = user.Id,
                    TcNo = normalizedTc.Length == 11 ? normalizedTc : "00000000000",
                    BirthDate = DateTime.Today.AddYears(-25),
                    PhoneNumber = phoneValue
                };
                _context.Patients.Add(patient);
            }

            await _context.SaveChangesAsync();

            var secretTuple = (normalizedQuestion, normalizedAnswer.ToLowerInvariant());
            SecuritySecrets[$"uid_{user.Id}"] = secretTuple;
            SecuritySecrets[user.Email.ToLowerInvariant()] = secretTuple;
            if (!string.IsNullOrWhiteSpace(normalizedTc))
            {
                SecuritySecrets[$"tc_{normalizedTc}"] = secretTuple;
            }

            var roleText = normalizedRole == "Doctor" ? "Doktor" : "Hasta";
            ViewBag.SuccessMessage = $"{roleText} kaydınız ({user.Email}) veritabanına eklendi. Giriş yapabilirsiniz.";
            return View("Login");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendResetCode(string TcNo, string FullName, string Channel)
        {
            var identifier = (TcNo ?? string.Empty).Trim();
            var normalizedName = (FullName ?? string.Empty).Trim();
            var lowerName = normalizedName.ToLower();
            var lowerIdentifier = identifier.ToLower();

            User? user = null;
            string? patientTc = null;

            if (!string.IsNullOrWhiteSpace(identifier))
            {
                var patient = await _context.Patients
                    .Include(p => p.User)
                    .FirstOrDefaultAsync(p => p.TcNo == identifier);

                if (patient?.User != null &&
                    (string.IsNullOrWhiteSpace(lowerName) || patient.User.FullName.ToLower() == lowerName))
                {
                    user = patient.User;
                    patientTc = patient.TcNo;
                }
            }

            if (user == null && !string.IsNullOrWhiteSpace(lowerIdentifier))
            {
                user = await _context.Users.FirstOrDefaultAsync(u =>
                    u.Email.ToLower() == lowerIdentifier &&
                    (string.IsNullOrWhiteSpace(lowerName) || u.FullName.ToLower() == lowerName));
            }

            if (user == null && !string.IsNullOrWhiteSpace(lowerName))
            {
                user = await _context.Users.FirstOrDefaultAsync(u => u.FullName.ToLower() == lowerName);
            }

            if (user == null)
            {
                ViewBag.ErrorMessage = "Girilen bilgilere ait kayıtlı kullanıcı bulunamadı.";
                return View("Login");
            }

            var code = RandomNumberGenerator.GetInt32(100000, 999999).ToString();
            ResetCodes[user.Email.ToLowerInvariant()] = code;

            string questionText = "Güvenlik sorunuz:";
            if (SecuritySecrets.TryGetValue($"uid_{user.Id}", out var uidSecret))
            {
                questionText = uidSecret.Question;
            }
            else if (!string.IsNullOrWhiteSpace(patientTc) && SecuritySecrets.TryGetValue($"tc_{patientTc}", out var tcSecret))
            {
                questionText = tcSecret.Question;
            }
            else if (SecuritySecrets.TryGetValue(user.Email.ToLowerInvariant(), out var emailSecret))
            {
                questionText = emailSecret.Question;
            }
            else
            {
                questionText = "Kayıtlı güvenlik cevabınızı girin (eski hesaplar için doğrulama kodu yeterlidir):";
            }

            ViewBag.SecurityQuestion = questionText;
            ViewBag.SuccessMessage = $"Doğrulama kodu ({Channel}): {code} — 2. adımda bu kodu, güvenlik cevabını ve yeni şifreni girerek şifreni güncelleyebilirsin.";
            return View("Login");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(
            string VerificationCode,
            string SecurityAnswer,
            string NewPassword,
            string ConfirmNewPassword)
        {
            var code = (VerificationCode ?? string.Empty).Trim();
            var answer = (SecurityAnswer ?? string.Empty).Trim().ToLowerInvariant();

            if (string.IsNullOrWhiteSpace(NewPassword) || NewPassword.Length < 6)
            {
                ViewBag.ErrorMessage = "Yeni şifre en az 6 karakter olmalıdır.";
                return View("Login");
            }

            if (NewPassword != ConfirmNewPassword)
            {
                ViewBag.ErrorMessage = "Yeni şifre ve şifre tekrarı eşleşmiyor.";
                return View("Login");
            }

            var matchedReset = ResetCodes.FirstOrDefault(kvp => kvp.Value == code);
            if (string.IsNullOrEmpty(matchedReset.Key))
            {
                ViewBag.ErrorMessage = "Doğrulama kodu geçersiz veya hatalı.";
                return View("Login");
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == matchedReset.Key.ToLower());
            if (user == null)
            {
                ViewBag.ErrorMessage = "Kullanıcı kaydı bulunamadı.";
                return View("Login");
            }

            var patient = await _context.Patients.FirstOrDefaultAsync(p => p.UserId == user.Id);
            (string Question, string Answer)? secret = null;

            if (SecuritySecrets.TryGetValue($"uid_{user.Id}", out var uidSec))
            {
                secret = uidSec;
            }
            else if (patient != null && !string.IsNullOrWhiteSpace(patient.TcNo) && SecuritySecrets.TryGetValue($"tc_{patient.TcNo}", out var tcSec))
            {
                secret = tcSec;
            }
            else if (SecuritySecrets.TryGetValue(user.Email.ToLowerInvariant(), out var emSec))
            {
                secret = emSec;
            }

            if (secret.HasValue)
            {
                ViewBag.SecurityQuestion = secret.Value.Question;
                if (string.IsNullOrWhiteSpace(answer) || answer != secret.Value.Answer)
                {
                    ViewBag.ErrorMessage = "Güvenlik cevabı hatalı. Lütfen kayıt sırasında belirlediğiniz cevabı girin.";
                    return View("Login");
                }
            }

            user.PasswordHash = HashPassword(NewPassword);
            await _context.SaveChangesAsync();

            ResetCodes.Remove(matchedReset.Key);
            ViewBag.SuccessMessage = "Şifreniz başarıyla güncellendi. Yeni şifrenizle giriş yapabilirsiniz.";
            return View("Login");
        }

        [HttpGet]
        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction("Login");
        }

        private static string HashPassword(string password)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(password));
            return Convert.ToHexString(bytes);
        }
    }
}