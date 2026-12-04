using System.ComponentModel.DataAnnotations;

namespace Aqua.Models
{
    // Table: ProjectDocuments — ZIP package and supporting documents (FR-05)
    public class ProjectDocument
    {
        public int Id { get; set; }

        public int ProjectId { get; set; }
        public Project? Project { get; set; }

        public DocumentKind Kind { get; set; } = DocumentKind.Supporting;

        [Required, StringLength(255)]
        public string FileName { get; set; } = string.Empty;          // original name

        [Required, StringLength(100)]
        public string StoredFileName { get; set; } = string.Empty;    // unique name on disk

        [Required, StringLength(100)]
        public string ContentType { get; set; } = "application/octet-stream";

        public long FileSize { get; set; }

        public int? UploadedById { get; set; }
        public User? UploadedBy { get; set; }

        public DateTime UploadedAt { get; set; } = DateTime.Now;
    }
}
