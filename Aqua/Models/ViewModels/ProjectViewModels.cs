using System.ComponentModel.DataAnnotations;
using Aqua.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Aqua.Models.ViewModels
{
    // New Project / Edit Project form (FR-04, FR-05, FR-06, FR-08)
    public class ProjectFormViewModel
    {
        public int Id { get; set; }

        [BindNever] public string? ReferenceNumber { get; set; }
        [BindNever] public ProjectStatus Status { get; set; } = ProjectStatus.Draft;

        [Required(ErrorMessage = "Project title is required.")]
        [StringLength(150, MinimumLength = 5, ErrorMessage = "Title must be between 5 and 150 characters.")]
        [Display(Name = "Project title")]
        public string? Title { get; set; }

        [Required(ErrorMessage = "Category is required.")]
        public ProjectCategory? Category { get; set; }

        [Required(ErrorMessage = "Description is required.")]
        [StringLength(2000, MinimumLength = 20, ErrorMessage = "Description must be between 20 and 2000 characters.")]
        public string? Description { get; set; }

        [Required(ErrorMessage = "Province is required.")]
        public string? Province { get; set; }

        [Required(ErrorMessage = "District is required.")]
        public string? District { get; set; }

        [Required(ErrorMessage = "Sector is required.")]
        [StringLength(50)]
        public string? Sector { get; set; }

        [Range(typeof(decimal), "0", "100000000000", ErrorMessage = "Budget must be a positive amount.")]
        [Display(Name = "Estimated budget (RWF)")]
        public decimal? Budget { get; set; }

        [Range(1, 120, ErrorMessage = "Duration must be between 1 and 120 months.")]
        [Display(Name = "Duration (months)")]
        public int? DurationMonths { get; set; }

        [Required(ErrorMessage = "Due date is required.")]
        [DataType(DataType.Date)]
        [Display(Name = "Feedback due date")]
        public DateTime? DueDate { get; set; } = DateTime.Today.AddDays(30);

        [StringLength(500)]
        [Url(ErrorMessage = "Enter a valid http(s) link.")]
        [Display(Name = "Project link")]
        public string? ProjectLink { get; set; }

        [Display(Name = "ZIP package")]
        public IFormFile? ZipFile { get; set; }

        [Display(Name = "Supporting documents")]
        public List<IFormFile>? Files { get; set; }

        // "draft" or "submit"
        public string? Intent { get; set; }

        [BindNever] public List<ProjectDocument> ExistingDocuments { get; set; } = new();
        [BindNever] public List<string> Missing { get; set; } = new();

        public static ProjectFormViewModel FromProject(Project p) => new()
        {
            Id = p.Id,
            ReferenceNumber = p.ReferenceNumber,
            Status = p.Status,
            Title = p.Title,
            Category = p.Category,
            Description = p.Description,
            Province = p.Province,
            District = p.District,
            Sector = p.Sector,
            Budget = p.Budget,
            DurationMonths = p.DurationMonths,
            DueDate = p.DueDate,
            ProjectLink = p.ProjectLink,
            ExistingDocuments = p.Documents.OrderBy(d => d.Kind).ThenBy(d => d.UploadedAt).ToList()
        };

        public void CopyTo(Project p)
        {
            p.Title = Title!.Trim();
            p.Category = Category!.Value;
            p.Description = Description!.Trim();
            p.Province = Province!.Trim();
            p.District = District!.Trim();
            p.Sector = Sector!.Trim();
            p.Budget = Budget;
            p.DurationMonths = DurationMonths;
            p.DueDate = DueDate!.Value.Date;
            p.ProjectLink = string.IsNullOrWhiteSpace(ProjectLink) ? null : ProjectLink.Trim();
        }
    }

    // FR-19 search & filter
    public class ProjectFilterViewModel
    {
        public string? Search { get; set; }
        public ProjectStatus? Status { get; set; }
        public ProjectCategory? Category { get; set; }
        public int? OrganizationId { get; set; }

        [BindNever] public List<Project> Results { get; set; } = new();
        [BindNever] public Dictionary<ProjectStatus, int> StatusCounts { get; set; } = new();
        [BindNever] public int Total { get; set; }
        [BindNever] public SelectList? Organizations { get; set; }
        [BindNever] public List<User> Reviewers { get; set; } = new();
    }

    // Everything the Project Detail page needs
    public class ProjectDetailsViewModel
    {
        public Project Project { get; set; } = null!;
        public WorkflowState Flow { get; set; } = null!;
        public List<ReviewDecision> CycleDecisions { get; set; } = new();   // this review cycle
        public List<ReviewDecision> AllDecisions { get; set; } = new();
        public List<ActivityLog> Timeline { get; set; } = new();
        public List<User> Reviewers { get; set; } = new();                  // for the assign modal
    }

    public class ChartSlice
    {
        public string Label { get; set; } = string.Empty;
        public int Value { get; set; }
        public string Tone { get; set; } = "accent";
    }

    public class StatCardModel
    {
        public string Label { get; set; } = string.Empty;
        public string Value { get; set; } = "0";
        public string Icon { get; set; } = "folder";
        public string Tone { get; set; } = "accent";
        public string? Hint { get; set; }
        public string? Href { get; set; }
        public bool Active { get; set; }
    }

    public class StaffRow
    {
        public int UserId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public int Assigned { get; set; }
        public int Decided { get; set; }
        public int Pending => Math.Max(0, Assigned - Decided);
        public int Rate => Assigned == 0 ? 0 : (int)Math.Round(Decided * 100.0 / Assigned);
    }

    // FR-18 dashboard
    public class DashboardViewModel
    {
        public Dictionary<ProjectStatus, int> StatusCounts { get; set; } = new();
        public int Total { get; set; }
        public List<Project> MyProjects { get; set; } = new();
        public List<Project> NeedsChoice { get; set; } = new();
        public List<Project> AwaitingFinal { get; set; } = new();
        public List<Project> InReview { get; set; } = new();
        public List<Project> Returned { get; set; } = new();
        public HashSet<int> DecidedByMe { get; set; } = new();
        public List<StaffRow> Staff { get; set; } = new();
        public List<User> PendingRegistrations { get; set; } = new();
        public int ActiveUsers { get; set; }
        public int DisabledUsers { get; set; }
        public List<ChartSlice> Monthly { get; set; } = new();
        public List<ActivityLog> Recent { get; set; } = new();

        public int Count(ProjectStatus s) => StatusCounts.TryGetValue(s, out var n) ? n : 0;
    }

    // Reviews page: three queues + decided table
    public class ReviewsViewModel
    {
        public List<Project> NeedsChoice { get; set; } = new();
        public List<Project> MyInternal { get; set; } = new();
        public List<Project> MyReviewMode { get; set; } = new();   // DM in REVIEW mode
        public List<Project> AwaitingFinal { get; set; } = new();
        public List<Project> InReviewReadOnly { get; set; } = new(); // super reviewer / admin oversight
        public List<Project> Decided { get; set; } = new();
        public Dictionary<int, List<ReviewDecision>> CycleDecisions { get; set; } = new();
        public HashSet<int> DecidedByMe { get; set; } = new();
        public List<User> Reviewers { get; set; } = new();
    }

    public class LandingViewModel
    {
        public string BoardName { get; set; } = string.Empty;
        public string? HeroImage { get; set; }
        public int Projects { get; set; }
        public int Approved { get; set; }
    }

    // FR-20 reports
    public class ReportViewModel
    {
        public string Range { get; set; } = "30";
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public ProjectStatus? Status { get; set; }
        public ProjectCategory? Category { get; set; }
        public int? OrganizationId { get; set; }
        public string RangeSummary { get; set; } = string.Empty;
        public SelectList? Organizations { get; set; }
        public List<Project> Projects { get; set; } = new();

        public int Total => Projects.Count;
        public int Approved => Projects.Count(p => p.Status == ProjectStatus.Approved || p.Status == ProjectStatus.Archived);
        public int Rejected => Projects.Count(p => p.Status == ProjectStatus.Rejected);
        public int UnderReview => Projects.Count(p => p.Status == ProjectStatus.Submitted || p.Status == ProjectStatus.InReview);
        public int ApprovalRate => Approved + Rejected == 0 ? 0 : (int)Math.Round(Approved * 100.0 / (Approved + Rejected));
        public double AvgTurnaroundDays
        {
            get
            {
                var done = Projects.Where(p => p.SubmittedAt.HasValue && p.DecidedAt.HasValue).ToList();
                return done.Count == 0 ? 0 : Math.Round(done.Average(p => (p.DecidedAt!.Value - p.SubmittedAt!.Value).TotalDays), 1);
            }
        }
    }
}
