using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DevHealth.Models
{
    public class Prescription
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int AppointmentId { get; set; }
        [ForeignKey("AppointmentId")]
        public Appointment Appointment { get; set; } = null!;

        [Required]
        [StringLength(250)]
        public string Diagnosis { get; set; } = string.Empty; // Teşhis / Tanı

        [Required]
        [StringLength(500)]
        public string Medicines { get; set; } = string.Empty; // İlaç listesi

        [StringLength(400)]
        public string? Notes { get; set; } // Hekim kullanım / kontrol notu

        public DateTime IssuedDate { get; set; } = DateTime.Now;
    }
}