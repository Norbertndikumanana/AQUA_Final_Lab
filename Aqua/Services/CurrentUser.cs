using System.Security.Claims;
using Aqua.Data;
using Aqua.Models;
using Microsoft.EntityFrameworkCore;

namespace Aqua.Services
{
    // The signed-in user + effective permissions (role permissions + user grants - user denies).
    // Loaded once per request from the database, so permission changes apply immediately.
    public class CurrentUser
    {
        private readonly AppDbContext _db;
        private readonly IHttpContextAccessor _http;
        private bool _loaded;
        private User? _user;
        private HashSet<string> _permissions = new();

        public CurrentUser(AppDbContext db, IHttpContextAccessor http)
        {
            _db = db;
            _http = http;
        }

        public int Id => User?.Id ?? 0;
        public User? User { get { Load(); return _user; } }
        public bool IsSignedIn => User != null;
        public string Role => User?.Role ?? string.Empty;
        public bool Is(string role) => Role == role;

        public bool Has(string permission)
        {
            Load();
            return _permissions.Contains(permission);
        }

        public IReadOnlyCollection<string> PermissionSet { get { Load(); return _permissions; } }

        private void Load()
        {
            if (_loaded) return;
            _loaded = true;

            var idText = _http.HttpContext?.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!int.TryParse(idText, out var id)) return;

            _user = _db.Users.Include(u => u.PermissionOverrides).AsNoTracking().FirstOrDefault(u => u.Id == id);
            if (_user == null) return;

            _permissions = Effective(_db, _user);
        }

        // Effective permissions of any user (also used for lists such as "who can review")
        public static HashSet<string> Effective(AppDbContext db, User user)
        {
            var role = db.AppRoles.AsNoTracking().FirstOrDefault(r => r.Name == user.Role);
            var set = new HashSet<string>(role?.PermissionList() ?? new List<string>());

            var overrides = user.PermissionOverrides.Any()
                ? user.PermissionOverrides.ToList()
                : db.UserPermissions.AsNoTracking().Where(p => p.UserId == user.Id).ToList();

            foreach (var o in overrides)
            {
                if (o.Granted) set.Add(o.Permission);
                else set.Remove(o.Permission);
            }
            return set;
        }

        // Users who hold a permission (e.g. all active reviewers)
        public static async Task<List<User>> UsersWithPermissionAsync(AppDbContext db, string permission)
        {
            var roleNames = (await db.AppRoles.AsNoTracking().ToListAsync())
                .Where(r => r.PermissionList().Contains(permission))
                .Select(r => r.Name).ToList();

            var users = await db.Users.Include(u => u.PermissionOverrides).AsNoTracking()
                .Where(u => u.IsActive && u.AccountStatus == AccountStatus.Active)
                .ToListAsync();

            return users.Where(u =>
            {
                var o = u.PermissionOverrides.FirstOrDefault(p => p.Permission == permission);
                if (o != null) return o.Granted;
                return roleNames.Contains(u.Role);
            }).OrderBy(u => u.FullName).ToList();
        }
    }
}
