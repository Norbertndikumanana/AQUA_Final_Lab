using System.ComponentModel.DataAnnotations;

namespace Aqua.Models
{
    // Project life cycle:
    // DRAFT -> SUBMITTED -> IN_REVIEW -> APPROVED -> ARCHIVED
    //                                 -> REJECTED -> (resubmit) SUBMITTED
    public enum ProjectStatus
    {
        [Display(Name = "Draft")] Draft = 0,
        [Display(Name = "Submitted")] Submitted = 1,
        [Display(Name = "In Review")] InReview = 2,
        [Display(Name = "Approved")] Approved = 3,
        [Display(Name = "Rejected")] Rejected = 4,
        [Display(Name = "Archived")] Archived = 5
    }

    // The Division Manager's intake choice
    public enum ReviewMode
    {
        [Display(Name = "Reviewed by Division Manager")] Review = 0,
        [Display(Name = "Assigned to reviewers")] Assign = 1
    }

    public enum DecisionLevel
    {
        [Display(Name = "Internal")] Internal = 0,
        [Display(Name = "Final")] Final = 1
    }

    // Registration states
    public enum AccountStatus
    {
        [Display(Name = "Pending email verification")] PendingEmailVerification = 0,
        [Display(Name = "Pending admin review")] PendingAdminReview = 1,
        [Display(Name = "Active - first project required")] ActiveFirstProjectRequired = 2,
        [Display(Name = "Active")] Active = 3
    }

    public enum DocumentKind
    {
        [Display(Name = "ZIP package")] Zip = 0,
        [Display(Name = "Supporting document")] Supporting = 1
    }

    public enum ProjectCategory
    {
        [Display(Name = "Water Supply")] WaterSupply = 0,
        [Display(Name = "Sanitation")] Sanitation = 1,
        [Display(Name = "Irrigation")] Irrigation = 2,
        [Display(Name = "Environment")] Environment = 3,
        [Display(Name = "Education")] Education = 4,
        [Display(Name = "Health")] Health = 5,
        [Display(Name = "Infrastructure")] Infrastructure = 6,
        [Display(Name = "Other")] Other = 7
    }

    // The five base roles
    public static class Roles
    {
        public const string Admin = "Admin";
        public const string DivisionManager = "DivisionManager";
        public const string SuperReviewer = "SuperReviewer";
        public const string Reviewer = "Reviewer";
        public const string External = "External";

        public static readonly string[] Base = { Admin, DivisionManager, SuperReviewer, Reviewer, External };

        public static string Label(string role) => role switch
        {
            DivisionManager => "Division Manager",
            SuperReviewer => "Super Reviewer",
            External => "External Company",
            _ => role
        };
    }

    // Everything a user can do is a permission. Roles are sets of permissions.
    public static class Permissions
    {
        public const string ViewAllProjects = "ViewAllProjects";
        public const string SubmitProjects = "SubmitProjects";
        public const string AssignReviewer = "AssignReviewer";
        public const string Review = "Review";
        public const string FinalDecision = "FinalDecision";   // GLOBAL_DECISION
        public const string AddNotes = "AddNotes";
        public const string ManageUsers = "ManageUsers";
        public const string UpdateRoles = "UpdateRoles";
        public const string DeleteProjects = "DeleteProjects";
        public const string ChangePassword = "ChangePassword";
        public const string ViewReports = "ViewReports";
        public const string ManageBranding = "ManageBranding";

        // Order + labels for the role editor
        public static readonly (string Key, string Label, string Module)[] All =
        {
            (ViewAllProjects, "View all projects", "Projects"),
            (SubmitProjects, "Submit projects", "Projects"),
            (DeleteProjects, "Delete projects", "Projects"),
            (AssignReviewer, "Assign reviewer", "Review"),
            (Review, "Review (internal decision)", "Review"),
            (FinalDecision, "Final approve / reject", "Review"),
            (AddNotes, "Add notes", "Review"),
            (ViewReports, "View reports", "Reports"),
            (ManageUsers, "Manage users", "Administration"),
            (UpdateRoles, "Update roles", "Administration"),
            (ManageBranding, "Manage branding & settings", "Administration"),
            (ChangePassword, "Change own password", "Account")
        };

        public static string Label(string key) => All.FirstOrDefault(p => p.Key == key).Label ?? key;

        // Default permissions of the base roles (fixed)
        public static readonly Dictionary<string, string[]> BaseRoles = new()
        {
            [Roles.Admin] = new[] { ViewAllProjects, AssignReviewer, DeleteProjects, ViewReports, ManageUsers, UpdateRoles, ManageBranding, ChangePassword },
            [Roles.DivisionManager] = new[] { ViewAllProjects, AssignReviewer, Review, FinalDecision, AddNotes, ViewReports, ChangePassword },
            [Roles.SuperReviewer] = new[] { ViewAllProjects, ViewReports, ChangePassword },
            [Roles.Reviewer] = new[] { Review, AddNotes, ChangePassword },
            [Roles.External] = new[] { SubmitProjects, ChangePassword }
        };
    }
}
