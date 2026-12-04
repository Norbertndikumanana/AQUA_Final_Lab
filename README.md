# AQUA: Project Submission & Review Platform

AQUA is a server-rendered web application where **external companies submit water-sector project proposals** (water supply, sanitation, irrigation and similar) and **internal staff review and decide on them** through a controlled, fully audited approval workflow.

It is built with **ASP.NET Core MVC (.NET 8)**, **Entity Framework Core** and **PostgreSQL**, and uses cookie authentication with a permission-based authorization model.

> **Author:** NDIKUMANA Norbert (26668), Software Engineering, Final Exam project

---

## Table of contents

1. [Features](#1-features)
2. [Technology stack](#2-technology-stack)
3. [Architecture](#3-architecture)
4. [The approval workflow](#4-the-approval-workflow)
5. [Roles and permissions](#5-roles-and-permissions)
6. [Data model](#6-data-model)
7. [Security](#7-security)
8. [Getting started](#8-getting-started)
9. [Demo accounts and seed data](#9-demo-accounts-and-seed-data)
10. [Project structure](#10-project-structure)
11. [Routes and pages](#11-routes-and-pages)
12. [Configuration](#12-configuration)
13. [Database migrations (optional)](#13-database-migrations-optional)
14. [Known limitations](#14-known-limitations)

---

## 1. Features

| Area | What it does |
|---|---|
| **Registration and onboarding** | Companies register, verify their email with a 6-digit code, wait for admin approval, then must submit a first project before using the rest of the app. |
| **Project management** | Create, edit, delete and search projects. Each has a unique reference (`P-<id>`), category, Rwanda location (province, district, sector), budget, duration, a ZIP package and supporting documents. |
| **Approval workflow** | Draft, Submitted, In Review, Approved or Rejected, then Archived. Server-side rules are enforced in one place (`ProjectWorkflow`). |
| **Reviewer assignment** | The Division Manager reviews a project personally or assigns **1 to 2 reviewers**, who give written internal decisions. |
| **Resubmission cycles** | A rejected project can be edited and resubmitted. This starts a new review cycle while the full history is kept. |
| **Audit trail** | Every action is written to `ActivityLogs` with actor and timestamp, and shown as a timeline. |
| **Notifications and messaging** | In-app notifications (mirrored to email when enabled) and direct user-to-user messages with polling. |
| **Reports** | Filterable reports with CSV export and a print/PDF view. |
| **Administration** | User CRUD, custom roles built from permission checkboxes, per-user permission overrides, branding, appearance, security, email and system settings. |
| **Security** | Hashed passwords, optional email two-step sign-in, account lockout, anti-forgery tokens, permission checks on every action. |

---

## 2. Technology stack

| Layer | Technology |
|---|---|
| Runtime / framework | .NET 8, ASP.NET Core MVC (Razor views) |
| ORM | Entity Framework Core 8 (`Npgsql.EntityFrameworkCore.PostgreSQL` 8.0.4) |
| Database | PostgreSQL |
| Authentication | Cookie authentication (`CookieAuthenticationDefaults`) |
| Password hashing | ASP.NET Core `PasswordHasher<User>` |
| Frontend | Server-rendered Razor, a single hand-written stylesheet (`site.css`) and vanilla JS (`site.js`) |
| Web server | Kestrel (60 MB request limit for ZIP uploads) |

---

## 3. Architecture

AQUA is a classic **layered MVC** application. Business rules sit in a service layer instead of controllers or views.

```
 Browser
    |  HTTP
    v
 Middleware pipeline:  HTTPS redirect > static files > routing > authentication > authorization
    |
    v
 MVC filters:  AccountGateFilter (global)   RequirePermission (per action)
    |
    v
 Controllers (thin)  --uses-->  Services (rules, permissions, email, files, logging)
    |                                   |
    v                                   v
 Razor views                    AppDbContext (EF Core)  -->  PostgreSQL
```

Design decisions:

- **A single source of truth for workflow rules.** `ProjectWorkflow.For(project, currentUser)` returns a `WorkflowState` object of booleans (`CanEdit`, `CanAssign`, `CanInternalDecide`, `CanFinalApprove` and so on). Controllers use it to **reject illegal actions**, and views use the same object to **show only the buttons that are allowed**. The UI and the server therefore cannot disagree.
- **Permissions, not role names.** Code checks `me.Has(Permissions.FinalDecision)` instead of `role == "DivisionManager"`. Roles are only named sets of permissions, so admins can create custom roles without code changes.
- **Cross-cutting concerns as filters.** `AccountGateFilter` applies globally and handles the first-project gate, maintenance mode and disabled accounts. `[RequirePermission]` guards individual actions.
- **Settings in the database.** Branding, email and security options are stored in the `AppSettings` key/value table and read through `SettingsService`, so they can be changed at runtime from the UI.
- **Startup initialization.** `DbInitializer` creates the schema and seeds demo data on startup. In Development it also detects an outdated schema and rebuilds it.

---

## 4. The approval workflow

```
 EXTERNAL COMPANY                DIVISION MANAGER (DM)                 REVIEWER(S)
 ----------------                ---------------------                 -----------
 register > verify email
        > admin approves
        > first-project gate
 create project  (DRAFT)
 submit ------------------>  SUBMITTED  "Needs your choice"
                              |
                              |-- REVIEW mode: DM reviews personally --> IN_REVIEW
                              |
                              '-- ASSIGN mode: pick 1-2 reviewers ----> IN_REVIEW
                                                                         |
                                                    internal approve / reject
                                                    (written reason, once per cycle)
                                                                         |
                              "Awaiting final decision"  <---------------'
 <------ APPROVED / REJECTED -- final decision + written reason
 edit and resubmit ---------->  SUBMITTED   (new review cycle, intake choice cleared)

 APPROVED --> ARCHIVED   (terminal, read-only)
```

### Rules enforced server-side (`Services/ProjectWorkflow.cs`)

| Rule | Detail |
|---|---|
| **No self-decisions** | Nobody can decide on a project they own. |
| **Written reasons** | Every approve or reject (internal or final) requires a reason. |
| **Reviewers are advisory** | Reviewers never assign and never make the final call. Internal decisions **do not change the status**. |
| **ASSIGN-mode gating** | Final **approval** requires at least one internal approval. Final **rejection** requires at least one internal decision of any kind. |
| **REVIEW-mode** | The DM's own decision is the review, so no internal step is needed. |
| **One internal decision per reviewer per cycle** | Enforced by a unique database index. |
| **Max 2 reviewers per project** | `ProjectWorkflow.MaxReviewers = 2`. |
| **Admin needs a grant to decide** | Admins have no `FinalDecision` permission by default and can only be granted it per user. |
| **Visibility scoping** | Companies see only their own projects, reviewers only their assigned dockets. DM, Super Reviewer and Admin see everything. |
| **Resubmission** | Rejected, then edit, then resubmit. `ReviewCycle` increments and old decisions and timeline entries remain. |

The requirement to *request additional information* is covered by **Reject + Resubmit**. The written rejection reason tells the company what is missing, and the resubmission opens a new cycle with full history.

---

## 5. Roles and permissions

Everything a user can do is a **permission** (`Models/Enums.cs`). A role is a set of permissions. A user may also have **per-user overrides** (grant or deny) stored in `UserPermissions`.

| Permission | Admin | Division Manager | Super Reviewer | Reviewer | External |
|---|:-:|:-:|:-:|:-:|:-:|
| `ViewAllProjects` | yes | yes | yes | | |
| `SubmitProjects` | | | | | yes |
| `DeleteProjects` | yes | | | | |
| `AssignReviewer` | yes | yes | | | |
| `Review` (internal decision) | | yes | | yes | |
| `FinalDecision` | | yes | | | |
| `AddNotes` | | yes | | yes | |
| `ViewReports` | yes | yes | yes | | |
| `ManageUsers` | yes | | | | |
| `UpdateRoles` | yes | | | | |
| `ManageBranding` | yes | | | | |
| `ChangePassword` | yes | yes | yes | yes | yes |

The five base roles are fixed. Admins can create, edit and delete **custom roles** from permission checkboxes in App Management.

---

## 6. Data model

Twelve tables, all defined in `Models/` and configured in `Controllers/Data/AppDbContext.cs`.

```
Users 1---* Projects (owner / OrganizationId)
Users *---* Projects via ProjectReviewers (max 2 per project)
Projects 1---* ReviewDecisions   (Level: Internal | Final, per Cycle)
Projects 1---* ProjectNotes
Projects 1---* ProjectDocuments  (Kind: Zip | Supporting)
Projects 1---* ActivityLogs
Users    1---* UserPermissions   (per-user grant / deny)
Users    1---* Notifications
Users    1---* Messages          (sender and recipient)
AppRoles, AppSettings            (roles and key/value config)
```

| Table | Purpose |
|---|---|
| `Users` | All accounts. Stores the password hash, role name, account status, email and MFA codes, lockout counters and language. |
| `AppRoles` | Base and custom roles. Permissions are stored as a comma-separated list. |
| `UserPermissions` | Per-user permission overrides. |
| `Projects` | The main entity: status, intake `Mode`, `ReviewCycle`, dates, final reason. |
| `ProjectReviewers` | Reviewer assignments. |
| `ReviewDecisions` | Internal and final decisions with reasons. |
| `ProjectNotes` | Staff-only notes. Companies cannot see them. |
| `ProjectDocuments` | File metadata. Files are stored on disk under a unique generated name. |
| `ActivityLogs` | The audit trail. |
| `Notifications` | In-app copy of every email. |
| `Messages` | Direct messages between users. |
| `AppSettings` | Runtime configuration. |

**Integrity constraints (unique indexes):**

| Index | Guarantees |
|---|---|
| `Users.Email` | No duplicate accounts. |
| `AppRoles.Name` | No duplicate role names. |
| `Projects.ReferenceNumber` | Unique project references. |
| `UserPermissions (UserId, Permission)` | One override per user and permission. |
| `ProjectReviewers (ProjectId, ReviewerId)` | A reviewer is assigned to a project only once. |
| `ReviewDecisions (ProjectId, UserId, Cycle, Level)` | One decision per person, per cycle, per level. |

---

## 7. Security

| Concern | Implementation |
|---|---|
| **Password storage** | `PasswordHasher<User>` (salted PBKDF2). Plain-text passwords are never stored. |
| **Brute-force protection** | Failed logins are counted per user. After the configured limit (default **5**, setting `LockoutAttempts`) the account is locked for **15 minutes**. |
| **Two-step sign-in** | Optional email one-time code (`MfaEnabled`), with an expiry timestamp. |
| **Email verification** | 6-digit code with an expiry. |
| **CSRF** | `[ValidateAntiForgeryToken]` on state-changing POST actions. |
| **Authorization** | `[Authorize]` on controllers, `[RequirePermission]` on actions, plus per-project checks through `WorkflowState`. |
| **Account gate** | A global filter blocks disabled users, enforces maintenance mode and forces new companies through the first-project step. |
| **File uploads** | Stored under generated names, never the user-supplied name. Size is capped at 60 MB. |
| **Auditability** | All significant actions are logged with the actor. |

---

## 8. Getting started

### Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- PostgreSQL running on `localhost:5432`
- Visual Studio 2022 with the ASP.NET workload (optional; the CLI works too)

### Run it

```bash
# 1. Clone
git clone https://github.com/Norbertndikumanana/AQUA_Final_Lab.git
cd AQUA_Final_Lab

# 2. Set your PostgreSQL password in Aqua/appsettings.json (see Configuration),
#    or keep secrets out of the file with user-secrets:
cd Aqua
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=aqua1;Username=postgres;Password=<your-password>"

# 3. Run
dotnet run --launch-profile https
```

On first start the application:

1. connects to PostgreSQL and creates the database `aqua1` with all tables,
2. seeds roles, demo users and sample projects,
3. serves the site at `https://localhost:7080` (HTTP: `http://localhost:5080`).

Alternatively, open `Aqua.sln` in Visual Studio and press **F5**.

---

## 9. Demo accounts and seed data

All seeded accounts use the password **`Pass@123`**. These are demo-only credentials. Change or remove them before any real deployment.

| Email | Role |
|---|---|
| `admin@gmail.com` | Admin |
| `manager@gmail.com` | Division Manager (final approver) |
| `superreviewer@gmail.com` | Super Reviewer (read-only oversight) |
| `reviewer@gmail.com`, `reviewer2@gmail.com` | Reviewer |
| `external@gmail.com` | External Company (Blue Water Ltd) |
| `newcompany@gmail.com` | Company awaiting admin approval |

Sample projects cover every stage: draft, submitted, in review, awaiting final decision, approved and returned.

**Email behaviour:** email is **disabled by default**. Notifications are still saved in the app. In Development, 6-digit verification and sign-in codes are **shown on screen**, so the full flow can be tested with no SMTP server. Enable real email under **App Management > Email**.

---

## 10. Project structure

```
Aqua.sln
Aqua/
|-- Program.cs                     DI container, auth, middleware pipeline, DB bootstrap
|-- appsettings.json               Connection string and email settings
|-- Controllers/
|   |-- AccountController.cs       Login, MFA, register, verify email, profile, password
|   |-- HomeController.cs          Landing page, role-specific dashboards, error pages
|   |-- ProjectsController.cs      CRUD, submit/resubmit, assign, decisions, notes, downloads
|   |-- ReviewsController.cs       Reviewer and DM work queues
|   |-- ReportsController.cs       Reports, CSV export, audit log
|   |-- NotificationsController.cs
|   |-- MessagesController.cs      Conversations and polling
|   |-- UsersController.cs         User CRUD (admin)
|   |-- AppManagementController.cs Settings, branding, roles, registration approvals
|   `-- Data/
|       |-- AppDbContext.cs        DbSets, relations, unique indexes
|       `-- DbInitializer.cs       Schema creation and demo seeding
|-- Models/                        Entities, enums, permission catalogue, ViewModels/
|-- Services/
|   |-- ProjectWorkflow.cs         The workflow rules (WorkflowState)
|   |-- CurrentUser.cs             Resolves the signed-in user's effective permissions
|   |-- Filters.cs                 RequirePermission and AccountGateFilter
|   |-- SettingsService.cs         Typed access to AppSettings
|   |-- EmailSender.cs             SMTP sender and in-app notification writer
|   |-- FileStorage.cs             Upload, download and delete files on disk
|   |-- ActivityLogger.cs          Audit trail writer
|   |-- RwandaLocations.cs         Province, district and sector data
|   `-- AppHelpers.cs              Claims, enum and UI helpers
|-- Views/                         Razor views per controller, plus Shared/ partials
`-- wwwroot/                       css/site.css (design tokens), js/site.js, uploads/branding
```

---

## 11. Routes and pages

Conventional routing: `{controller=Home}/{action=Index}/{id?}`.

| Group | Pages |
|---|---|
| **Public** | Landing, Sign in (+ email code), Register, Verify email, Pending approval, Registration closed, Access denied |
| **All signed-in users** | Dashboard (one per role), Notifications, Messages, Settings and Profile |
| **Companies** | First-project gate, New/Edit project, Project detail with the workflow card |
| **Staff** | Projects list, Assign Reviewer (docket flow), Reviews (3 queues + Decided), Reports (CSV and print/PDF), Audit log |
| **Admin** | App Management (Users, Roles, Branding, Appearance, Security, System, Email, Support) |

---

## 12. Configuration

`Aqua/appsettings.json`:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Port=5432;Database=aqua1;Username=postgres;Password=CHANGE_ME"
  },
  "EmailSettings": {
    "Enabled": false,
    "SmtpHost": "smtp.gmail.com",
    "SmtpPort": 587,
    "UseSsl": true,
    "Username": "",
    "Password": "",
    "FromEmail": "noreply@aqua.local",
    "FromName": "AQUA System"
  }
}
```

| Setting | Meaning |
|---|---|
| `ConnectionStrings:DefaultConnection` | PostgreSQL connection. Replace `CHANGE_ME`. |
| `EmailSettings:*` | SMTP options, also editable at runtime under App Management > Email. |
| `LockoutAttempts` (AppSettings table) | Failed logins before a 15-minute lockout. Default 5. |

Do not commit real credentials. Use `dotnet user-secrets` in development and environment variables (`ConnectionStrings__DefaultConnection`) in production.

---

## 13. Database migrations (optional)

The project uses `EnsureCreated()` for simplicity. To switch to EF Core migrations:

1. In `DbInitializer`, replace `EnsureCreated()` with `Migrate()`.
2. Drop the `aqua1` database.
3. Run:

```bash
dotnet ef migrations add InitialCreate
dotnet ef database update
```

---

## 14. Known limitations

- **Sectors:** suggestions are provided for the three Kigali districts. For other districts the sector is typed in.
- **Language:** the preferred language (EN / KIN / FR) is saved on the profile, but the screens are English only.
- **Schema management:** `EnsureCreated()` cannot evolve an existing schema. Use migrations for production.
- **Uploads:** files are stored on the local disk and are not suited to multi-server deployments without shared storage.
- **Tests:** there is no automated test suite yet. The workflow rules in `ProjectWorkflow` are pure functions and are a good first unit-test target.
