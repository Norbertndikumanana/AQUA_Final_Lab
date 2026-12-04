using System.Text;
using Aqua.Data;
using Aqua.Filters;
using Aqua.Helpers;
using Aqua.Models;
using Aqua.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace Aqua.Controllers
{
    // 8) Reports (FR-20) and the audit log
    [Authorize]
    public class ReportsController : Controller
    {
        private readonly AppDbContext _db;

        public ReportsController(AppDbContext db)
        {
            _db = db;
        }

        [RequirePermission(Permissions.ViewReports)]
        public async Task<IActionResult> Index(string? range, DateTime? from, DateTime? to, ProjectStatus? status, ProjectCategory? category, int? organizationId)
        {
            var vm = await Build(range, from, to, status, category, organizationId);
            var orgs = await _db.Users.Where(u => u.Role == Roles.External && u.OrganizationName != null)
                .OrderBy(u => u.OrganizationName).Select(u => new { u.Id, Name = u.OrganizationName }).ToListAsync();
            vm.Organizations = new SelectList(orgs, "Id", "Name", organizationId);
            return View(vm);
        }

        // CSV export (fixed column names)
        [RequirePermission(Permissions.ViewReports)]
        public async Task<IActionResult> ExportCsv(string? range, DateTime? from, DateTime? to, ProjectStatus? status, ProjectCategory? category, int? organizationId)
        {
            var vm = await Build(range, from, to, status, category, organizationId);
            var csv = new StringBuilder();
            csv.AppendLine("Project Number,Project Name,Company,Category,Province,District,Status,Submitted,Decided,Reviewers");
            foreach (var p in vm.Projects)
            {
                csv.AppendLine(string.Join(",",
                    Q(p.ReferenceNumber), Q(p.Title), Q(p.Organization?.OrganizationName), Q(p.Category.DisplayName()),
                    Q(p.Province), Q(p.District), Q(p.Status.DisplayName()),
                    Q(p.SubmittedAt?.ToString("yyyy-MM-dd")), Q(p.DecidedAt?.ToString("yyyy-MM-dd")),
                    Q(string.Join("; ", p.Reviewers.Select(r => r.Reviewer?.FullName)))));
            }
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
            return File(bytes, "text/csv", $"aqua-report-{DateTime.Now:yyyyMMdd}.csv");
        }

        // Audit log: every action with actor and time
        [RequirePermission(Permissions.ViewReports, Permissions.ManageUsers)]
        public async Task<IActionResult> Activity(string? search, DateTime? fromDate, DateTime? toDate)
        {
            var query = _db.ActivityLogs.Include(a => a.User).Include(a => a.Project).AsQueryable();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = $"%{search.Trim()}%";
                query = query.Where(a => EF.Functions.ILike(a.Action, term)
                                         || (a.Details != null && EF.Functions.ILike(a.Details, term))
                                         || (a.Project != null && EF.Functions.ILike(a.Project.ReferenceNumber, term))
                                         || (a.User != null && EF.Functions.ILike(a.User.FullName, term)));
            }
            if (fromDate.HasValue) { var f = fromDate.Value.Date; query = query.Where(a => a.CreatedAt >= f); }
            if (toDate.HasValue) { var t = toDate.Value.Date.AddDays(1); query = query.Where(a => a.CreatedAt < t); }

            ViewBag.Search = search;
            ViewBag.FromDate = fromDate?.ToString("yyyy-MM-dd");
            ViewBag.ToDate = toDate?.ToString("yyyy-MM-dd");
            return View(await query.OrderByDescending(a => a.CreatedAt).Take(500).ToListAsync());
        }

        private async Task<ReportViewModel> Build(string? range, DateTime? from, DateTime? to, ProjectStatus? status, ProjectCategory? category, int? organizationId)
        {
            var vm = new ReportViewModel { Range = range ?? "30", Status = status, Category = category, OrganizationId = organizationId };
            var today = DateTime.Today;
            DateTime? start = null, end = null;

            switch (vm.Range)
            {
                case "7": start = today.AddDays(-6); vm.RangeSummary = "Last 7 days"; break;
                case "90": start = today.AddDays(-89); vm.RangeSummary = "Last 90 days"; break;
                case "year": start = new DateTime(today.Year, 1, 1); vm.RangeSummary = "This year"; break;
                case "all": vm.RangeSummary = "All time"; break;
                case "custom":
                    start = from?.Date; end = to?.Date.AddDays(1); vm.From = from; vm.To = to;
                    vm.RangeSummary = $"{from?.ToString("dd MMM yyyy") ?? "Start"} – {to?.ToString("dd MMM yyyy") ?? "today"}";
                    break;
                default: vm.Range = "30"; start = today.AddDays(-29); vm.RangeSummary = "Last 30 days"; break;
            }

            var q = _db.Projects.Include(p => p.Organization).Include(p => p.Reviewers).ThenInclude(r => r.Reviewer)
                .AsSplitQuery()
                .Where(p => p.Status != ProjectStatus.Draft);
            if (start.HasValue) q = q.Where(p => p.SubmittedAt >= start.Value);
            if (end.HasValue) q = q.Where(p => p.SubmittedAt < end.Value);
            if (status.HasValue) q = q.Where(p => p.Status == status.Value);
            if (category.HasValue) q = q.Where(p => p.Category == category.Value);
            if (organizationId.HasValue) q = q.Where(p => p.OrganizationId == organizationId.Value);

            vm.Projects = await q.OrderByDescending(p => p.SubmittedAt).ToListAsync();
            return vm;
        }

        private static string Q(string? v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
    }
}
