using Aqua.Models;

namespace Aqua.Services
{
    // What the current user may do with ONE project right now.
    // Used by the controller (to block actions) and by the views (to show only usable buttons).
    public class WorkflowState
    {
        public bool IsOwner { get; set; }
        public bool IsAssignedReviewer { get; set; }

        public bool CanEdit { get; set; }
        public bool CanSubmit { get; set; }
        public bool CanResubmit { get; set; }
        public bool CanDelete { get; set; }
        public bool CanChooseIntake { get; set; }       // "Review personally" / "Assign reviewers"
        public bool CanAssign { get; set; }             // assign or replace reviewers (ASSIGN mode)
        public bool CanInternalDecide { get; set; }     // reviewer, once per cycle
        public bool HasDecidedInternally { get; set; }
        public bool? MyInternalApproved { get; set; }
        public bool CanFinalApprove { get; set; }
        public bool CanFinalReject { get; set; }
        public bool CanArchive { get; set; }
        public bool CanAddNote { get; set; }
        public bool CanSeeNotes { get; set; }

        public bool HasAnyInternal { get; set; }
        public bool HasInternalApproval { get; set; }

        // One-line explanation for the read-only state
        public string Explanation { get; set; } = string.Empty;
    }

    public static class ProjectWorkflow
    {
        public const int MaxReviewers = 2;

        // project must include Reviewers and Decisions
        public static WorkflowState For(Project p, CurrentUser me)
        {
            var s = new WorkflowState();
            var userId = me.Id;
            s.IsOwner = p.OrganizationId == userId;
            s.IsAssignedReviewer = p.Reviewers.Any(r => r.ReviewerId == userId);

            var cycleInternal = p.Decisions.Where(d => d.Cycle == p.ReviewCycle && d.Level == DecisionLevel.Internal).ToList();
            s.HasAnyInternal = cycleInternal.Any();
            s.HasInternalApproval = cycleInternal.Any(d => d.Approved);

            var mine = cycleInternal.FirstOrDefault(d => d.UserId == userId);
            s.HasDecidedInternally = mine != null;
            s.MyInternalApproved = mine?.Approved;

            var editableStatus = p.Status == ProjectStatus.Draft || p.Status == ProjectStatus.Submitted || p.Status == ProjectStatus.Rejected;

            // ----- Owner (external company) -----
            s.CanEdit = s.IsOwner && editableStatus;
            s.CanSubmit = s.IsOwner && p.Status == ProjectStatus.Draft;
            s.CanResubmit = s.IsOwner && p.Status == ProjectStatus.Rejected;
            s.CanDelete = me.Has(Permissions.DeleteProjects) && p.Status != ProjectStatus.Archived
                          || (s.IsOwner && p.Status == ProjectStatus.Draft);

            // A decision-maker may never decide on a project they own
            var canDecideHere = !s.IsOwner;

            // ----- Step 3: intake (Division Manager) -----
            s.CanChooseIntake = canDecideHere && me.Has(Permissions.FinalDecision)
                                && p.Status == ProjectStatus.Submitted && p.Mode == null;

            // ----- Assign / replace reviewers -----
            s.CanAssign = canDecideHere && me.Has(Permissions.AssignReviewer)
                          && (s.CanChooseIntake || (p.Status == ProjectStatus.InReview && p.Mode == ReviewMode.Assign));

            // ----- Step 4: technical review (assigned reviewers only) -----
            s.CanInternalDecide = canDecideHere && me.Has(Permissions.Review) && s.IsAssignedReviewer
                                  && p.Status == ProjectStatus.InReview && p.Mode == ReviewMode.Assign
                                  && !s.HasDecidedInternally;

            // ----- Step 5: final decision (Division Manager) -----
            var finalStage = canDecideHere && me.Has(Permissions.FinalDecision) && p.Status == ProjectStatus.InReview;
            if (finalStage && p.Mode == ReviewMode.Review)
            {
                // REVIEW mode: the DM's decision is the review
                s.CanFinalApprove = true;
                s.CanFinalReject = true;
            }
            else if (finalStage && p.Mode == ReviewMode.Assign)
            {
                s.CanFinalApprove = s.HasInternalApproval;   // needs an internal approval
                s.CanFinalReject = s.HasAnyInternal;         // needs any internal decision
            }

            // ----- Step 7: close -----
            s.CanArchive = p.Status == ProjectStatus.Approved
                           && (me.Has(Permissions.FinalDecision) || me.Has(Permissions.DeleteProjects));

            // ----- Notes (internal only) -----
            s.CanSeeNotes = !s.IsOwner && (me.Has(Permissions.ViewAllProjects) || s.IsAssignedReviewer);
            s.CanAddNote = !s.IsOwner && me.Has(Permissions.AddNotes)
                           && (s.IsAssignedReviewer || me.Has(Permissions.FinalDecision))
                           && p.Status != ProjectStatus.Archived;

            s.Explanation = Explain(p, s);
            return s;
        }

        private static string Explain(Project p, WorkflowState s) => p.Status switch
        {
            ProjectStatus.Draft => s.IsOwner ? "This project is a draft. Complete it and submit when ready." : "Draft — not submitted yet.",
            ProjectStatus.Submitted => p.Mode == null
                ? "Submitted. Waiting for the Division Manager to choose: review personally or assign reviewers."
                : "Submitted.",
            ProjectStatus.InReview => p.Mode == ReviewMode.Review
                ? "In review by the Division Manager."
                : s.HasAnyInternal
                    ? "Reviewer decision recorded. Awaiting the Division Manager's final decision."
                    : "In technical review by the assigned reviewer(s).",
            ProjectStatus.Approved => "Approved by the Division Manager.",
            ProjectStatus.Rejected => s.IsOwner
                ? "Returned to you. Edit the project and resubmit with revisions."
                : "Rejected and returned to the company.",
            ProjectStatus.Archived => "Archived. This project is read-only.",
            _ => string.Empty
        };
    }
}
