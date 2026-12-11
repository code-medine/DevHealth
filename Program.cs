using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using DevHealth.Data;
using DevHealth.Models;
using DevHealth.Services;

var builder = WebApplication.CreateBuilder(args);

// Veritabanı Bağlantısı (SQLite)
builder.Services.AddDbContext<AppDbContext>(options =>
    options
        .UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection"))
        .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning)));

// HTTP İstemcisi, E-posta/SMS Bildirim ve 1 Gün Kala Arka Plan Hatırlatma Servisleri
builder.Services.Configure<SmtpSettings>(builder.Configuration.GetSection("SmtpSettings"));
builder.Services.AddHttpClient();
builder.Services.AddSingleton<INotificationService, NotificationService>();
builder.Services.AddHostedService<AppointmentReminderBackgroundService>();

// Oturum (Session) Yönetimi
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(60);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
});

builder.Services.AddControllersWithViews();

var app = builder.Build();

static string HashDefaultPassword(string password)
{
    var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(password));
    return Convert.ToHexString(bytes);
}

// EF Core Migration Uygula ve Varsayılan Poliklinik/Hekimleri Otomatik Ekle
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    try
    {
        await dbContext.Database.MigrateAsync();

        var defaultClinics = new List<Clinic>
        {
            new Clinic { Name = "Genel Poliklinik", Description = "Genel sağlık taraması, ilk değerlendirme ve temel muayene birimi." },
            new Clinic { Name = "Dahiliye (İç Hastalıkları)", Description = "Yetişkinlerde sistemik hastalıklar, metabolik rahatsızlıklar ve genel dahili muayene." },
            new Clinic { Name = "Kardiyoloji", Description = "Kalp ve damar hastalıklarının tanı, takip ve tedavi birimi." },
            new Clinic { Name = "Göz Hastalıkları", Description = "Görme bozuklukları, retina, kornea ve göz sağlığı muayene birimi." },
            new Clinic { Name = "Kulak Burun Boğaz (KBB)", Description = "Kulak, burun, boğaz, sinüs ve baş-boyun bölgesi hastalıkları birimi." },
            new Clinic { Name = "Ortopedi ve Travmatoloji", Description = "Kemik, eklem, kas ve bağ dokusu rahatsızlıkları ile travma birimi." },
            new Clinic { Name = "Dermatoloji (Cildiye)", Description = "Deri, saç, tırnak hastalıkları ve alerjik cilt rahatsızlıkları birimi." },
            new Clinic { Name = "Nöroloji", Description = "Beyin, omurilik, periferik sinir sistemi ve baş ağrısı/migren birimi." },
            new Clinic { Name = "Çocuk Sağlığı ve Hastalıkları", Description = "Bebek, çocuk ve ergenlerin gelişim takibi ve hastalıkları birimi." },
            new Clinic { Name = "Kadın Hastalıkları ve Doğum", Description = "Kadın sağlığı, jinekolojik muayene ve gebelik takip birimi." },
            new Clinic { Name = "Genel Cerrahi", Description = "Cerrahi değerlendirme, yumuşak doku ve sindirim sistemi cerrahisi birimi." },
            new Clinic { Name = "Üroloji", Description = "Böbrek, idrar yolları ve üreme sistemi hastalıkları birimi." },
            new Clinic { Name = "Göğüs Hastalıkları", Description = "Akciğer, bronş ve solunum yolu hastalıkları muayene birimi." },
            new Clinic { Name = "Ruh Sağlığı ve Hastalıkları (Psikiyatri)", Description = "Psikolojik değerlendirme, stres, kaygı ve duygudurum desteği birimi." },
            new Clinic { Name = "Fizik Tedavi ve Rehabilitasyon", Description = "Kas-iskelet ağrıları, duruş bozuklukları ve rehabilitasyon birimi." },
            new Clinic { Name = "Enfeksiyon Hastalıkları", Description = "Bakteriyel, viral ve paraziter enfeksiyonların tanı ve tedavi birimi." }
        };

        var existingClinics = await dbContext.Clinics.ToListAsync();

        var missingClinics = defaultClinics
            .Where(dc => !existingClinics.Any(ec => string.Equals(ec.Name.Trim(), dc.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (missingClinics.Count > 0)
        {
            dbContext.Clinics.AddRange(missingClinics);
            await dbContext.SaveChangesAsync();
            existingClinics = await dbContext.Clinics.ToListAsync();
        }

        var clinicByName = existingClinics
            .GroupBy(c => c.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var defaultDoctorPasswordHash = HashDefaultPassword("123456");

        var defaultDoctors = new List<(string ClinicName, string Title, string FullName, string Email, string PasswordHash)>
        {
            ("Genel Poliklinik", "Dr.", "Ahmet Yılmaz", "genel.doktor@devhealth.local", defaultDoctorPasswordHash),
            ("Dahiliye (İç Hastalıkları)", "Uzm. Dr.", "Elif Demir", "dahiliye.doktor@devhealth.local", defaultDoctorPasswordHash),
            ("Kardiyoloji", "Uzm. Dr.", "Murat Kaya", "kardiyoloji.doktor@devhealth.local", defaultDoctorPasswordHash),
            ("Göz Hastalıkları", "Op. Dr.", "Zeynep Çelik", "goz.doktor@devhealth.local", defaultDoctorPasswordHash),
            ("Kulak Burun Boğaz (KBB)", "Op. Dr.", "Caner Şahin", "kbb.doktor@devhealth.local", defaultDoctorPasswordHash),
            ("Ortopedi ve Travmatoloji", "Op. Dr.", "Emre Aydın", "ortopedi.doktor@devhealth.local", defaultDoctorPasswordHash),
            ("Dermatoloji (Cildiye)", "Uzm. Dr.", "Selin Yıldız", "dermatoloji.doktor@devhealth.local", defaultDoctorPasswordHash),
            ("Nöroloji", "Uzm. Dr.", "Burak Arslan", "noroloji.doktor@devhealth.local", defaultDoctorPasswordHash),
            ("Çocuk Sağlığı ve Hastalıkları", "Uzm. Dr.", "Merve Koç", "cocuk.doktor@devhealth.local", defaultDoctorPasswordHash),
            ("Kadın Hastalıkları ve Doğum", "Op. Dr.", "Deniz Özkan", "kadin.doktor@devhealth.local", defaultDoctorPasswordHash),
            ("Genel Cerrahi", "Op. Dr.", "Hakan Yavuz", "cerrahi.doktor@devhealth.local", defaultDoctorPasswordHash),
            ("Üroloji", "Op. Dr.", "Kerem Doğan", "uroloji.doktor@devhealth.local", defaultDoctorPasswordHash),
            ("Göğüs Hastalıkları", "Uzm. Dr.", "Esra Polat", "gogus.doktor@devhealth.local", defaultDoctorPasswordHash),
            ("Ruh Sağlığı ve Hastalıkları (Psikiyatri)", "Uzm. Dr.", "Tolga Korkmaz", "psikiyatri.doktor@devhealth.local", defaultDoctorPasswordHash),
            ("Fizik Tedavi ve Rehabilitasyon", "Uzm. Dr.", "Buse Eren", "ftr.doktor@devhealth.local", defaultDoctorPasswordHash),
            ("Enfeksiyon Hastalıkları", "Uzm. Dr.", "Onur Güneş", "enfeksiyon.doktor@devhealth.local", defaultDoctorPasswordHash)
        };

        foreach (var item in defaultDoctors)
        {
            if (!clinicByName.TryGetValue(item.ClinicName, out var targetClinic))
            {
                continue;
            }

            var existingUser = await dbContext.Users
                .FirstOrDefaultAsync(u => u.Email.ToLower() == item.Email.ToLower());

            if (existingUser == null)
            {
                existingUser = new User
                {
                    FullName = item.FullName,
                    Email = item.Email,
                    PasswordHash = item.PasswordHash,
                    Role = "Doctor",
                    CreatedAt = DateTime.Now
                };
                dbContext.Users.Add(existingUser);
                await dbContext.SaveChangesAsync();
            }
            else if (existingUser.PasswordHash != item.PasswordHash)
            {
                existingUser.PasswordHash = item.PasswordHash;
                await dbContext.SaveChangesAsync();
            }

            var existingDoctor = await dbContext.Doctors
                .FirstOrDefaultAsync(d => d.UserId == existingUser.Id);

            if (existingDoctor == null)
            {
                dbContext.Doctors.Add(new Doctor
                {
                    UserId = existingUser.Id,
                    ClinicId = targetClinic.Id,
                    Title = item.Title
                });
                await dbContext.SaveChangesAsync();
            }
        }
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Veritabanı migration veya başlangıç verileri yüklenirken hata oluştu.");
        throw;
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

app.UseSession();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();