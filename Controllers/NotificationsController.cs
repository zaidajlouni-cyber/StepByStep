using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StepByStep.Models;

namespace StepByStep.Controllers
{
    public class NotificationsController : Controller
    {
        private readonly StepByStepDbContext _context;

        public NotificationsController(StepByStepDbContext context)
        {
            _context = context;
        }

        // GET: Notifications
        public async Task<IActionResult> Index()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (!userId.HasValue)
                return RedirectToAction("Login", "Auth");

            var role = (HttpContext.Session.GetString("UserRole") ?? string.Empty).Trim().ToLower();

            IQueryable<Notification> query = _context.Notifications
                .Where(n => n.UserId == userId.Value);

            // إذا كان المستخدم ولي أمر، نعرض أيضاً الإشعارات المرتبطة بحسابه كولي أمر (إن وجدت)
            if (role == "parent")
            {
                var parent = await _context.Parents
                    .FirstOrDefaultAsync(p => p.ParentId == userId.Value);

                if (parent != null)
                {
                    query = _context.Notifications
                        .Where(n => n.UserId == userId.Value || n.ParentId == parent.ParentId);
                }
            }

            var notifications = await query
                .OrderByDescending(n => n.SentAt)
                .ThenByDescending(n => n.CreatedAt)
                .ToListAsync();

            return View(notifications);
        }

        // POST: Notifications/MarkAsRead/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAsRead(int id)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (!userId.HasValue)
                return RedirectToAction("Login", "Auth");

            var item = await _context.Notifications
                .FirstOrDefaultAsync(n => n.NotificationId == id && n.UserId == userId.Value);

            if (item != null)
            {
                item.IsRead = true;
                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }

        // POST: Notifications/MarkAllRead
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAllRead()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (!userId.HasValue)
                return RedirectToAction("Login", "Auth");

            var unread = await _context.Notifications
                .Where(n => n.UserId == userId.Value && !n.IsRead)
                .ToListAsync();

            foreach (var n in unread)
            {
                n.IsRead = true;
            }

            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }
    }
}