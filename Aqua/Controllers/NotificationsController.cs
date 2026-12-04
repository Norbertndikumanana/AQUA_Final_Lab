using Aqua.Data;
using Aqua.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Aqua.Controllers
{
    // 9) Notifications: grouped Today / Earlier, click-through to the project
    [Authorize]
    public class NotificationsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly CurrentUser _me;

        public NotificationsController(AppDbContext db, CurrentUser me)
        {
            _db = db;
            _me = me;
        }

        public async Task<IActionResult> Index()
        {
            var list = await _db.Notifications.Where(n => n.UserId == _me.Id)
                .OrderByDescending(n => n.CreatedAt).Take(150).ToListAsync();
            return View(list);
        }

        // Mark one as read and open its project
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Open(int id)
        {
            var n = await _db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == _me.Id);
            if (n == null) return NotFound();
            n.IsRead = true;
            await _db.SaveChangesAsync();

            if (n.ProjectId.HasValue && await _db.Projects.AnyAsync(p => p.Id == n.ProjectId.Value))
                return RedirectToAction("Details", "Projects", new { id = n.ProjectId.Value });
            if (n.Type == "message")
                return RedirectToAction("Index", "Messages");
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAllRead()
        {
            var unread = await _db.Notifications.Where(n => n.UserId == _me.Id && !n.IsRead).ToListAsync();
            unread.ForEach(n => n.IsRead = true);
            await _db.SaveChangesAsync();
            TempData["Success"] = "All notifications marked as read.";
            return RedirectToAction(nameof(Index));
        }
    }
}
