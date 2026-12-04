using Aqua.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Aqua.Data
{
    // Creates the tables and adds the default roles, accounts, settings and sample projects.
    public static class DbInitializer
    {
        public const string DefaultPassword = "Pass@123";

        // Increase this number whenever the models change, so an old development database is rebuilt
        public const string SchemaVersion = "2";

        public static void Initialize(AppDbContext db, bool isDevelopment, ILogger logger)
        {
            db.Database.EnsureCreated();

            // Is the existing database from an older version of the app?
            bool outdated;
            try
            {
                var version = db.AppSettings.Where(s => s.Key == "SchemaVersion").Select(s => s.Value).FirstOrDefault();
                outdated = version != SchemaVersion && db.Users.Any();
            }
            catch
            {
                outdated = true; // AppSettings table does not exist -> old schema
            }

            if (outdated)
            {
                if (!isDevelopment)
                    throw new InvalidOperationException("The database 'aqua1' was created by an older version of AQUA. Drop it and restart.");

                logger.LogWarning("Old database schema found. Recreating database (development only, demo data is reset).");
                db.Database.EnsureDeleted();
                db.Database.EnsureCreated();
            }

            if (db.Users.Any())
                return;

            Seed(db);
        }

        private static void Seed(AppDbContext db)
        {
            // ---------- Roles ----------
            foreach (var (name, perms) in Permissions.BaseRoles)
            {
                db.AppRoles.Add(new AppRole
                {
                    Name = name,
                    IsBase = true,
                    Description = name switch
                    {
                        Roles.Admin => "System operator: users, roles, branding and settings",
                        Roles.DivisionManager => "Intake choice and final approver (GMHR)",
                        Roles.SuperReviewer => "Read-only oversight of all projects",
                        Roles.Reviewer => "Technical evaluator: internal decisions",
                        _ => "Company that submits projects"
                    },
                    Permissions = string.Join(",", perms)
                });
            }

            // ---------- Settings ----------
            var settings = new Dictionary<string, string>
            {
                ["SchemaVersion"] = SchemaVersion,
                ["BoardName"] = "Rwanda Water Board",
                ["SystemName"] = "AQUA Project Review",
                ["AccentColor"] = "#005baa",
                ["Density"] = "comfortable",
                ["MinPasswordLength"] = "8",
                ["SessionHours"] = "8",
                ["LockoutAttempts"] = "5",
                ["AllowRegistration"] = "true",
                ["RequireEmailVerification"] = "true",
                ["MaintenanceMode"] = "false",
                ["SmtpEnabled"] = "false",
                ["SmtpHost"] = "smtp.gmail.com",
                ["SmtpPort"] = "587",
                ["SmtpUser"] = "",
                ["SmtpPassword"] = "",
                ["SmtpFrom"] = "noreply@aqua.local",
                ["SupportEmail"] = "support@aqua.local",
                ["SupportPhone"] = "+250 788 000 000",
                ["SupportPhone2"] = ""
            };
            foreach (var s in settings)
                db.AppSettings.Add(new AppSetting { Key = s.Key, Value = s.Value });

            // ---------- Accounts ----------
            var hasher = new PasswordHasher<User>();
            User Make(string name, string email, string role, string? org = null)
            {
                var u = new User
                {
                    FullName = name, Email = email, Role = role, OrganizationName = org,
                    AccountStatus = AccountStatus.Active, IsActive = true, CreatedAt = DateTime.Now.AddDays(-40)
                };
                u.PasswordHash = hasher.HashPassword(u, DefaultPassword);
                return u;
            }

            var admin = Make("System Administrator", "admin@gmail.com", Roles.Admin, "AQUA");
            var dm = Make("Grace Mukamana", "manager@gmail.com", Roles.DivisionManager, "AQUA");
            var superReviewer = Make("Super Reviewer", "superreviewer@gmail.com", Roles.SuperReviewer, "AQUA");
            var reviewer = Make("Eric Habimana", "reviewer@gmail.com", Roles.Reviewer, "AQUA");
            var reviewer2 = Make("Alice Uwase", "reviewer2@gmail.com", Roles.Reviewer, "AQUA");
            var external = Make("External Contact", "external@gmail.com", Roles.External, "Blue Water Ltd");
            external.PhoneNumber = "0788123456";

            // A company waiting for admin approval (shows in "Pending registrations")
            var pending = Make("New Company Owner", "newcompany@gmail.com", Roles.External, "Green Hills Engineering");
            pending.AccountStatus = AccountStatus.PendingAdminReview;
            pending.CreatedAt = DateTime.Now.AddDays(-1);

            db.Users.AddRange(admin, dm, superReviewer, reviewer, reviewer2, external, pending);
            db.SaveChanges();

            // ---------- Sample projects (one per stage) ----------
            Project P(string title, ProjectStatus status, ProjectCategory cat, string province, string district, string sector, int daysAgo)
            {
                return new Project
                {
                    ReferenceNumber = "TMP-" + Guid.NewGuid().ToString("N"),
                    Title = title,
                    Description = "Sample project used to demonstrate the AQUA review flow. " + title + ".",
                    Category = cat, Province = province, District = district, Sector = sector,
                    Budget = 250000m + daysAgo * 10000, DurationMonths = 6,
                    Status = status, OrganizationId = external.Id,
                    CreatedAt = DateTime.Now.AddDays(-daysAgo - 1),
                    SubmittedAt = status == ProjectStatus.Draft ? null : DateTime.Now.AddDays(-daysAgo),
                    DueDate = DateTime.Today.AddDays(30 - daysAgo),
                    UpdatedAt = DateTime.Now.AddDays(-daysAgo / 2),
                    ProjectLink = "https://example.org/projects/" + daysAgo
                };
            }

            var draft = P("Rainwater Harvesting for Schools", ProjectStatus.Draft, ProjectCategory.WaterSupply, "Kigali City", "Gasabo", "Kimironko", 1);
            var submitted = P("Rural Borehole Drilling", ProjectStatus.Submitted, ProjectCategory.WaterSupply, "Eastern Province", "Bugesera", "Nyamata", 3);
            var inReview = P("School Sanitation Upgrade", ProjectStatus.InReview, ProjectCategory.Sanitation, "Kigali City", "Kicukiro", "Gikondo", 12);
            var awaitingFinal = P("Wetland Restoration Nyabugogo", ProjectStatus.InReview, ProjectCategory.Environment, "Kigali City", "Nyarugenge", "Kigali", 20);
            var approved = P("Community Water Treatment Plant", ProjectStatus.Approved, ProjectCategory.Infrastructure, "Southern Province", "Huye", "Ngoma", 40);
            var rejected = P("Irrigation Canal Extension", ProjectStatus.Rejected, ProjectCategory.Irrigation, "Eastern Province", "Nyagatare", "Karangazi", 35);

            inReview.Mode = ReviewMode.Assign;
            awaitingFinal.Mode = ReviewMode.Assign;
            approved.Mode = ReviewMode.Assign;
            rejected.Mode = ReviewMode.Review;
            approved.FinalReason = "Complete documents, realistic budget and strong community impact.";
            approved.DecidedAt = DateTime.Now.AddDays(-25);
            rejected.FinalReason = "Budget is not justified. Please add a detailed cost breakdown and resubmit.";
            rejected.DecidedAt = DateTime.Now.AddDays(-30);

            var all = new[] { draft, submitted, inReview, awaitingFinal, approved, rejected };
            db.Projects.AddRange(all);
            db.SaveChanges();
            foreach (var p in all)
                p.ReferenceNumber = Project.BuildReference(p.Id);

            db.ProjectReviewers.AddRange(
                new ProjectReviewer { ProjectId = inReview.Id, ReviewerId = reviewer.Id, AssignedAt = DateTime.Now.AddDays(-10) },
                new ProjectReviewer { ProjectId = awaitingFinal.Id, ReviewerId = reviewer.Id, AssignedAt = DateTime.Now.AddDays(-18) },
                new ProjectReviewer { ProjectId = awaitingFinal.Id, ReviewerId = reviewer2.Id, AssignedAt = DateTime.Now.AddDays(-18) },
                new ProjectReviewer { ProjectId = approved.Id, ReviewerId = reviewer2.Id, AssignedAt = DateTime.Now.AddDays(-38) });

            db.ReviewDecisions.AddRange(
                new ReviewDecision { ProjectId = awaitingFinal.Id, UserId = reviewer.Id, Cycle = 1, Level = DecisionLevel.Internal, Approved = true, Reason = "Technically sound. Site survey and costs are complete.", CreatedAt = DateTime.Now.AddDays(-6) },
                new ReviewDecision { ProjectId = approved.Id, UserId = reviewer2.Id, Cycle = 1, Level = DecisionLevel.Internal, Approved = true, Reason = "All documents verified.", CreatedAt = DateTime.Now.AddDays(-28) },
                new ReviewDecision { ProjectId = approved.Id, UserId = dm.Id, Cycle = 1, Level = DecisionLevel.Final, Approved = true, Reason = approved.FinalReason!, CreatedAt = DateTime.Now.AddDays(-25) },
                new ReviewDecision { ProjectId = rejected.Id, UserId = dm.Id, Cycle = 1, Level = DecisionLevel.Final, Approved = false, Reason = rejected.FinalReason!, CreatedAt = DateTime.Now.AddDays(-30) });

            db.ProjectNotes.Add(new ProjectNote { ProjectId = inReview.Id, UserId = reviewer.Id, Text = "Checking the site plans before deciding.", CreatedAt = DateTime.Now.AddDays(-4) });

            void Log(Project p, User u, string action, string details, int daysAgo) =>
                db.ActivityLogs.Add(new ActivityLog { ProjectId = p.Id, UserId = u.Id, Action = action, Details = details, CreatedAt = DateTime.Now.AddDays(-daysAgo) });

            Log(draft, external, "Created", "Draft created.", 2);
            Log(submitted, external, "Submitted", "Project submitted.", 3);
            Log(inReview, external, "Submitted", "Project submitted.", 12);
            Log(inReview, dm, "Assigned", "Assigned to Eric Habimana.", 10);
            Log(awaitingFinal, external, "Submitted", "Project submitted.", 20);
            Log(awaitingFinal, dm, "Assigned", "Assigned to Eric Habimana and Alice Uwase.", 18);
            Log(awaitingFinal, reviewer, "Internal approval", "Eric Habimana approved internally.", 6);
            Log(approved, external, "Submitted", "Project submitted.", 40);
            Log(approved, dm, "Assigned", "Assigned to Alice Uwase.", 38);
            Log(approved, reviewer2, "Internal approval", "Alice Uwase approved internally.", 28);
            Log(approved, dm, "Final approval", "Approved by the Division Manager.", 25);
            Log(rejected, external, "Submitted", "Project submitted.", 35);
            Log(rejected, dm, "Review personally", "The Division Manager chose to review personally.", 33);
            Log(rejected, dm, "Final rejection", "Rejected by the Division Manager.", 30);

            db.Messages.Add(new Message { SenderId = dm.Id, RecipientId = external.Id, Body = "Hello, please add a cost breakdown for the irrigation project before resubmitting.", CreatedAt = DateTime.Now.AddDays(-29) });

            db.SaveChanges();
        }
    }
}
