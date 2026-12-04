using System.ComponentModel.DataAnnotations;

namespace Aqua.Models
{
    // Table: Notifications — in-app copy of every email (FR-17)
    public class Notification
    {
        public int Id { get; set; }

        public int UserId { get; set; }
        public User? User { get; set; }

        // Project it is about (click-through)
        public int? ProjectId { get; set; }

        // submission | assignment | internal | decision | returned | account | message
        [StringLength(20)]
        public string Type { get; set; } = "info";

        [Required, StringLength(150)]
        public string ToEmail { get; set; } = string.Empty;

        [Required, StringLength(200)]
        public string Subject { get; set; } = string.Empty;

        [Required, StringLength(2000)]
        public string Body { get; set; } = string.Empty;

        public bool EmailSent { get; set; }
        public bool IsRead { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }

    // Table: Messages — direct messages between two users
    public class Message
    {
        public int Id { get; set; }

        public int SenderId { get; set; }
        public User? Sender { get; set; }

        public int RecipientId { get; set; }
        public User? Recipient { get; set; }

        [Required, StringLength(2000)]
        public string Body { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime? ReadAt { get; set; }
    }

    // Table: AppSettings — key/value settings edited in App Management
    public class AppSetting
    {
        [Key, StringLength(60)]
        public string Key { get; set; } = string.Empty;

        [StringLength(2000)]
        public string? Value { get; set; }
    }
}
