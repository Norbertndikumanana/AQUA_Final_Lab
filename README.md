# AQUA — Project Submission & Review Platform

ASP.NET Core MVC (.NET 8) + PostgreSQL (Npgsql + Entity Framework Core).
Student: NDIKUMANA Norbert (26668) — Software Engineering.

## 1. The approval chain (the backbone of the app)

```
External company            Division Manager (final approver)        Reviewer
register → verify email → admin approves → "submit your first project" gate
create project (DRAFT)
submit ───────────────────▶ SUBMITTED  "Needs your choice"
                            ├─ REVIEW → IN_REVIEW (DM reviews personally)
                            └─ ASSIGN → pick 1–2 reviewers ─────────▶ IN_REVIEW
                                                     ◀── Approve / Reject INTERNALLY
                                                         (written reason, once per cycle)
                            "Awaiting your final decision"
◀──── APPROVED / REJECTED ── final decision + written reason
edit + resubmit ──▶ SUBMITTED (intake choice cleared, NEW cycle, same reviewers may decide again)
APPROVED → ARCHIVED (terminal, read-only)
```

Rules enforced in code (`Services/ProjectWorkflow.cs`) **and** in the UI (buttons are only shown when allowed):
- Nobody decides on a project they own. Every approve/reject needs a written reason.
- Reviewers never assign and never make the final call. Internal decisions do NOT change the status.
- ASSIGN mode: final approval needs an internal approval; final rejection needs any internal decision.
- Admins cannot make final decisions unless granted the `FinalDecision` permission on their account.
- External users see only their projects; reviewers only their dockets; DM / Super Reviewer / Admin see all.
- Every step is written to the timeline (ActivityLogs) with actor and time, and survives resubmissions.

FR-13 (request additional information) is covered by **Reject + Resubmit**: the written reason tells the
company what is missing, and the resubmission starts a new review cycle with full history.

## 2. Run it
1. Open **Aqua.sln** in Visual Studio 2022 (ASP.NET workload, .NET 8).
2. PostgreSQL on `localhost:5432`. Connection string (`Aqua/appsettings.json`):
   `Host=localhost;Port=5432;Database=aqua1;Username=postgres;Password=p@ssword2025`
3. Press **F5**. The app creates database `aqua1`, all tables and demo data (`Data/DbInitializer.cs`).
   **If you ran the first version before**, the old `aqua1` schema is detected and the database is
   rebuilt automatically (Development only — the demo data is reset).

## 3. Demo accounts (password `Pass@123`)
| Email | Role |
|---|---|
| admin@gmail.com | Admin |
| manager@gmail.com | Division Manager (final approver) |
| superreviewer@gmail.com | Super Reviewer (read-only oversight) |
| reviewer@gmail.com, reviewer2@gmail.com | Reviewer |
| external@gmail.com | External Company (Blue Water Ltd) |
| newcompany@gmail.com | Company waiting for admin approval |

Sample projects cover every stage: draft, submitted, in review, awaiting final decision, approved, returned.

Email is off by default: notifications are saved in the app, and in Development the 6-digit
verification / sign-in codes are shown on screen. Turn on real email in **App Management → Email**.

## 4. Pages
Landing · Sign in (+ optional email code) · Register → Check your email → Pending approval → First project gate ·
Dashboard (one per role) · Projects · New / Edit project · Project detail (workflow card) · Assign Reviewer (docket flow) ·
Reviews (3 queues + Decided) · Reports (CSV + print/PDF) · Notifications · Messages · App Management
(Users, Roles, Branding, Appearance, Security, System, Email, Support) · Audit log · Settings & Profile.

## 5. Structure
```
Aqua/
├── Controllers/   Account, Home, Projects, Reviews, Reports, Notifications, Messages, AppManagement, Users
├── Data/          AppDbContext (tables + relations), DbInitializer (create + seed)
├── Filters/       RequirePermission attribute, AccountGate (first-project gate, maintenance, disabled users)
├── Models/        User, AppRole, UserPermission, Project, ProjectReviewer, ReviewDecision, ProjectNote,
│                  ProjectDocument, ActivityLog, Notification, Message, AppSetting, Enums (+ ViewModels/)
├── Services/      ProjectWorkflow (the rules), CurrentUser (permissions), SettingsService, EmailSender,
│                  FileStorage, ActivityLogger, RwandaLocations
├── Views/         Razor views per controller + Shared partials (modals, queues, timeline, charts)
└── wwwroot/       css/site.css (all design tokens), js/site.js, uploads/branding
```

## 6. Database tables
Users · AppRoles · UserPermissions · Projects · ProjectReviewers (max 2 per project) · ReviewDecisions
(internal/final, one per reviewer per cycle — unique index) · ProjectNotes · ProjectDocuments · ActivityLogs ·
Notifications · Messages · AppSettings.

## 7. CRUD (marking guide)
- **Projects**: create (draft/submit), list + search/filter, details, edit, delete (confirmation page).
- **Users** (admin): create, list, edit (role, status, permission overrides), enable/disable, delete.
- **Roles** (admin): create, edit, delete custom roles from permission checkboxes.
- Validation: required fields, formats, ranges, ZIP-or-link rule, duplicate email / title / role name,
  plain checklist of what is missing. Errors shown in a red alert; success as a toast.

## 8. Not included / simplified
- Sectors: suggestions for the three Kigali districts; for other districts the sector is typed.
- Language choice (EN / KIN / FR) is saved on the profile; the screens are in English.
- Pages render on the server, so there are no skeleton loaders (pages never load blank).
- `EnsureCreated()` instead of migrations (see below to switch).

## 9. Migrations instead of EnsureCreated (optional)
Replace `EnsureCreated()` with `Migrate()` in `DbInitializer`, drop `aqua1`, then in Package Manager Console:
`Add-Migration InitialCreate` and `Update-Database`.
