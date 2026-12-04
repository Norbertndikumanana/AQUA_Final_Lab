using System.ComponentModel.DataAnnotations;

namespace Aqua.Models
{
    // Table: Users — every account (external companies and internal staff)
    public class User
    {
        public int Id { get; set; }

        [Required, StringLength(100)]
        [Display(Name = "Full name")]
        public string FullName { get; set; } = string.Empty;

        [Required, EmailAddress, StringLength(150)]
        public string Email { get; set; } = string.Empty;

        [Required]
        public string PasswordHash { get; set; } = string.Empty;

        // Name of an AppRole (base or custom)
        [Required, StringLength(50)]
        public string Role { get; set; } = Roles.External;

        [StringLength(150)]
        [Display(Name = "Organization")]
        public string? OrganizationName { get; set; }

        [StringLength(20)]
        [Display(Name = "Phone number")]
        public string? PhoneNumber { get; set; }

        public AccountStatus AccountStatus { get; set; } = AccountStatus.Active;

        // false = disabled by an admin
        public bool IsActive { get; set; } = true;

        // Email verification (6-digit code)
        [StringLength(10)] public string? EmailCode { get; set; }
        public DateTime? EmailCodeExpires { get; set; }

        // Two-step sign in by email (MFA)
        public bool MfaEnabled { get; set; }
        [StringLength(10)] public string? MfaCode { get; set; }
        public DateTime? MfaCodeExpires { get; set; }

        // Lockout after too many wrong passwords
        public int FailedLogins { get; set; }
        public DateTime? LockoutUntil { get; set; }

        [StringLength(5)] public string Language { get; set; } = "en";

        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime? LastLoginAt { get; set; }

        public ICollection<Project> SubmittedProjects { get; set; } = new List<Project>();
        public ICollection<ProjectReviewer> Assignments { get; set; } = new List<ProjectReviewer>();
        public ICollection<UserPermission> PermissionOverrides { get; set; } = new List<UserPermission>();
    }

    // Table: AppRoles — base roles (fixed) and custom roles built from permission checkboxes
    public class AppRole
    {
        public int Id { get; set; }

        [Required, StringLength(50)]
        public string Name { get; set; } = string.Empty;

        [StringLength(200)]
        public string? Description { get; set; }

        public bool IsBase { get; set; }

        // Comma separated permission keys
        [StringLength(1000)]
        public string Permissions { get; set; } = string.Empty;

        public List<string> PermissionList() =>
            Permissions.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }

    // Table: UserPermissions — per-user grant or deny on top of the role
    public class UserPermission
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public User? User { get; set; }

        [Required, StringLength(50)]
        public string Permission { get; set; } = string.Empty;

        public bool Granted { get; set; }   // true = grant, false = deny
    }
}
