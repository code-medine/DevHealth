using System.ComponentModel.DataAnnotations;

namespace DevHealth.Models
{
    public class Clinic
    {
        [Key]
        public int Id { get; set; }

        [Required, MaxLength(100)]
        public string Name { get; set; } = string.Empty; // Örn: Dahiliye, Göz, KBB

        public string Description { get; set; } = string.Empty;

        public ICollection<Doctor> Doctors { get; set; } = new List<Doctor>();
    }
}