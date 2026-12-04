using System.ComponentModel.DataAnnotations;

namespace Aqua.Models
{
    // Table: ActivityLogs — history of important actions (FR-20)
    public class ActivityLog
    {
        public int Id { get; set; }

        public int? ProjectId { get; set; }
        public Project? Project { get; set; }

        public int? UserId { get; set; }
        public User? User { get; set; }

        [Required, StringLength(100)]
        public string Action { get; set; } = string.Empty;

        [StringLength(500)]
        public string? Details { get; set; }

        [Display(Name = "Date")]
        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}
