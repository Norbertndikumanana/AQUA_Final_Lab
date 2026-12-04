using Aqua.Data;
using Aqua.Models;
using Aqua.Models.ViewModels;
using Aqua.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Aqua.Controllers
{
    // 10) Messages: threads on the left, chat on the right.
    // External companies may only write to the Division Manager(s) and their assigned reviewers.
    [Authorize]
    public class MessagesController : Controller
    {
        private readonly AppDbContext _db;
        private readonly CurrentUser _me;
        private readonly IEmailSender _email;

        public MessagesController(AppDbContext db, CurrentUser me, IEmailSender email)
        {
            _db = db;
            _me = me;
            _email = email;
        }

        public async Task<IActionResult> Index(int? with)
        {
            var me = _me.Id;
            var vm = new MessagesViewModel { CurrentUserId = me, Recipients = await AllowedRecipients() };

            var mine = await _db.Messages.Include(m => m.Sender).Include(m => m.Recipient)
                .Where(m => m.SenderId == me || m.RecipientId == me)
                .OrderByDescending(m => m.CreatedAt).ToListAsync();

            vm.Threads = mine
                .GroupBy(m => m.SenderId == me ? m.RecipientId : m.SenderId)
                .Select(g =>
                {
                    var last = g.First();
                    var other = last.SenderId == me ? last.Recipient! : last.Sender!;
                    return new ThreadItem
                    {
                        UserId = other.Id,
                        Name = other.FullName,
                        Role = Roles.Label(other.Role),
                        Preview = last.Body.Length > 70 ? last.Body[..70] + "…" : last.Body,
                        Time = last.CreatedAt,
                        Unread = g.Count(m => m.RecipientId == me && m.ReadAt == null)
                    };
                }).ToList();

            if (with.HasValue)
            {
                vm.With = await _db.Users.FindAsync(with.Value);
                if (vm.With == null) return RedirectToAction(nameof(Index));

                // Can only open a thread you are allowed to write to, or one that already exists
                if (!vm.Recipients.Any(r => r.Id == with.Value) && !vm.Threads.Any(t => t.UserId == with.Value))
                    return Forbid();

                vm.Messages = mine.Where(m => m.SenderId == with.Value || m.RecipientId == with.Value)
                    .OrderBy(m => m.CreatedAt).ToList();

                // Mark as read
                var unreadIds = vm.Messages.Where(m => m.RecipientId == me && m.ReadAt == null).Select(m => m.Id).ToList();
                if (unreadIds.Any())
                {
                    var rows = await _db.Messages.Where(m => unreadIds.Contains(m.Id)).ToListAsync();
                    rows.ForEach(m => m.ReadAt = DateTime.Now);
                    await _db.SaveChangesAsync();
                    vm.Threads.Where(t => t.UserId == with.Value).ToList().ForEach(t => t.Unread = 0);
                }
            }
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Send(int recipientId, string? body)
        {
            if (string.IsNullOrWhiteSpace(body) || body.Trim().Length > 2000)
            {
                TempData["Error"] = "Write a message (max 2000 characters).";
                return RedirectToAction(nameof(Index), new { with = recipientId });
            }

            var allowed = await AllowedRecipients();
            var recipient = allowed.FirstOrDefault(u => u.Id == recipientId);
            if (recipient == null) return Forbid();

            _db.Messages.Add(new Message { SenderId = _me.Id, RecipientId = recipientId, Body = body.Trim(), CreatedAt = DateTime.Now });
            var tracked = await _db.Users.FindAsync(recipientId);
            if (tracked != null)
                await _email.NotifyAsync(tracked, "message", $"New message from {_me.User!.FullName}",
                    body.Trim().Length > 300 ? body.Trim()[..300] + "…" : body.Trim());
            await _db.SaveChangesAsync();

            return RedirectToAction(nameof(Index), new { with = recipientId });
        }

        // Polling: new messages in an open thread (JSON), every few seconds
        public async Task<IActionResult> Poll(int with, int afterId)
        {
            var me = _me.Id;
            var list = await _db.Messages
                .Where(m => m.Id > afterId && ((m.SenderId == with && m.RecipientId == me) || (m.SenderId == me && m.RecipientId == with)))
                .OrderBy(m => m.Id).ToListAsync();

            var toMark = list.Where(m => m.RecipientId == me && m.ReadAt == null).ToList();
            if (toMark.Any())
            {
                toMark.ForEach(m => m.ReadAt = DateTime.Now);
                await _db.SaveChangesAsync();
            }

            return Json(list.Select(m => new
            {
                id = m.Id,
                mine = m.SenderId == me,
                body = m.Body,
                time = m.CreatedAt.ToString("HH:mm")
            }));
        }

        // Who may the current user write to?
        private async Task<List<User>> AllowedRecipients()
        {
            var me = _me.Id;
            var active = _db.Users.Where(u => u.Id != me && u.IsActive && u.AccountStatus == AccountStatus.Active);

            if (_me.Has(Permissions.SubmitProjects) && !_me.Has(Permissions.ViewAllProjects) && !_me.Has(Permissions.Review))
            {
                var deciders = (await CurrentUser.UsersWithPermissionAsync(_db, Permissions.FinalDecision)).Select(u => u.Id).ToList();
                var myReviewers = await _db.ProjectReviewers.Where(r => r.Project!.OrganizationId == me).Select(r => r.ReviewerId).ToListAsync();
                var ids = deciders.Concat(myReviewers).ToHashSet();
                return await active.Where(u => ids.Contains(u.Id)).OrderBy(u => u.FullName).ToListAsync();
            }

            // Internal roles: any active account
            return await active.OrderBy(u => u.FullName).ToListAsync();
        }
    }
}
