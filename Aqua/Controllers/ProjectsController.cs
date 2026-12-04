using Aqua.Data;
using Aqua.Filters;
using Aqua.Helpers;
using Aqua.Models;
using Aqua.Models.ViewModels;
using Aqua.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace Aqua.Controllers
{
    // Projects + the approval chain:
    // DRAFT -> SUBMITTED -> (DM: Review | Assign) -> IN_REVIEW -> internal decisions -> final decision
    // -> APPROVED -> ARCHIVED, or REJECTED -> resubmit (new cycle) -> SUBMITTED
    [Authorize]
    public class ProjectsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly CurrentUser _me;
        private readonly FileStorage _files;
        private readonly ActivityLogger _activity;
        private readonly IEmailSender _email;

        public ProjectsController(AppDbContext db, CurrentUser me, FileStorage files, ActivityLogger activity, IEmailSender email)
        {
            _db = db;
            _me = me;
            _files = files;
            _activity = activity;
            _email = email;
        }

        // ---------- Visibility ----------
        // External: own projects. Reviewer: assigned dockets. DM / Super Reviewer / Admin: everything (not other people's drafts).
        private IQueryable<Project> Visible()
        {
            var me = _me.Id;
            IQueryable<Project> q = _db.Projects
                .Include(p => p.Organization)
                .Include(p => p.Reviewers).ThenInclude(r => r.Reviewer)
                .Include(p => p.Decisions)
                .AsSplitQuery();

            if (_me.Has(Permissions.ViewAllProjects))
                return q.Where(p => p.Status != ProjectStatus.Draft || p.OrganizationId == me);
            if (_me.Has(Permissions.Review))
                return q.Where(p => p.Reviewers.Any(r => r.ReviewerId == me) || p.OrganizationId == me);
            return q.Where(p => p.OrganizationId == me);
        }

        // =====================================================================
        // 4) PROJECT TRACK — list, metric cards, filters (FR-19)
        // =====================================================================
        public async Task<IActionResult> Index(ProjectFilterViewModel filter)
        {
            var visible = await Visible().ToListAsync();

            foreach (var s in Enum.GetValues<ProjectStatus>())
                filter.StatusCounts[s] = visible.Count(p => p.Status == s);
            filter.Total = visible.Count;

            IEnumerable<Project> rows = visible;
            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var t = filter.Search.Trim().ToLower();
                rows = rows.Where(p => p.Title.ToLower().Contains(t) || p.ReferenceNumber.ToLower().Contains(t)
                                       || (p.Organization?.OrganizationName ?? "").ToLower().Contains(t));
            }
            if (filter.Status.HasValue) rows = rows.Where(p => p.Status == filter.Status.Value);
            if (filter.Category.HasValue) rows = rows.Where(p => p.Category == filter.Category.Value);
            if (filter.OrganizationId.HasValue) rows = rows.Where(p => p.OrganizationId == filter.OrganizationId.Value);

            filter.Results = rows.OrderByDescending(p => p.UpdatedAt).ToList();

            if (_me.Has(Permissions.ViewAllProjects))
            {
                var orgs = visible.Where(p => p.Organization != null)
                    .Select(p => p.Organization!).DistinctBy(u => u.Id)
                    .OrderBy(u => u.OrganizationName)
                    .Select(u => new { u.Id, Name = u.OrganizationName ?? u.FullName });
                filter.Organizations = new SelectList(orgs, "Id", "Name", filter.OrganizationId);
            }
            if (_me.Has(Permissions.AssignReviewer))
                filter.Reviewers = await AssignableReviewers();

            return View(filter);
        }

        // Header live search (JSON)
        public async Task<IActionResult> Search(string? q)
        {
            if (string.IsNullOrWhiteSpace(q) || q.Trim().Length < 2)
                return Json(Array.Empty<object>());
            var t = q.Trim().ToLower();
            var list = (await Visible().ToListAsync())
                .Where(p => p.Title.ToLower().Contains(t) || p.ReferenceNumber.ToLower().Contains(t)
                            || (p.Organization?.OrganizationName ?? "").ToLower().Contains(t))
                .OrderByDescending(p => p.UpdatedAt).Take(6);

            var isOwnerView = !_me.Has(Permissions.ViewAllProjects) && !_me.Has(Permissions.Review);
            return Json(list.Select(p => new
            {
                url = Url.Action(nameof(Details), new { id = p.Id }),
                reference = p.ReferenceNumber,
                title = p.Title,
                organization = p.Organization?.OrganizationName ?? "",
                status = EnumExtensions.LabelFor(p.Status, isOwnerView),
                tone = p.Status.Tone()
            }));
        }

        // =====================================================================
        // 6) PROJECT DETAIL
        // =====================================================================
        public async Task<IActionResult> Details(int id)
        {
            var project = await Visible()
                .Include(p => p.Documents).ThenInclude(d => d.UploadedBy)
                .Include(p => p.Decisions).ThenInclude(d => d.User)
                .Include(p => p.Notes).ThenInclude(n => n.User)
                .FirstOrDefaultAsync(p => p.Id == id);
            if (project == null) return NotFound();

            // Opening a project clears its notifications for this user
            var unread = await _db.Notifications.Where(n => n.UserId == _me.Id && n.ProjectId == id && !n.IsRead).ToListAsync();
            if (unread.Any())
            {
                unread.ForEach(n => n.IsRead = true);
                await _db.SaveChangesAsync();
            }

            var vm = new ProjectDetailsViewModel
            {
                Project = project,
                Flow = ProjectWorkflow.For(project, _me),
                AllDecisions = project.Decisions.OrderByDescending(d => d.CreatedAt).ToList(),
                CycleDecisions = project.Decisions.Where(d => d.Cycle == project.ReviewCycle && d.Level == DecisionLevel.Internal).ToList(),
                Timeline = await _db.ActivityLogs.Include(a => a.User).Where(a => a.ProjectId == id)
                    .OrderByDescending(a => a.CreatedAt).ToListAsync()
            };
            if (vm.Flow.CanAssign)
                vm.Reviewers = await AssignableReviewers(project.OrganizationId);

            return View(vm);
        }

        // =====================================================================
        // 5) NEW PROJECT / EDIT  (Save draft | Submit)
        // =====================================================================
        [RequirePermission(Permissions.SubmitProjects)]
        public IActionResult Create() => View(new ProjectFormViewModel());

        [HttpPost, ValidateAntiForgeryToken]
        [RequirePermission(Permissions.SubmitProjects)]
        public async Task<IActionResult> Create(ProjectFormViewModel model)
        {
            var submit = model.Intent == "submit";
            await ValidateForm(model, null, submit);
            if (!ModelState.IsValid)
            {
                model.Missing = Missing();
                return View(model);
            }

            var project = new Project
            {
                ReferenceNumber = "TMP-" + Guid.NewGuid().ToString("N"),
                OrganizationId = _me.Id,
                Status = submit ? ProjectStatus.Submitted : ProjectStatus.Draft,
                CreatedAt = DateTime.Now,
                SubmittedAt = submit ? DateTime.Now : null,
                UpdatedAt = DateTime.Now
            };
            model.CopyTo(project);
            _db.Projects.Add(project);
            await _db.SaveChangesAsync();

            project.ReferenceNumber = Project.BuildReference(project.Id);   // FR-07
            await SaveUploads(project, model);

            _activity.Log(project, _me.Id, "Created", "Project created as a draft.");
            if (submit) await OnSubmitted(project, resubmitted: false, note: null);
            await _db.SaveChangesAsync();

            TempData["Success"] = submit
                ? $"Project {project.ReferenceNumber} submitted. The Division Manager has been notified."
                : $"Draft {project.ReferenceNumber} saved. Submit it when it is complete.";
            return submit ? RedirectToAction("Dashboard", "Home") : RedirectToAction(nameof(Details), new { id = project.Id });
        }

        public async Task<IActionResult> Edit(int id)
        {
            var project = await Visible().Include(p => p.Documents).FirstOrDefaultAsync(p => p.Id == id);
            if (project == null) return NotFound();
            if (!ProjectWorkflow.For(project, _me).CanEdit) return Forbid();
            return View(ProjectFormViewModel.FromProject(project));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, ProjectFormViewModel model)
        {
            if (id != model.Id) return BadRequest();
            var project = await Visible().Include(p => p.Documents).FirstOrDefaultAsync(p => p.Id == id);
            if (project == null) return NotFound();
            var flow = ProjectWorkflow.For(project, _me);
            if (!flow.CanEdit) return Forbid();

            // Submitted projects must stay complete; drafts can be saved incomplete
            var submit = model.Intent == "submit" && project.Status == ProjectStatus.Draft;
            var resubmit = model.Intent == "resubmit" && project.Status == ProjectStatus.Rejected;
            await ValidateForm(model, project, submit || resubmit || project.Status == ProjectStatus.Submitted);

            if (!ModelState.IsValid)
            {
                model.ReferenceNumber = project.ReferenceNumber;
                model.Status = project.Status;
                model.ExistingDocuments = project.Documents.OrderBy(d => d.Kind).ToList();
                model.Missing = Missing();
                return View(model);
            }

            model.CopyTo(project);
            project.UpdatedAt = DateTime.Now;
            await SaveUploads(project, model);
            _activity.Log(project, _me.Id, "Edited", "Project details updated.");

            if (submit)
            {
                project.Status = ProjectStatus.Submitted;
                project.SubmittedAt = DateTime.Now;
                await OnSubmitted(project, resubmitted: false, note: null);
            }
            else if (resubmit)
            {
                StartNewCycle(project);
                await OnSubmitted(project, resubmitted: true, note: "Resubmitted with revisions.");
            }
            await _db.SaveChangesAsync();

            TempData["Success"] = submit ? "Project submitted." : resubmit ? "Project resubmitted. A new review cycle has started." : "Changes saved.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // Submit a complete draft from the detail page
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Submit(int id)
        {
            var project = await Visible().Include(p => p.Documents).FirstOrDefaultAsync(p => p.Id == id);
            if (project == null) return NotFound();
            if (!ProjectWorkflow.For(project, _me).CanSubmit) return Forbid();

            var missing = MissingForSubmit(project);
            if (missing.Any())
            {
                TempData["Error"] = "Before submitting, add: " + string.Join(", ", missing) + ".";
                return RedirectToAction(nameof(Edit), new { id });
            }

            project.Status = ProjectStatus.Submitted;
            project.SubmittedAt = DateTime.Now;
            project.UpdatedAt = DateTime.Now;
            await OnSubmitted(project, resubmitted: false, note: null);
            await _db.SaveChangesAsync();

            TempData["Success"] = $"Project {project.ReferenceNumber} submitted.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // Step 6: return and resubmit (new review cycle, intake choice cleared)
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Resubmit(int id, string? note)
        {
            var project = await Visible().Include(p => p.Documents).FirstOrDefaultAsync(p => p.Id == id);
            if (project == null) return NotFound();
            if (!ProjectWorkflow.For(project, _me).CanResubmit) return Forbid();
            if (!IsValidReason(note, out var error)) return Back(id, "Describe your revisions: " + error);

            var missing = MissingForSubmit(project);
            if (missing.Any()) return Back(id, "Before resubmitting, add: " + string.Join(", ", missing) + ".");

            StartNewCycle(project);
            await OnSubmitted(project, resubmitted: true, note: note!.Trim());
            await _db.SaveChangesAsync();

            TempData["Success"] = "Project resubmitted. A new review cycle has started.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // =====================================================================
        // Step 3: INTAKE (Division Manager) — Review personally or Assign
        // =====================================================================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ReviewPersonally(int id, string? returnUrl)
        {
            var project = await Visible().FirstOrDefaultAsync(p => p.Id == id);
            if (project == null) return NotFound();
            if (!ProjectWorkflow.For(project, _me).CanChooseIntake) return Forbid();

            project.Mode = ReviewMode.Review;
            project.Status = ProjectStatus.InReview;
            project.UpdatedAt = DateTime.Now;
            _db.ProjectReviewers.RemoveRange(project.Reviewers);

            _activity.Log(project, _me.Id, "Review personally", $"{_me.User!.FullName} chose to review personally.");
            await NotifyAsync(new[] { project.OrganizationId }, "assignment", "Your project is in review",
                $"{project.ReferenceNumber} \"{project.Title}\" is now being reviewed by the Division Manager.", project.Id);
            await _db.SaveChangesAsync();

            TempData["Success"] = $"{project.ReferenceNumber} is now in your review. Give the final decision when ready.";
            return BackTo(returnUrl, id);
        }

        // Assign 1–2 reviewers (intake ASSIGN, or replace reviewers later)
        [HttpPost, ValidateAntiForgeryToken]
        [RequirePermission(Permissions.AssignReviewer)]
        public async Task<IActionResult> Assign(int id, List<int>? reviewerIds, string? returnUrl)
        {
            var project = await Visible().FirstOrDefaultAsync(p => p.Id == id);
            if (project == null) return NotFound();
            if (!ProjectWorkflow.For(project, _me).CanAssign) return Forbid();

            var ids = (reviewerIds ?? new List<int>()).Distinct().ToList();
            if (ids.Count == 0 || ids.Count > ProjectWorkflow.MaxReviewers)
                return BackTo(returnUrl, id, "Choose one or two reviewers.");

            var allowed = await AssignableReviewers(project.OrganizationId);
            var chosen = allowed.Where(u => ids.Contains(u.Id)).ToList();
            if (chosen.Count != ids.Count)
                return BackTo(returnUrl, id, "One of the selected people cannot review this project.");

            var intake = project.Status == ProjectStatus.Submitted && project.Mode == null;
            var before = project.Reviewers.Select(r => r.ReviewerId).ToList();

            _db.ProjectReviewers.RemoveRange(project.Reviewers.Where(r => !ids.Contains(r.ReviewerId)));
            foreach (var u in chosen.Where(u => !before.Contains(u.Id)))
                _db.ProjectReviewers.Add(new ProjectReviewer { ProjectId = project.Id, ReviewerId = u.Id, AssignedAt = DateTime.Now });

            if (intake)
            {
                project.Mode = ReviewMode.Assign;
                project.Status = ProjectStatus.InReview;
            }
            project.UpdatedAt = DateTime.Now;

            var names = string.Join(" and ", chosen.Select(u => u.FullName));
            _activity.Log(project, _me.Id, intake ? "Assigned" : "Reviewers changed", $"Assigned to {names}.");

            var newOnes = chosen.Where(u => !before.Contains(u.Id)).Select(u => u.Id).ToList();
            await NotifyAsync(newOnes, "assignment", "New docket assigned to you",
                $"{project.ReferenceNumber} \"{project.Title}\" was assigned to you. Write your internal decision with a reason.", project.Id);
            if (intake)
                await NotifyAsync(new[] { project.OrganizationId }, "assignment", "Your project is in review",
                    $"{project.ReferenceNumber} \"{project.Title}\" has been assigned for technical review.", project.Id);

            await _db.SaveChangesAsync();
            TempData["Success"] = $"{project.ReferenceNumber} assigned to {names}.";
            return BackTo(returnUrl, id);
        }

        // "Assign Reviewer" docket flow: pick project -> pick reviewer -> confirm
        [RequirePermission(Permissions.AssignReviewer)]
        public async Task<IActionResult> AssignDocket(int? projectId)
        {
            var candidates = (await Visible().ToListAsync())
                .Where(p => ProjectWorkflow.For(p, _me).CanAssign)
                .OrderBy(p => p.SubmittedAt).ToList();

            Project? selected = projectId.HasValue ? candidates.FirstOrDefault(p => p.Id == projectId.Value) : null;
            ViewBag.Candidates = candidates;
            ViewBag.Selected = selected;
            ViewBag.Reviewers = selected != null ? await AssignableReviewers(selected.OrganizationId) : new List<User>();
            return View();
        }

        // =====================================================================
        // Step 4: INTERNAL DECISION (assigned reviewer) — does NOT change the status
        // =====================================================================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> InternalDecision(int id, string? decision, string? reason, string? returnUrl)
        {
            var project = await Visible().FirstOrDefaultAsync(p => p.Id == id);
            if (project == null) return NotFound();
            if (!ProjectWorkflow.For(project, _me).CanInternalDecide) return Forbid();
            if (decision != "approve" && decision != "reject") return BackTo(returnUrl, id, "Choose approve or reject.");
            if (!IsValidReason(reason, out var error)) return BackTo(returnUrl, id, error);

            var approved = decision == "approve";
            _db.ReviewDecisions.Add(new ReviewDecision
            {
                ProjectId = id, UserId = _me.Id, Cycle = project.ReviewCycle, Level = DecisionLevel.Internal,
                Approved = approved, Reason = reason!.Trim(), CreatedAt = DateTime.Now
            });
            project.UpdatedAt = DateTime.Now;

            var label = approved ? "approved" : "rejected";
            _activity.Log(project, _me.Id, approved ? "Internal approval" : "Internal rejection",
                $"{_me.User!.FullName} {label} internally: {reason.Trim()}");

            var deciders = await IdsWith(Permissions.FinalDecision);
            var admins = await IdsWith(Permissions.ManageUsers);
            await NotifyAsync(deciders.Concat(admins), "internal", "Awaiting the Division Manager's final decision",
                $"{_me.User.FullName} {label} {project.ReferenceNumber} \"{project.Title}\" internally.\nReason: {reason.Trim()}\n\nThe project is awaiting the Division Manager's final decision.", project.Id);

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                return BackTo(returnUrl, id, "You have already decided on this project in this review cycle.");
            }

            TempData["Success"] = $"You {label} {project.ReferenceNumber} internally. The Division Manager makes the final call.";
            return BackTo(returnUrl, id);
        }

        // =====================================================================
        // Step 5: FINAL DECISION (Division Manager) — changes the status
        // =====================================================================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> FinalDecision(int id, string? decision, string? reason, string? returnUrl)
        {
            var project = await Visible().FirstOrDefaultAsync(p => p.Id == id);
            if (project == null) return NotFound();
            var flow = ProjectWorkflow.For(project, _me);

            var approve = decision == "approve";
            if (decision != "approve" && decision != "reject") return BackTo(returnUrl, id, "Choose approve or reject.");
            if (approve && !flow.CanFinalApprove)
                return BackTo(returnUrl, id, "Final approval needs an internal approval from a reviewer first.");
            if (!approve && !flow.CanFinalReject)
                return BackTo(returnUrl, id, "Final rejection needs an internal decision from a reviewer first.");
            if (!IsValidReason(reason, out var error)) return BackTo(returnUrl, id, error);

            _db.ReviewDecisions.Add(new ReviewDecision
            {
                ProjectId = id, UserId = _me.Id, Cycle = project.ReviewCycle, Level = DecisionLevel.Final,
                Approved = approve, Reason = reason!.Trim(), CreatedAt = DateTime.Now
            });
            project.Status = approve ? ProjectStatus.Approved : ProjectStatus.Rejected;
            project.FinalReason = reason.Trim();
            project.DecidedAt = DateTime.Now;
            project.UpdatedAt = DateTime.Now;

            _activity.Log(project, _me.Id, approve ? "Final approval" : "Final rejection",
                $"{_me.User!.FullName} {(approve ? "approved" : "rejected")} the project: {reason.Trim()}");

            await NotifyAsync(new[] { project.OrganizationId }, approve ? "decision" : "returned",
                approve ? "Your project was approved" : "Your project was returned",
                approve
                    ? $"{project.ReferenceNumber} \"{project.Title}\" has been approved.\nReason: {reason.Trim()}"
                    : $"{project.ReferenceNumber} \"{project.Title}\" was not approved and has been returned to you.\nReason: {reason.Trim()}\n\nEdit the project and resubmit it with revisions.",
                project.Id);
            await NotifyAsync(project.Reviewers.Select(r => r.ReviewerId), "decision",
                $"Final decision on {project.ReferenceNumber}",
                $"The Division Manager {(approve ? "approved" : "rejected")} \"{project.Title}\".", project.Id);

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                return BackTo(returnUrl, id, "A final decision already exists for this review cycle.");
            }

            TempData["Success"] = approve ? $"{project.ReferenceNumber} approved." : $"{project.ReferenceNumber} rejected and returned to the company.";
            return BackTo(returnUrl, id);
        }

        // Step 7: APPROVED -> ARCHIVED (terminal, read-only)
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Archive(int id)
        {
            var project = await Visible().FirstOrDefaultAsync(p => p.Id == id);
            if (project == null) return NotFound();
            if (!ProjectWorkflow.For(project, _me).CanArchive) return Forbid();

            project.Status = ProjectStatus.Archived;
            project.UpdatedAt = DateTime.Now;
            _activity.Log(project, _me.Id, "Archived", "Project archived. It is now read-only.");
            await NotifyAsync(new[] { project.OrganizationId }, "decision", "Your project was archived",
                $"{project.ReferenceNumber} \"{project.Title}\" has been closed and archived.", project.Id);
            await _db.SaveChangesAsync();

            TempData["Success"] = $"{project.ReferenceNumber} archived.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // Internal notes (reviewers / Division Manager)
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> AddNote(int id, string? text)
        {
            var project = await Visible().FirstOrDefaultAsync(p => p.Id == id);
            if (project == null) return NotFound();
            if (!ProjectWorkflow.For(project, _me).CanAddNote) return Forbid();
            if (!IsValidReason(text, out var error)) return Back(id, error);

            _db.ProjectNotes.Add(new ProjectNote { ProjectId = id, UserId = _me.Id, Text = text!.Trim(), CreatedAt = DateTime.Now });
            _activity.Log(project, _me.Id, "Note added", "An internal note was added.");
            await _db.SaveChangesAsync();

            TempData["Success"] = "Note added.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // =====================================================================
        // DELETE + DOCUMENTS
        // =====================================================================
        public async Task<IActionResult> Delete(int id)
        {
            var project = await Visible().Include(p => p.Documents).FirstOrDefaultAsync(p => p.Id == id);
            if (project == null) return NotFound();
            if (!ProjectWorkflow.For(project, _me).CanDelete) return Forbid();
            return View(project);
        }

        [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var project = await Visible().Include(p => p.Documents).FirstOrDefaultAsync(p => p.Id == id);
            if (project == null) return NotFound();
            if (!ProjectWorkflow.For(project, _me).CanDelete) return Forbid();

            var stored = project.Documents.Select(d => d.StoredFileName).ToList();
            _activity.Log(null, _me.Id, "Project deleted", $"{project.ReferenceNumber} \"{project.Title}\" was deleted.");
            _db.Projects.Remove(project);
            try
            {
                await _db.SaveChangesAsync();
                stored.ForEach(_files.Delete);
                TempData["Success"] = $"{project.ReferenceNumber} deleted.";
            }
            catch (DbUpdateException)
            {
                TempData["Error"] = "The project could not be deleted because other records depend on it.";
            }
            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Download(int id)
        {
            var doc = await _db.ProjectDocuments.FindAsync(id);
            if (doc == null) return NotFound();
            if (!await Visible().AnyAsync(p => p.Id == doc.ProjectId)) return NotFound();

            var path = _files.GetPath(doc.StoredFileName);
            if (!System.IO.File.Exists(path))
                return Back(doc.ProjectId, "The file could not be found on the server.");
            return PhysicalFile(path, doc.ContentType, doc.FileName);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteDocument(int id)
        {
            var doc = await _db.ProjectDocuments.FindAsync(id);
            if (doc == null) return NotFound();
            var project = await Visible().Include(p => p.Documents).FirstOrDefaultAsync(p => p.Id == doc.ProjectId);
            if (project == null) return NotFound();
            if (!ProjectWorkflow.For(project, _me).CanEdit) return Forbid();

            // A submitted project must keep a ZIP or a link
            var zipsLeft = project.Documents.Count(d => d.Kind == DocumentKind.Zip && d.Id != id);
            if (project.Status != ProjectStatus.Draft && zipsLeft == 0 && string.IsNullOrEmpty(project.ProjectLink))
                return RedirectWithError(nameof(Edit), project.Id, "A submitted project needs a ZIP package or a project link. Add a link before removing the last ZIP.");

            _db.ProjectDocuments.Remove(doc);
            _activity.Log(project, _me.Id, "Document removed", $"\"{doc.FileName}\" removed.");
            await _db.SaveChangesAsync();
            _files.Delete(doc.StoredFileName);

            TempData["Success"] = "Document removed.";
            return RedirectToAction(nameof(Edit), new { id = project.Id });
        }

        // =====================================================================
        // helpers
        // =====================================================================

        private async Task ValidateForm(ProjectFormViewModel m, Project? existing, bool requireComplete)
        {
            if (!string.IsNullOrEmpty(m.Province) && !RwandaLocations.IsValid(m.Province, m.District))
                ModelState.AddModelError(nameof(m.District), "Choose a district of the selected province.");

            if (!string.IsNullOrWhiteSpace(m.ProjectLink) &&
                !(Uri.TryCreate(m.ProjectLink.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == "http" || uri.Scheme == "https")))
                ModelState.AddModelError(nameof(m.ProjectLink), "The project link must start with http:// or https://.");

            if (m.ZipFile != null)
            {
                var e = _files.Validate(m.ZipFile, DocumentKind.Zip);
                if (e != null) ModelState.AddModelError(nameof(m.ZipFile), e);
            }
            foreach (var f in m.Files ?? new List<IFormFile>())
            {
                var e = _files.Validate(f, DocumentKind.Supporting);
                if (e != null) ModelState.AddModelError(nameof(m.Files), e);
            }

            if (requireComplete && m.DueDate.HasValue && m.DueDate.Value.Date < DateTime.Today)
                ModelState.AddModelError(nameof(m.DueDate), "The due date cannot be in the past.");

            // At least a ZIP or a link before submitting
            var hasZip = m.ZipFile != null || (existing?.Documents.Any(d => d.Kind == DocumentKind.Zip) ?? false);
            if (requireComplete && !hasZip && string.IsNullOrWhiteSpace(m.ProjectLink))
                ModelState.AddModelError(string.Empty, "A ZIP package or a project link is required.");

            // Duplicate check: same company, same title
            if (!string.IsNullOrWhiteSpace(m.Title))
            {
                var title = m.Title.Trim().ToLower();
                var owner = existing?.OrganizationId ?? _me.Id;
                var exists = await _db.Projects.AnyAsync(p => p.OrganizationId == owner && p.Id != (existing == null ? 0 : existing.Id)
                                                              && p.Status != ProjectStatus.Archived && p.Title.ToLower() == title);
                if (exists) ModelState.AddModelError(nameof(m.Title), "You already have a project with this title.");
            }
        }

        // The plain checklist of what is missing / wrong
        private List<string> Missing() =>
            ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage)
                .Where(e => !string.IsNullOrWhiteSpace(e)).Distinct().ToList();

        private static List<string> MissingForSubmit(Project p)
        {
            var list = new List<string>();
            if (string.IsNullOrWhiteSpace(p.Description) || p.Description.Length < 20) list.Add("a description (20+ characters)");
            if (string.IsNullOrWhiteSpace(p.Province) || string.IsNullOrWhiteSpace(p.District) || string.IsNullOrWhiteSpace(p.Sector)) list.Add("the location");
            if (!p.Documents.Any(d => d.Kind == DocumentKind.Zip) && string.IsNullOrWhiteSpace(p.ProjectLink)) list.Add("a ZIP package or a project link");
            return list;
        }

        private async Task SaveUploads(Project project, ProjectFormViewModel model)
        {
            if (model.ZipFile != null)
                project.Documents.Add(await _files.SaveAsync(model.ZipFile, DocumentKind.Zip, _me.Id));
            foreach (var f in model.Files ?? new List<IFormFile>())
                project.Documents.Add(await _files.SaveAsync(f, DocumentKind.Supporting, _me.Id));
        }

        // REJECTED -> SUBMITTED: intake choice cleared, new review cycle, same reviewers may decide again
        private static void StartNewCycle(Project p)
        {
            p.Status = ProjectStatus.Submitted;
            p.Mode = null;
            p.ReviewCycle++;
            p.SubmittedAt = DateTime.Now;
            p.DecidedAt = null;
            p.FinalReason = null;
            p.UpdatedAt = DateTime.Now;
        }

        private async Task OnSubmitted(Project project, bool resubmitted, string? note)
        {
            _activity.Log(project, _me.Id, resubmitted ? "Resubmitted" : "Submitted",
                resubmitted ? $"Resubmitted with revisions (review cycle {project.ReviewCycle}). {note}" : "Project submitted.");

            var deciders = await IdsWith(Permissions.FinalDecision);
            await NotifyAsync(deciders, "submission",
                resubmitted ? "Project resubmitted — needs your choice" : "New project — needs your choice",
                $"{project.ReferenceNumber} \"{project.Title}\" was {(resubmitted ? "resubmitted" : "submitted")}. Choose: review personally or assign reviewers.",
                project.Id);
            if (resubmitted && project.Reviewers.Any())
                await NotifyAsync(project.Reviewers.Select(r => r.ReviewerId), "submission", "A project you reviewed was resubmitted",
                    $"{project.ReferenceNumber} \"{project.Title}\" was resubmitted. A new review cycle will start after the Division Manager's choice.", project.Id);

            // First project filed -> account becomes fully active
            var owner = await _db.Users.FindAsync(project.OrganizationId);
            if (owner != null && owner.AccountStatus == AccountStatus.ActiveFirstProjectRequired)
                owner.AccountStatus = AccountStatus.Active;
        }

        // People who may be assigned as reviewers: Review permission, not the final approver, not the owner
        private async Task<List<User>> AssignableReviewers(int? ownerId = null)
        {
            var list = await CurrentUser.UsersWithPermissionAsync(_db, Permissions.Review);
            return list.Where(u => u.Id != ownerId && !CurrentUser.Effective(_db, u).Contains(Permissions.FinalDecision)).ToList();
        }

        private async Task<List<int>> IdsWith(string permission) =>
            (await CurrentUser.UsersWithPermissionAsync(_db, permission)).Select(u => u.Id).ToList();

        private async Task NotifyAsync(IEnumerable<int> userIds, string type, string subject, string body, int projectId)
        {
            foreach (var uid in userIds.Distinct().Where(u => u != _me.Id))
            {
                var user = await _db.Users.FindAsync(uid);
                if (user != null && user.IsActive)
                    await _email.NotifyAsync(user, type, subject, body, projectId);
            }
        }

        private static bool IsValidReason(string? text, out string error)
        {
            error = string.Empty;
            if (string.IsNullOrWhiteSpace(text)) { error = "A written reason is required."; return false; }
            if (text.Trim().Length > 1000) { error = "Keep the text under 1000 characters."; return false; }
            return true;
        }

        private IActionResult Back(int id, string error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        private IActionResult RedirectWithError(string action, int id, string error)
        {
            TempData["Error"] = error;
            return RedirectToAction(action, new { id });
        }

        private IActionResult BackTo(string? returnUrl, int id, string? error = null)
        {
            if (error != null) TempData["Error"] = error;
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl);
            return RedirectToAction(nameof(Details), new { id });
        }
    }
}
