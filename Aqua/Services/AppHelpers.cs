using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Security.Claims;
using Aqua.Models;

namespace Aqua.Helpers
{
    public static class ClaimsExtensions
    {
        public static int GetUserId(this ClaimsPrincipal user) =>
            int.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : 0;
    }

    public static class EnumExtensions
    {
        // "In Review" instead of "InReview"
        public static string DisplayName(this Enum value)
        {
            var member = value.GetType().GetMember(value.ToString()).FirstOrDefault();
            return member?.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? value.ToString();
        }

        // ONE colour per status, used everywhere:
        // DRAFT slate · SUBMITTED amber · IN_REVIEW blue · APPROVED green · REJECTED red · ARCHIVED grey
        public static string Tone(this ProjectStatus status) => status switch
        {
            ProjectStatus.Draft => "neutral",
            ProjectStatus.Submitted => "warning",
            ProjectStatus.InReview => "accent",
            ProjectStatus.Approved => "success",
            ProjectStatus.Rejected => "danger",
            _ => "grey"
        };

        // External users see "Returned" instead of "Rejected"
        public static string LabelFor(ProjectStatus status, bool forOwner) =>
            forOwner && status == ProjectStatus.Rejected ? "Returned" : status.DisplayName();
    }

    public static class UiHelpers
    {
        public static string Initials(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "?";
            var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var first = parts[0][0].ToString();
            var last = parts.Length > 1 ? parts[^1][0].ToString() : "";
            return (first + last).ToUpper();
        }

        public static (string Icon, string Tone) FileIcon(string fileName)
        {
            return Path.GetExtension(fileName).ToLowerInvariant() switch
            {
                ".zip" => ("file-archive", "purple"),
                ".pdf" => ("file-text", "danger"),
                ".doc" or ".docx" => ("file-text", "accent"),
                ".xls" or ".xlsx" => ("file-spreadsheet", "success"),
                ".jpg" or ".jpeg" or ".png" => ("file-image", "info"),
                _ => ("file", "neutral")
            };
        }

        public static string FileSize(long bytes) =>
            bytes >= 1024 * 1024 ? $"{bytes / 1024.0 / 1024.0:N1} MB" : $"{Math.Max(1, bytes / 1024)} KB";

        public static string TimeAgo(DateTime date)
        {
            var span = DateTime.Now - date;
            if (span.TotalMinutes < 1) return "just now";
            if (span.TotalHours < 1) return $"{(int)span.TotalMinutes} min ago";
            if (span.TotalDays < 1) return $"{(int)span.TotalHours} h ago";
            if (span.TotalDays < 30) return $"{(int)span.TotalDays} d ago";
            return date.ToString("dd MMM yyyy");
        }

        public static string RoleTone(string role) => role switch
        {
            Roles.Admin => "danger",
            Roles.DivisionManager => "accent",
            Roles.SuperReviewer => "purple",
            Roles.Reviewer => "info",
            Roles.External => "neutral",
            _ => "warning"
        };

        public static string AccountTone(AccountStatus s, bool enabled) =>
            !enabled ? "grey" : s switch
            {
                AccountStatus.Active => "success",
                AccountStatus.ActiveFirstProjectRequired => "info",
                AccountStatus.PendingAdminReview => "warning",
                _ => "neutral"
            };
    }
}
