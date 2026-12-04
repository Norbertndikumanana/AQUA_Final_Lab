using Aqua.Data;
using Aqua.Models;
using Microsoft.EntityFrameworkCore;

namespace Aqua.Services
{
    // Reads and writes the AppSettings table (App Management tabs). Cached once per request.
    public class SettingsService
    {
        private readonly AppDbContext _db;
        private Dictionary<string, string>? _cache;

        public SettingsService(AppDbContext db)
        {
            _db = db;
        }

        public Dictionary<string, string> All()
        {
            _cache ??= _db.AppSettings.AsNoTracking().ToDictionary(s => s.Key, s => s.Value ?? string.Empty);
            return _cache;
        }

        public string Get(string key, string fallback = "") =>
            All().TryGetValue(key, out var v) && !string.IsNullOrEmpty(v) ? v : fallback;

        public bool GetBool(string key) => Get(key) == "true";

        public int GetInt(string key, int fallback) => int.TryParse(Get(key), out var n) ? n : fallback;

        public async Task SetAsync(string key, string? value)
        {
            var row = await _db.AppSettings.FindAsync(key);
            if (row == null)
                _db.AppSettings.Add(new AppSetting { Key = key, Value = value });
            else
                row.Value = value;
            _cache = null;
        }
    }
}
