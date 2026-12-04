using Aqua.Data;
using Aqua.Models;

namespace Aqua.Services
{
    // FR-20: records important actions. The caller must call SaveChangesAsync() afterwards.
    public class ActivityLogger
    {
        private readonly AppDbContext _db;

        public ActivityLogger(AppDbContext db)
        {
            _db = db;
        }

        public void Log(Project? project, int? userId, string action, string details)
        {
            _db.ActivityLogs.Add(new ActivityLog
            {
                Project = project,
                UserId = userId == 0 ? null : userId,
                Action = action,
                Details = details.Length > 500 ? details[..500] : details,
                CreatedAt = DateTime.Now
            });
        }
    }
}
