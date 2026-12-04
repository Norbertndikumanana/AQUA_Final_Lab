using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Aqua.Models
{
    // Table: Projects — the main entity
    public class Project
    {
        public int Id { get; set; }

        // Unique reference, e.g. P-12 (FR-07)
        [Required, StringLength(40)]
        [Display(Name = "Project number")]
        public string ReferenceNumber { get; set; } = string.Empty;

        [Required, StringLength(150)]
        public string Title { get; set; } = string.Empty;

        [StringLength(2000)]
        public string Description { get; set; } = string.Empty;

        public ProjectCategory Category { get; set; }

        // Location (Rwanda): Province -> District -> Sector
        [StringLength(50)] public string Province { get; set; } = string.Empty;
        [StringLength(50)] public string District { get; set; } = string.Empty;
        [StringLength(50)] public string Sector { get; set; } = string.Empty;

        [Column(TypeName = "numeric(18,2)")]
        public decimal? Budget { get; set; }

        public int? DurationMonths { get; set; }

        // Feedback due date (default: submission + 30 days)
        public DateTime DueDate { get; set; } = DateTime.Today.AddDays(30);

        // Optional external link instead of / in addition to the ZIP
        [StringLength(500)]
        public string? ProjectLink { get; set; }

        public ProjectStatus Status { get; set; } = ProjectStatus.Draft;

        // Intake choice of the Division Manager (null = not chosen yet)
        public ReviewMode? Mode { get; set; }

        // 1 for the first review, +1 every resubmission
        public int ReviewCycle { get; set; } = 1;

        // Owner (external company user)
        public int OrganizationId { get; set; }
        public User? Organization { get; set; }

        // Final decision reason (the one the company sees)
        [StringLength(1000)]
        public string? FinalReason { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime? SubmittedAt { get; set; }
        public DateTime? DecidedAt { get; set; }
        public DateTime UpdatedAt { get; set; } = DateTime.Now;

        public ICollection<ProjectReviewer> Reviewers { get; set; } = new List<ProjectReviewer>();
        public ICollection<ProjectDocument> Documents { get; set; } = new List<ProjectDocument>();
        public ICollection<ReviewDecision> Decisions { get; set; } = new List<ReviewDecision>();
        public ICollection<ProjectNote> Notes { get; set; } = new List<ProjectNote>();
        public ICollection<ActivityLog> Activities { get; set; } = new List<ActivityLog>();

        public static string BuildReference(int id) => $"P-{id}";

        public bool IsOverdue =>
            DueDate.Date < DateTime.Today &&
            (Status == ProjectStatus.Submitted || Status == ProjectStatus.InReview);
    }

    // Table: ProjectReviewers — the 1 or 2 reviewers assigned to a project
    public class ProjectReviewer
    {
        public int Id { get; set; }
        public int ProjectId { get; set; }
        public Project? Project { get; set; }
        public int ReviewerId { get; set; }
        public User? Reviewer { get; set; }
        public DateTime AssignedAt { get; set; } = DateTime.Now;
    }

    // Table: ReviewDecisions — internal (reviewer) and final (Division Manager) decisions
    public class ReviewDecision
    {
        public int Id { get; set; }
        public int ProjectId { get; set; }
        public Project? Project { get; set; }
        public int UserId { get; set; }
        public User? User { get; set; }

        public int Cycle { get; set; }
        public DecisionLevel Level { get; set; }
        public bool Approved { get; set; }

        [Required, StringLength(1000)]
        public string Reason { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }

    // Table: ProjectNotes — internal notes by reviewers / Division Manager
    public class ProjectNote
    {
        public int Id { get; set; }
        public int ProjectId { get; set; }
        public Project? Project { get; set; }
        public int UserId { get; set; }
        public User? User { get; set; }

        [Required, StringLength(1000)]
        public string Text { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}
