using Aqua.Data;
using Aqua.Filters;
using Aqua.Models;
using Aqua.Models.ViewModels;
using Aqua.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Aqua.Controllers
{
    // User CRUD (create / edit with permission overrides / delete). The list lives in App Management → Users.
    [Authorize]
    [RequirePermission(Permissions.ManageUsers)]
    public class UsersController : Controller
    {
        private readonly AppDbContext _db;
        private readonly CurrentUser _me;
        private readonly ActivityLogger _activity;
        private readonly PasswordHasher<User> _hasher = new();

        public UsersController(AppDbContext db, CurrentUser me, ActivityLogger activity)
        {
            _db = db;
            _me = me;
            _activity = activity;
        }

        public IActionResult Index() => RedirectToAction("Index", "AppManagement", new { tab = "users" });

        public async Task<IActionResult> Create() =>
            View(new UserFormViewModel { AvailableRoles = await _db.AppRoles.OrderBy(r => r.Name).ToListAsync() });

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(UserFormViewModel model)
        {
            if (string.IsNullOrWhiteSpace(model.Password))
                ModelState.AddModelError(nameof(model.Password), "Password is required for a new user.");
            await Validate(model);
            if (!ModelState.IsValid)
            {
                model.AvailableRoles = await _db.AppRoles.OrderBy(r => r.Name).ToListAsync();
                return View(model);
            }

            var user = new User { CreatedAt = DateTime.Now };
            Copy(model, user);
            user.PasswordHash = _hasher.HashPassword(user, model.Password!);
            _db.Users.Add(user);
            await _db.SaveChangesAsync();
            await SaveOverrides(user.Id, model.Overrides);

            _activity.Log(null, _me.Id, "User created", $"{user.Email} created as {user.Role}.");
            await _db.SaveChangesAsync();
            TempData["Success"] = $"{user.FullName} created.";
            return RedirectToAction("Index", "AppManagement", new { tab = "users" });
        }

        public async Task<IActionResult> Edit(int id)
        {
            var user = await _db.Users.Include(u => u.PermissionOverrides).FirstOrDefaultAsync(u => u.Id == id);
            if (user == null) return NotFound();
            return View(new UserFormViewModel
            {
                Id = user.Id, FullName = user.FullName, Email = user.Email, Role = user.Role,
                OrganizationName = user.OrganizationName, PhoneNumber = user.PhoneNumber,
                AccountStatus = user.AccountStatus, IsActive = user.IsActive,
                Overrides = user.PermissionOverrides.ToDictionary(p => p.Permission, p => p.Granted ? "grant" : "deny"),
                AvailableRoles = await _db.AppRoles.OrderBy(r => r.Name).ToListAsync()
            });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, UserFormViewModel model)
        {
            if (id != model.Id) return BadRequest();
            var user = await _db.Users.FindAsync(id);
            if (user == null) return NotFound();

            if (user.Id == _me.Id && (!model.IsActive || model.Role != user.Role))
                ModelState.AddModelError(string.Empty, "You cannot disable your own account or change your own role.");
            await Validate(model);
            if (!ModelState.IsValid)
            {
                model.AvailableRoles = await _db.AppRoles.OrderBy(r => r.Name).ToListAsync();
                return View(model);
            }

            Copy(model, user);
            if (!string.IsNullOrWhiteSpace(model.Password))
                user.PasswordHash = _hasher.HashPassword(user, model.Password);
            await SaveOverrides(user.Id, model.Overrides);

            _activity.Log(null, _me.Id, "User updated", $"{user.Email} updated.");
            await _db.SaveChangesAsync();
            TempData["Success"] = $"{user.FullName} updated.";
            return RedirectToAction("Index", "AppManagement", new { tab = "users" });
        }

        public async Task<IActionResult> Delete(int id)
        {
            var user = await _db.Users.FindAsync(id);
            if (user == null) return NotFound();
            return View(user);
        }

        [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var user = await _db.Users.FindAsync(id);
            if (user == null) return NotFound();
            if (user.Id == _me.Id)
            {
                TempData["Error"] = "You cannot delete your own account.";
                return RedirectToAction("Index", "AppManagement", new { tab = "users" });
            }

            _db.Users.Remove(user);
            try
            {
                await _db.SaveChangesAsync();
                _activity.Log(null, _me.Id, "User deleted", $"{user.Email} deleted.");
                await _db.SaveChangesAsync();
                TempData["Success"] = $"{user.FullName} deleted.";
            }
            catch (DbUpdateException)
            {
                TempData["Error"] = $"{user.FullName} has projects, decisions or notes linked to them and cannot be deleted. Disable the account instead.";
            }
            return RedirectToAction("Index", "AppManagement", new { tab = "users" });
        }

        // ---------- helpers ----------
        private async Task Validate(UserFormViewModel m)
        {
            if (!string.IsNullOrWhiteSpace(m.Role) && !await _db.AppRoles.AnyAsync(r => r.Name == m.Role))
                ModelState.AddModelError(nameof(m.Role), "Unknown role.");
            if (m.Role == Roles.External && string.IsNullOrWhiteSpace(m.OrganizationName))
                ModelState.AddModelError(nameof(m.OrganizationName), "Company name is required for external users.");
            if (!string.IsNullOrWhiteSpace(m.Email))
            {
                var email = m.Email.Trim().ToLower();
                if (await _db.Users.AnyAsync(u => u.Email == email && u.Id != m.Id))
                    ModelState.AddModelError(nameof(m.Email), "Another account already uses this email.");
            }
        }

        private static void Copy(UserFormViewModel m, User u)
        {
            u.FullName = m.FullName!.Trim();
            u.Email = m.Email!.Trim().ToLower();
            u.Role = m.Role!;
            u.OrganizationName = string.IsNullOrWhiteSpace(m.OrganizationName) ? null : m.OrganizationName.Trim();
            u.PhoneNumber = string.IsNullOrWhiteSpace(m.PhoneNumber) ? null : m.PhoneNumber.Trim();
            u.AccountStatus = m.AccountStatus;
            u.IsActive = m.IsActive;
        }

        // Per-user grant / deny on top of the role
        private async Task SaveOverrides(int userId, Dictionary<string, string> overrides)
        {
            var existing = await _db.UserPermissions.Where(p => p.UserId == userId).ToListAsync();
            _db.UserPermissions.RemoveRange(existing);
            var valid = Permissions.All.Select(p => p.Key).ToHashSet();
            foreach (var (perm, value) in overrides)
            {
                if (!valid.Contains(perm) || (value != "grant" && value != "deny")) continue;
                _db.UserPermissions.Add(new UserPermission { UserId = userId, Permission = perm, Granted = value == "grant" });
            }
        }
    }
}
