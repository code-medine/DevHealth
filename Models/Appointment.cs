using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DevHealth.Models
{
    public class Appointment
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int PatientId { get; set; }
        [ForeignKey("PatientId")]
        public Patient Patient { get; set; } = null!;

        [Required]
        public int DoctorId { get; set; }
        [ForeignKey("DoctorId")]
        public Doctor Doctor { get; set; } = null!;

        [Required]
        public int ClinicId { get; set; }
        [ForeignKey("ClinicId")]
        public Clinic Clinic { get; set; } = null!;

        [Required]
        public DateTime AppointmentDate { get; set; }

        [Required, MaxLength(30)]
        public string Status { get; set; } = "Beklemede";

        [MaxLength(300)]
        public string? Notes { get; set; }

        public DateTime? ReminderSentAt { get; set; }

        public Prescription? Prescription { get; set; }
    }
}