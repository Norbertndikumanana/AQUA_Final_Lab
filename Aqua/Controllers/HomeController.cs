using System.Diagnostics;
using Aqua.Data;
using Aqua.Models;
using Aqua.Models.ViewModels;
using Aqua.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Aqua.Controllers
{
    public class HomeController : Controller
    {
        private readonly AppDbContext _db;
        private readonly CurrentUser _me;
        private readonly SettingsService _settings;

        public HomeController(AppDbContext db, CurrentUser me, SettingsService settings)
        {
            _db = db;
            _me = me;
            _settings = settings;
        }

        // 1) Landing page (public). Signed-in users go to their dashboard.
        public async Task<IActionResult> Index()
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction(nameof(Dashboard));

            return View(new LandingViewModel
            {
                BoardName = _settings.Get("BoardName", "Rwanda Water Board"),
                HeroImage = _settings.Get("HeroImage"),
                Projects = await _db.Projects.CountAsync(p => p.Status != ProjectStatus.Draft),
                Approved = await _db.Projects.CountAsync(p => p.Status == ProjectStatus.Approved || p.Status == ProjectStatus.Archived)
            });
        }

        // 3) Dashboard: one page, blocks depend on permissions (FR-18)
        [Authorize]
        public async Task<IActionResult> Dashboard()
        {
            var me = _me.Id;
            var vm = new DashboardViewModel();

            var all = _db.Projects.Include(p => p.Organization)
                .Include(p => p.Reviewers).ThenInclude(r => r.Reviewer)
                .Include(p => p.Decisions).ThenInclude(d => d.User)
                .AsSplitQuery();

            // ----- What this user can see -----
            IQueryable<Project> visible;
            if (_me.Has(Permissions.ViewAllProjects))
                visible = all.Where(p => p.Status != ProjectStatus.Draft || p.OrganizationId == me);
            else if (_me.Has(Permissions.Review))
                visible = all.Where(p => p.Reviewers.Any(r => r.ReviewerId == me));
            else
                visible = all.Where(p => p.OrganizationId == me);

            var projects = await visible.OrderByDescending(p => p.UpdatedAt).ToListAsync();

            foreach (var s in Enum.GetValues<ProjectStatus>())
                vm.StatusCounts[s] = projects.Count(p => p.Status == s);
            vm.Total = projects.Count;

            // ----- External company -----
            if (_me.Has(Permissions.SubmitProjects))
            {
                var mine = projects.Where(p => p.OrganizationId == me).ToList();
                vm.MyProjects = mine.Take(8).ToList();
                vm.Returned = mine.Where(p => p.Status == ProjectStatus.Rejected).ToList();
            }

            // ----- Reviewer -----
            if (_me.Has(Permissions.Review) && !_me.Has(Permissions.FinalDecision))
            {
                vm.MyProjects = projects.Where(p => p.Reviewers.Any(r => r.ReviewerId == me) && p.Status != ProjectStatus.Archived)
                    .OrderBy(p => p.DueDate).Take(10).ToList();
                vm.DecidedByMe = projects
                    .Where(p => p.Decisions.Any(d => d.UserId == me && d.Level == DecisionLevel.Internal && d.Cycle == p.ReviewCycle))
                    .Select(p => p.Id).ToHashSet();
            }

            // ----- Division Manager (and anyone with the final-decision permission) -----
            if (_me.Has(Permissions.FinalDecision))
            {
                vm.NeedsChoice = projects.Where(p => p.Status == ProjectStatus.Submitted && p.Mode == null && p.OrganizationId != me).ToList();
                vm.AwaitingFinal = projects.Where(p => (AwaitsFinal(p) || (p.Status == ProjectStatus.InReview && p.Mode == ReviewMode.Review))
                                                       && p.OrganizationId != me).ToList();
                vm.Returned = projects.Where(p => p.Status == ProjectStatus.Rejected).ToList();

                // For the "Assign" modal on the intake queue
                var reviewers = await CurrentUser.UsersWithPermissionAsync(_db, Permissions.Review);
                ViewBag.Reviewers = reviewers.Where(u => !CurrentUser.Effective(_db, u).Contains(Permissions.FinalDecision)).ToList();
            }

            // ----- Oversight (DM, Super Reviewer, Admin) -----
            if (_me.Has(Permissions.ViewAllProjects))
            {
                vm.InReview = projects.Where(p => p.Status == ProjectStatus.InReview).Take(10).ToList();
                vm.Staff = await StaffOverview();
                vm.Recent = await _db.ActivityLogs.Include(a => a.User).Include(a => a.Project)
                    .OrderByDescending(a => a.CreatedAt).Take(8).ToListAsync();

                var first = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1).AddMonths(-5);
                for (var i = 0; i < 6; i++)
                {
                    var m = first.AddMonths(i);
                    vm.Monthly.Add(new ChartSlice
                    {
                        Label = m.ToString("MMM"),
                        Value = projects.Count(p => p.SubmittedAt.HasValue && p.SubmittedAt.Value.Year == m.Year && p.SubmittedAt.Value.Month == m.Month)
                    });
                }
            }

            // ----- Admin -----
            if (_me.Has(Permissions.ManageUsers))
            {
                vm.PendingRegistrations = await _db.Users.Where(u => u.AccountStatus == AccountStatus.PendingAdminReview)
                    .OrderBy(u => u.CreatedAt).ToListAsync();
                vm.ActiveUsers = await _db.Users.CountAsync(u => u.IsActive && u.AccountStatus == AccountStatus.Active);
                vm.DisabledUsers = await _db.Users.CountAsync(u => !u.IsActive);
            }

            return View(vm);
        }

        // Per-reviewer: assigned / decided / pending (current cycles)
        private async Task<List<StaffRow>> StaffOverview()
        {
            var reviewers = await CurrentUser.UsersWithPermissionAsync(_db, Permissions.Review);
            var assignments = await _db.ProjectReviewers.Include(r => r.Project).ToListAsync();
            var decisions = await _db.ReviewDecisions.Where(d => d.Level == DecisionLevel.Internal).ToListAsync();

            return reviewers
                .Where(r => !CurrentUser.Effective(_db, r).Contains(Permissions.FinalDecision))
                .Select(r => new StaffRow
                {
                    UserId = r.Id,
                    Name = r.FullName,
                    Role = r.Role,
                    Assigned = assignments.Count(a => a.ReviewerId == r.Id),
                    Decided = assignments.Count(a => a.ReviewerId == r.Id && a.Project != null &&
                        (decisions.Any(d => d.ProjectId == a.ProjectId && d.UserId == r.Id && d.Cycle == a.Project.ReviewCycle)
                         || a.Project.Status is ProjectStatus.Approved or ProjectStatus.Archived))
                }).ToList();
        }

        [NonAction]
        public static bool AwaitsFinal(Project p) =>
            p.Status == ProjectStatus.InReview && p.Mode == ReviewMode.Assign &&
            p.Decisions.Any(d => d.Level == DecisionLevel.Internal && d.Cycle == p.ReviewCycle);

        public IActionResult Maintenance() => View();

        public IActionResult StatusCodePage(int code) =>
            View("Error", new ErrorViewModel { StatusCode = code, RequestId = HttpContext.TraceIdentifier });

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error() =>
            View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
