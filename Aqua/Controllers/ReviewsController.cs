using Aqua.Data;
using Aqua.Filters;
using Aqua.Models;
using Aqua.Models.ViewModels;
using Aqua.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Aqua.Controllers
{
    // 7) Reviews: "Needs your choice" · "Your internal reviews" · "Awaiting your final decision" · Decided
    [Authorize]
    [RequirePermission(Permissions.Review, Permissions.FinalDecision, Permissions.ViewAllProjects)]
    public class ReviewsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly CurrentUser _me;

        public ReviewsController(AppDbContext db, CurrentUser me)
        {
            _db = db;
            _me = me;
        }

        public async Task<IActionResult> Index()
        {
            var me = _me.Id;
            var query = _db.Projects
                .Include(p => p.Organization)
                .Include(p => p.Reviewers).ThenInclude(r => r.Reviewer)
                .Include(p => p.Decisions).ThenInclude(d => d.User)
                .AsSplitQuery()
                .Where(p => p.Status != ProjectStatus.Draft);

            if (!_me.Has(Permissions.ViewAllProjects))
                query = query.Where(p => p.Reviewers.Any(r => r.ReviewerId == me));

            var projects = await query.OrderBy(p => p.SubmittedAt).ToListAsync();
            var vm = new ReviewsViewModel();

            foreach (var p in projects)
                vm.CycleDecisions[p.Id] = p.Decisions
                    .Where(d => d.Cycle == p.ReviewCycle && d.Level == DecisionLevel.Internal)
                    .OrderBy(d => d.CreatedAt).ToList();

            if (_me.Has(Permissions.FinalDecision))
            {
                vm.NeedsChoice = projects.Where(p => ProjectWorkflow.For(p, _me).CanChooseIntake).ToList();
                vm.MyReviewMode = projects.Where(p => p.Status == ProjectStatus.InReview && p.Mode == ReviewMode.Review && p.OrganizationId != me).ToList();
                vm.AwaitingFinal = projects.Where(p => HomeController.AwaitsFinal(p) && p.OrganizationId != me).ToList();
            }

            if (_me.Has(Permissions.Review) && !_me.Has(Permissions.FinalDecision))
            {
                vm.MyInternal = projects.Where(p => p.Status == ProjectStatus.InReview && p.Mode == ReviewMode.Assign
                                                    && p.Reviewers.Any(r => r.ReviewerId == me)).ToList();
                vm.DecidedByMe = vm.MyInternal.Where(p => vm.CycleDecisions[p.Id].Any(d => d.UserId == me)).Select(p => p.Id).ToHashSet();
            }

            // Read-only oversight (Super Reviewer, Admin)
            if (!_me.Has(Permissions.FinalDecision) && _me.Has(Permissions.ViewAllProjects))
                vm.InReviewReadOnly = projects.Where(p => p.Status == ProjectStatus.Submitted || p.Status == ProjectStatus.InReview).ToList();

            vm.Decided = projects.Where(p => p.Status is ProjectStatus.Approved or ProjectStatus.Rejected or ProjectStatus.Archived)
                .OrderByDescending(p => p.DecidedAt ?? p.UpdatedAt).ToList();

            if (_me.Has(Permissions.AssignReviewer))
            {
                var reviewers = await CurrentUser.UsersWithPermissionAsync(_db, Permissions.Review);
                vm.Reviewers = reviewers.Where(u => !CurrentUser.Effective(_db, u).Contains(Permissions.FinalDecision)).ToList();
            }

            return View(vm);
        }
    }
}
