using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Aqua.Models.ViewModels
{
    // Admin: create / edit a user
    public class UserFormViewModel
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Full name is required.")]
        [StringLength(100)]
        [Display(Name = "Full name")]
        public string? FullName { get; set; }

        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        [StringLength(150)]
        public string? Email { get; set; }

        [Required(ErrorMessage = "Please select a role.")]
        public string? Role { get; set; }

        [StringLength(150)]
        [Display(Name = "Organization")]
        public string? OrganizationName { get; set; }

        [Phone(ErrorMessage = "Enter a valid phone number.")]
        [StringLength(20)]
        [Display(Name = "Phone number")]
        public string? PhoneNumber { get; set; }

        [Display(Name = "Account status")]
        public AccountStatus AccountStatus { get; set; } = AccountStatus.Active;

        [Display(Name = "Enabled")]
        public bool IsActive { get; set; } = true;

        [StringLength(100, MinimumLength = 6, ErrorMessage = "Password must be at least 6 characters.")]
        [DataType(DataType.Password)]
        public string? Password { get; set; }

        [DataType(DataType.Password)]
        [Display(Name = "Confirm password")]
        [Compare("Password", ErrorMessage = "Passwords do not match.")]
        public string? ConfirmPassword { get; set; }

        // Per-user overrides: permission key -> "grant" | "deny" | "" (inherit)
        public Dictionary<string, string> Overrides { get; set; } = new();

        [BindNever] public List<AppRole> AvailableRoles { get; set; } = new();
    }

    public class RoleFormViewModel
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Role name is required.")]
        [StringLength(50)]
        [RegularExpression(@"^[A-Za-z][A-Za-z0-9 ]*$", ErrorMessage = "Use letters, numbers and spaces only.")]
        public string? Name { get; set; }

        [StringLength(200)]
        public string? Description { get; set; }

        public List<string> Permissions { get; set; } = new();

        [BindNever] public bool IsBase { get; set; }
    }

    public class AppManagementViewModel
    {
        public string Tab { get; set; } = "users";
        public string? Search { get; set; }
        public List<User> Users { get; set; } = new();
        public List<User> PendingUsers { get; set; } = new();
        public List<AppRole> Roles { get; set; } = new();
        public Dictionary<string, int> RoleUserCounts { get; set; } = new();
        public Dictionary<string, string> Settings { get; set; } = new();
        public Dictionary<string, string> SystemInfo { get; set; } = new();

        public string S(string key, string fallback = "") =>
            Settings.TryGetValue(key, out var v) && v != null ? v : fallback;
        public bool On(string key) => S(key) == "true";
    }

    // Messages page
    public class ThreadItem
    {
        public int UserId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public string Preview { get; set; } = string.Empty;
        public DateTime Time { get; set; }
        public int Unread { get; set; }
    }

    public class MessagesViewModel
    {
        public List<ThreadItem> Threads { get; set; } = new();
        public User? With { get; set; }
        public List<Message> Messages { get; set; } = new();
        public List<User> Recipients { get; set; } = new();
        public int CurrentUserId { get; set; }
    }
}
