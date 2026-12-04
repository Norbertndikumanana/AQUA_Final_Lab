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
    // 11) App Management (Admin): Users · Roles · Branding · Appearance · Security · System · Email · Support
    [Authorize]
    [RequirePermission(Permissions.ManageUsers, Permissions.UpdateRoles, Permissions.ManageBranding)]
    public class AppManagementController : Controller
    {
        public static readonly string[] Tabs = { "users", "roles", "branding", "appearance", "security", "system", "email", "support" };

        // Settings each tab may save (anything else posted is ignored)
        private static readonly Dictionary<string, string[]> TabKeys = new()
        {
            ["branding"] = new[] { "BoardName", "SystemName" },
            ["appearance"] = new[] { "AccentColor", "Density" },
            ["security"] = new[] { "MinPasswordLength", "SessionHours", "LockoutAttempts", "AllowRegistration", "RequireEmailVerification" },
            ["system"] = new[] { "MaintenanceMode" },
            ["email"] = new[] { "SmtpEnabled", "SmtpHost", "SmtpPort", "SmtpUser", "SmtpPassword", "SmtpFrom" },
            ["support"] = new[] { "SupportEmail", "SupportPhone", "SupportPhone2" }
        };
        private static readonly string[] BoolKeys = { "AllowRegistration", "RequireEmailVerification", "MaintenanceMode", "SmtpEnabled" };

        private readonly AppDbContext _db;
        private readonly CurrentUser _me;
        private readonly SettingsService _settings;
        private readonly IEmailSender _email;
        private readonly ActivityLogger _activity;
        private readonly FileStorage _files;
        private readonly IWebHostEnvironment _env;

        public AppManagementController(AppDbContext db, CurrentUser me, SettingsService settings, IEmailSender email,
            ActivityLogger activity, FileStorage files, IWebHostEnvironment env)
        {
            _db = db;
            _me = me;
            _settings = settings;
            _email = email;
            _activity = activity;
            _files = files;
            _env = env;
        }

        // Tab state lives in the URL: /AppManagement?tab=users
        public async Task<IActionResult> Index(string? tab, string? search)
        {
            tab = Tabs.Contains(tab) ? tab! : "users";
            if (!CanOpen(tab)) tab = Tabs.First(CanOpen);

            var vm = new AppManagementViewModel { Tab = tab, Search = search, Settings = _settings.All() };

            if (tab == "users")
            {
                vm.PendingUsers = await _db.Users.Where(u => u.AccountStatus == AccountStatus.PendingAdminReview)
                    .OrderBy(u => u.CreatedAt).ToListAsync();
                var q = _db.Users.Where(u => u.AccountStatus != AccountStatus.PendingAdminReview);
                if (!string.IsNullOrWhiteSpace(search))
                {
                    var t = $"%{search.Trim()}%";
                    q = q.Where(u => EF.Functions.ILike(u.FullName, t) || EF.Functions.ILike(u.Email, t)
                                     || (u.OrganizationName != null && EF.Functions.ILike(u.OrganizationName, t)));
                }
                vm.Users = await q.OrderBy(u => u.Role).ThenBy(u => u.FullName).ToListAsync();
            }

            if (tab == "roles")
            {
                vm.Roles = await _db.AppRoles.OrderByDescending(r => r.IsBase).ThenBy(r => r.Name).ToListAsync();
                vm.RoleUserCounts = await _db.Users.GroupBy(u => u.Role).Select(g => new { g.Key, C = g.Count() })
                    .ToDictionaryAsync(x => x.Key, x => x.C);
            }

            if (tab == "system")
            {
                vm.SystemInfo = new Dictionary<string, string>
                {
                    ["Application"] = "AQUA Project Review",
                    ["Schema version"] = DbInitializer.SchemaVersion,
                    [".NET runtime"] = Environment.Version.ToString(),
                    ["Environment"] = _env.EnvironmentName,
                    ["Database"] = "PostgreSQL · " + (_db.Database.GetDbConnection().Database),
                    ["Server time"] = DateTime.Now.ToString("dd MMM yyyy HH:mm"),
                    ["Users"] = (await _db.Users.CountAsync()).ToString(),
                    ["Projects"] = (await _db.Projects.CountAsync()).ToString(),
                    ["Documents"] = (await _db.ProjectDocuments.CountAsync()).ToString()
                };
            }

            return View(vm);
        }

        private bool CanOpen(string tab) => tab switch
        {
            "users" => _me.Has(Permissions.ManageUsers),
            "roles" => _me.Has(Permissions.UpdateRoles),
            _ => _me.Has(Permissions.ManageBranding)
        };

        // ---------------- Settings tabs (one form per tab, sticky save bar) ----------------
        [HttpPost, ValidateAntiForgeryToken]
        [RequirePermission(Permissions.ManageBranding)]
        public async Task<IActionResult> SaveSettings(string tab, Dictionary<string, string?> settings)
        {
            if (!TabKeys.TryGetValue(tab, out var keys)) return BadRequest();

            // Validation
            if (tab == "appearance" && settings.TryGetValue("AccentColor", out var color)
                && !System.Text.RegularExpressions.Regex.IsMatch(color ?? "", "^#[0-9a-fA-F]{6}$"))
                return Fail(tab, "The colour must look like #005baa.");
            if (tab == "security")
            {
                if (!int.TryParse(settings.GetValueOrDefault("MinPasswordLength"), out var min) || min < 6 || min > 32)
                    return Fail(tab, "Minimum password length must be between 6 and 32.");
                if (!int.TryParse(settings.GetValueOrDefault("LockoutAttempts"), out var att) || att < 3 || att > 20)
                    return Fail(tab, "Lockout attempts must be between 3 and 20.");
            }
            if (tab == "email" && !int.TryParse(settings.GetValueOrDefault("SmtpPort"), out _))
                return Fail(tab, "The SMTP port must be a number.");

            foreach (var key in keys)
            {
                if (BoolKeys.Contains(key))
                    await _settings.SetAsync(key, settings.TryGetValue(key, out var b) && b == "true" ? "true" : "false");
                else if (key == "SmtpPassword" && string.IsNullOrEmpty(settings.GetValueOrDefault(key)))
                    continue; // empty = keep the saved password
                else if (settings.TryGetValue(key, out var v))
                    await _settings.SetAsync(key, v?.Trim());
            }

            _activity.Log(null, _me.Id, "Settings saved", $"App Management → {tab} settings updated.");
            await _db.SaveChangesAsync();
            TempData["Success"] = "Settings saved.";
            return RedirectToAction(nameof(Index), new { tab });
        }

        // Branding images: landing hero, auth background, logo
        [HttpPost, ValidateAntiForgeryToken]
        [RequirePermission(Permissions.ManageBranding)]
        public async Task<IActionResult> UploadImage(string slot, IFormFile? image)
        {
            var key = slot switch { "hero" => "HeroImage", "auth" => "AuthImage", "logo" => "LogoImage", _ => null };
            if (key == null) return BadRequest();
            var tab = slot == "logo" ? "appearance" : "branding";
            if (image == null) return Fail(tab, "Choose an image first.");
            var error = _files.ValidateImage(image);
            if (error != null) return Fail(tab, error);

            _files.DeleteBranding(_settings.Get(key));
            await _settings.SetAsync(key, await _files.SaveBrandingAsync(image, slot));
            _activity.Log(null, _me.Id, "Branding updated", $"{key} replaced.");
            await _db.SaveChangesAsync();
            TempData["Success"] = "Image updated.";
            return RedirectToAction(nameof(Index), new { tab });
        }

        [HttpPost, ValidateAntiForgeryToken]
        [RequirePermission(Permissions.ManageBranding)]
        public async Task<IActionResult> RemoveImage(string slot)
        {
            var key = slot switch { "hero" => "HeroImage", "auth" => "AuthImage", "logo" => "LogoImage", _ => null };
            if (key == null) return BadRequest();
            _files.DeleteBranding(_settings.Get(key));
            await _settings.SetAsync(key, "");
            await _db.SaveChangesAsync();
            TempData["Success"] = "Image removed.";
            return RedirectToAction(nameof(Index), new { tab = slot == "logo" ? "appearance" : "branding" });
        }

        [HttpPost, ValidateAntiForgeryToken]
        [RequirePermission(Permissions.ManageBranding)]
        public async Task<IActionResult> SendTestEmail(string? to)
        {
            var target = string.IsNullOrWhiteSpace(to) ? _me.User!.Email : to.Trim();
            var error = await _email.SendNowAsync(target, "AQUA test email", "This is a test email from AQUA. Email sending works.");
            if (error != null) return Fail("email", "Test email failed: " + error);
            TempData["Success"] = $"Test email sent to {target}.";
            return RedirectToAction(nameof(Index), new { tab = "email" });
        }

        // ---------------- Pending registrations ----------------
        [HttpPost, ValidateAntiForgeryToken]
        [RequirePermission(Permissions.ManageUsers)]
        public async Task<IActionResult> ApproveRegistration(int id)
        {
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id && u.AccountStatus == AccountStatus.PendingAdminReview);
            if (user == null) return NotFound();

            // Approved company must file its first project before reaching the dashboard
            user.AccountStatus = AccountStatus.ActiveFirstProjectRequired;
            _activity.Log(null, _me.Id, "Registration approved", $"{user.OrganizationName} ({user.Email}) approved.");
            await _email.NotifyAsync(user, "account", "Your AQUA account was approved",
                "Your registration was approved. Sign in and submit your first project to start using AQUA.");
            await _db.SaveChangesAsync();

            TempData["Success"] = $"{user.OrganizationName} approved.";
            return RedirectToAction(nameof(Index), new { tab = "users" });
        }

        [HttpPost, ValidateAntiForgeryToken]
        [RequirePermission(Permissions.ManageUsers)]
        public async Task<IActionResult> DeclineRegistration(int id, string? reason)
        {
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id && u.AccountStatus == AccountStatus.PendingAdminReview);
            if (user == null) return NotFound();
            if (string.IsNullOrWhiteSpace(reason)) return Fail("users", "A reason is required to decline a registration.");

            await _email.SendNowAsync(user.Email, "Your AQUA registration", $"Your registration was declined.\nReason: {reason.Trim()}");
            _activity.Log(null, _me.Id, "Registration declined", $"{user.OrganizationName} ({user.Email}) declined: {reason.Trim()}");
            _db.Users.Remove(user);
            await _db.SaveChangesAsync();

            TempData["Success"] = "Registration declined.";
            return RedirectToAction(nameof(Index), new { tab = "users" });
        }

        [HttpPost, ValidateAntiForgeryToken]
        [RequirePermission(Permissions.ManageUsers)]
        public async Task<IActionResult> ToggleUser(int id)
        {
            var user = await _db.Users.FindAsync(id);
            if (user == null) return NotFound();
            if (user.Id == _me.Id) return Fail("users", "You cannot disable your own account.");

            user.IsActive = !user.IsActive;
            _activity.Log(null, _me.Id, user.IsActive ? "User enabled" : "User disabled", $"{user.Email} {(user.IsActive ? "enabled" : "disabled")}.");
            await _db.SaveChangesAsync();
            TempData["Success"] = $"{user.FullName} {(user.IsActive ? "enabled" : "disabled")}.";
            return RedirectToAction(nameof(Index), new { tab = "users" });
        }

        // ---------------- Roles ----------------
        [RequirePermission(Permissions.UpdateRoles)]
        public async Task<IActionResult> Role(int? id)
        {
            if (id == null) return View(new RoleFormViewModel());
            var role = await _db.AppRoles.FindAsync(id.Value);
            if (role == null) return NotFound();
            return View(new RoleFormViewModel
            {
                Id = role.Id, Name = role.Name, Description = role.Description,
                Permissions = role.PermissionList(), IsBase = role.IsBase
            });
        }

        [HttpPost, ValidateAntiForgeryToken]
        [RequirePermission(Permissions.UpdateRoles)]
        public async Task<IActionResult> Role(RoleFormViewModel model)
        {
            AppRole? role = null;
            if (model.Id != 0)
            {
                role = await _db.AppRoles.FindAsync(model.Id);
                if (role == null) return NotFound();
                if (role.IsBase) return Fail("roles", "Base roles are fixed and cannot be changed.");
            }

            var name = model.Name?.Trim() ?? "";
            if (name.Length > 0 && await _db.AppRoles.AnyAsync(r => r.Name.ToLower() == name.ToLower() && r.Id != model.Id))
                ModelState.AddModelError(nameof(model.Name), "A role with this name already exists.");
            var valid = Permissions.All.Select(p => p.Key).ToHashSet();
            var perms = model.Permissions.Where(valid.Contains).Distinct().ToList();
            if (!perms.Any())
                ModelState.AddModelError(nameof(model.Permissions), "Tick at least one permission.");
            if (!ModelState.IsValid) return View(model);

            var oldName = role?.Name;
            role ??= new AppRole();
            role.Name = name;
            role.Description = model.Description?.Trim();
            role.Permissions = string.Join(",", perms);
            if (role.Id == 0) _db.AppRoles.Add(role);

            // Renaming a custom role: move its users along
            if (oldName != null && oldName != name)
                await _db.Users.Where(u => u.Role == oldName).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, name));

            _activity.Log(null, _me.Id, "Role saved", $"Role \"{name}\": {string.Join(", ", perms)}.");
            await _db.SaveChangesAsync();
            TempData["Success"] = $"Role \"{name}\" saved.";
            return RedirectToAction(nameof(Index), new { tab = "roles" });
        }

        [HttpPost, ValidateAntiForgeryToken]
        [RequirePermission(Permissions.UpdateRoles)]
        public async Task<IActionResult> DeleteRole(int id)
        {
            var role = await _db.AppRoles.FindAsync(id);
            if (role == null) return NotFound();
            if (role.IsBase) return Fail("roles", "Base roles cannot be deleted.");
            if (await _db.Users.AnyAsync(u => u.Role == role.Name))
                return Fail("roles", $"\"{role.Name}\" is still used by some users. Move them to another role first.");

            _db.AppRoles.Remove(role);
            _activity.Log(null, _me.Id, "Role deleted", $"Role \"{role.Name}\" deleted.");
            await _db.SaveChangesAsync();
            TempData["Success"] = $"Role \"{role.Name}\" deleted.";
            return RedirectToAction(nameof(Index), new { tab = "roles" });
        }

        private IActionResult Fail(string tab, string message)
        {
            TempData["Error"] = message;
            return RedirectToAction(nameof(Index), new { tab });
        }
    }
}
