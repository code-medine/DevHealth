using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DevHealth.Models
{
    public class Doctor
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int UserId { get; set; }
        [ForeignKey("UserId")]
        public User User { get; set; } = null!;

        [Required]
        public int ClinicId { get; set; }
        [ForeignKey("ClinicId")]
        public Clinic Clinic { get; set; } = null!;

        [Required, MaxLength(50)]
        public string Title { get; set; } = string.Empty; // Uzm. Dr., Prof. Dr. vb.

        public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
    }
}