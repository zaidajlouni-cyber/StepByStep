using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using StepByStep.Models;
using StepByStep.Helpers;

namespace StepByStep.Controllers
{
    [RoleAuthorize("Parent", "Admin")]
    public class ParentsController : Controller
    {
        private readonly StepByStepDbContext _context;

        public ParentsController(StepByStepDbContext context)
        {
            _context = context;
        }

        private async Task<(Parent? Parent, List<AttendanceHomework> Homeworks, List<WeeklyEvaluation> Evaluations, List<StudentBehavior> Behaviors, string? ErrorMessage)>
            LoadParentPortalDataAsync(int? parentId)
        {
            var role = HttpContext.Session.GetString("UserRole")?.ToLower();
            int? sessionUserId = HttpContext.Session.GetInt32("UserId");
            int? targetParentId = parentId ?? (role == "parent" ? sessionUserId : null);

            if (!targetParentId.HasValue)
                return (null, new List<AttendanceHomework>(), new List<WeeklyEvaluation>(), new List<StudentBehavior>(), null);

            var parent = await _context.Parents
                .Include(p => p.ParentNavigation)
                .Include(p => p.Students)
                    .ThenInclude(s => s.StudentNavigation)
                .FirstOrDefaultAsync(p => p.ParentId == targetParentId.Value);

            if (parent == null)
                return (null, new List<AttendanceHomework>(), new List<WeeklyEvaluation>(), new List<StudentBehavior>(), "لم يتم العثور على ملف ولي الأمر المرتبط بهذا الحساب.");

            var childIds = parent.Students.Select(s => s.StudentId).ToList();

            var homeworks = await _context.AttendanceHomeworks
                .Include(h => h.Student)
                    .ThenInclude(s => s.StudentNavigation)
                .Include(h => h.Subject)
                .Where(h => childIds.Contains(h.StudentId))
                .OrderByDescending(h => h.RecordDate)
                .ThenByDescending(h => h.RecordId)
                .ToListAsync();

            var evaluations = await _context.WeeklyEvaluations
                .Include(e => e.Student)
                    .ThenInclude(s => s.StudentNavigation)
                .Include(e => e.Subject)
                .Where(e => childIds.Contains(e.StudentId))
                .OrderByDescending(e => e.EvaluationDate)
                .ThenByDescending(e => e.WeekNumber)
                .ToListAsync();

            var behaviors = await _context.StudentBehaviors
                .Include(b => b.Student)
                    .ThenInclude(s => s.StudentNavigation)
                .Include(b => b.Teacher)
                    .ThenInclude(t => t.TeacherNavigation)
                .Where(b => childIds.Contains(b.StudentId))
                .OrderByDescending(b => b.CreatedAt)
                .ToListAsync();

            return (parent, homeworks, evaluations, behaviors, null);
        }

        private void PopulateParentViewBag(string activeTab, int? parentId, List<AttendanceHomework> homeworks, List<WeeklyEvaluation> evaluations, List<StudentBehavior> behaviors, string? errorMessage)
        {
            ViewBag.ActiveTab = activeTab;
            ViewBag.ParentId = parentId;
            ViewBag.Homeworks = homeworks;
            ViewBag.Evaluations = evaluations;
            ViewBag.Behaviors = behaviors;
            ViewBag.ErrorMessage = errorMessage;
        }

        public async Task<IActionResult> Index(int? parentId = null)
        {
            var (parent, homeworks, evaluations, behaviors, error) = await LoadParentPortalDataAsync(parentId);

            if (error != null || parent != null)
            {
                PopulateParentViewBag("overview", parent?.ParentId ?? parentId, homeworks, evaluations, behaviors, error);
                return View("Portal", parent);
            }

            var parents = await _context.Parents
                .Include(p => p.ParentNavigation)
                .ToListAsync();
            return View(parents);
        }

        public async Task<IActionResult> Behaviors(int? parentId = null)
        {
            var (parent, homeworks, evaluations, behaviors, error) = await LoadParentPortalDataAsync(parentId);
            PopulateParentViewBag("behaviors", parent?.ParentId ?? parentId, homeworks, evaluations, behaviors, error);
            return View(parent);
        }

        public async Task<IActionResult> AttendanceHomeworks(int? parentId = null)
        {
            var (parent, homeworks, evaluations, behaviors, error) = await LoadParentPortalDataAsync(parentId);
            PopulateParentViewBag("attendance", parent?.ParentId ?? parentId, homeworks, evaluations, behaviors, error);
            return View(parent);
        }

        public async Task<IActionResult> Evaluations(int? parentId = null)
        {
            var (parent, homeworks, evaluations, behaviors, error) = await LoadParentPortalDataAsync(parentId);
            PopulateParentViewBag("evaluations", parent?.ParentId ?? parentId, homeworks, evaluations, behaviors, error);
            return View(parent);
        }

        public async Task<IActionResult> Details(int? id)
        {
            if (id == null) return NotFound();

            var parent = await _context.Parents
                .FirstOrDefaultAsync(m => m.ParentId == id);

            if (parent == null) return NotFound();

            ViewBag.UserName = _context.Users.Where(u => u.UserId == parent.ParentId).Select(u => u.FullName).FirstOrDefault();

            return View(parent);
        }

        public IActionResult Create()
        {
            ViewData["ParentId"] = new SelectList(_context.Users.Where(u => u.Role == "Parent"), "UserId", "FullName");
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("ParentId,PhoneNumber")] Parent parent)
        {
            if (ModelState.IsValid)
            {
                _context.Add(parent);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            ViewData["ParentId"] = new SelectList(_context.Users.Where(u => u.Role == "Parent"), "UserId", "FullName", parent.ParentId);
            return View(parent);
        }

        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null) return NotFound();

            var parent = await _context.Parents.FindAsync(id);
            if (parent == null) return NotFound();

            ViewBag.UserName = _context.Users.Where(u => u.UserId == parent.ParentId).Select(u => u.FullName).FirstOrDefault();
            return View(parent);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("ParentId,PhoneNumber")] Parent parent)
        {
            if (id != parent.ParentId) return NotFound();

            try
            {
                _context.Update(parent);
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!ParentExists(parent.ParentId)) return NotFound();
                else throw;
            }
            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null) return NotFound();

            var parent = await _context.Parents
                .FirstOrDefaultAsync(m => m.ParentId == id);

            if (parent == null) return NotFound();

            ViewBag.UserName = _context.Users.Where(u => u.UserId == parent.ParentId).Select(u => u.FullName).FirstOrDefault();

            return View(parent);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var parent = await _context.Parents
                .Include(p => p.Students)
                .FirstOrDefaultAsync(p => p.ParentId == id);

            if (parent == null)
                return RedirectToAction(nameof(Index));

            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var childIds = parent.Students.Select(s => s.StudentId).ToList();

                var relatedNotifications = _context.Notifications.Where(n => n.ParentId == id);
                _context.Notifications.RemoveRange(relatedNotifications);

                if (childIds.Any())
                {
                    _context.AttendanceHomeworks.RemoveRange(
                        _context.AttendanceHomeworks.Where(a => childIds.Contains(a.StudentId)));

                    _context.WeeklyEvaluations.RemoveRange(
                        _context.WeeklyEvaluations.Where(e => childIds.Contains(e.StudentId)));

                    _context.StudentBehaviors.RemoveRange(
                        _context.StudentBehaviors.Where(b => childIds.Contains(b.StudentId)));

                    _context.Students.RemoveRange(parent.Students);
                }

                _context.Parents.Remove(parent);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["SuccessMessage"] = "تم حذف ولي الأمر وسجلاته المرتبطة بنجاح.";
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = $"تعذر حذف ولي الأمر لوجود ارتباطات في قاعدة البيانات: {ex.GetBaseException().Message}";
            }

            return RedirectToAction(nameof(Index));
        }

        private bool ParentExists(int id)
        {
            return _context.Parents.Any(e => e.ParentId == id);
        }
    }
}