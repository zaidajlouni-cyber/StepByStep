using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using StepByStep.Helpers;
using StepByStep.Models;

namespace StepByStep.Controllers
{
    [RoleAuthorize("Student", "Parent", "Admin")]
    public class StudentsController : Controller
    {
        private readonly StepByStepDbContext _context;
        private readonly IWebHostEnvironment _environment;

        public StudentsController(StepByStepDbContext context, IWebHostEnvironment environment)
        {
            _context = context;
            _environment = environment;
        }

        private async Task<(Student? Student, List<AttendanceHomework> Homeworks, List<WeeklyEvaluation> Evaluations, string? ErrorMessage)>
            LoadStudentPortalDataAsync(int? studentId)
        {
            var role = HttpContext.Session.GetString("UserRole")?.ToLower();
            int? sessionUserId = HttpContext.Session.GetInt32("UserId");
            int? targetStudentId = studentId ?? (role == "student" ? sessionUserId : null);

            if (!targetStudentId.HasValue)
                return (null, new List<AttendanceHomework>(), new List<WeeklyEvaluation>(), null);

            var student = await _context.Students
                .Include(s => s.StudentNavigation)
                .FirstOrDefaultAsync(s => s.StudentId == targetStudentId.Value);

            if (student == null)
                return (null, new List<AttendanceHomework>(), new List<WeeklyEvaluation>(), "لم يتم العثور على ملف الطالب المرتبط بهذا الحساب.");

            var homeworks = await _context.AttendanceHomeworks
                .Include(h => h.Subject)
                .Where(h => h.StudentId == student.StudentId)
                .OrderByDescending(h => h.RecordDate)
                .ThenByDescending(h => h.RecordId)
                .ToListAsync();

            var evaluations = await _context.WeeklyEvaluations
                .Include(e => e.Subject)
                .Where(e => e.StudentId == student.StudentId)
                .OrderByDescending(e => e.EvaluationDate)
                .ThenByDescending(e => e.WeekNumber)
                .ToListAsync();

            return (student, homeworks, evaluations, null);
        }

        public async Task<IActionResult> Index(int? studentId = null)
        {
            var (student, homeworks, evaluations, error) = await LoadStudentPortalDataAsync(studentId);

            if (error != null || student != null)
            {
                ViewBag.ErrorMessage = error;
                ViewBag.StudentId = student?.StudentId ?? studentId;
                ViewBag.ActiveTab = "portal";
                ViewBag.Homeworks = homeworks;
                ViewBag.Evaluations = evaluations;
                return View("Portal", student);
            }

            var students = await _context.Students
                .Include(s => s.StudentNavigation)
                .ToListAsync();
            return View(students);
        }

        public async Task<IActionResult> Homeworks(int? studentId = null)
        {
            var (student, homeworks, _, error) = await LoadStudentPortalDataAsync(studentId);
            ViewBag.ErrorMessage = error;
            ViewBag.StudentId = student?.StudentId ?? studentId;
            ViewBag.ActiveTab = "homeworks";
            ViewBag.PendingHomeworks = homeworks.Where(h => !h.HomeworkCompleted).ToList();
            return View(student);
        }

        public async Task<IActionResult> Attendance(int? studentId = null)
        {
            var (student, homeworks, _, error) = await LoadStudentPortalDataAsync(studentId);
            ViewBag.ErrorMessage = error;
            ViewBag.StudentId = student?.StudentId ?? studentId;
            ViewBag.ActiveTab = "attendance";
            ViewBag.Homeworks = homeworks;
            return View(student);
        }

        public async Task<IActionResult> Evaluations(int? studentId = null)
        {
            var (student, _, evaluations, error) = await LoadStudentPortalDataAsync(studentId);
            ViewBag.ErrorMessage = error;
            ViewBag.StudentId = student?.StudentId ?? studentId;
            ViewBag.ActiveTab = "evaluations";
            ViewBag.Evaluations = evaluations;
            return View(student);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitHomework(int recordId, string? submissionText, IFormFile? submissionImage, int? studentId = null)
        {
            var role = HttpContext.Session.GetString("UserRole")?.ToLower();
            int? sessionUserId = HttpContext.Session.GetInt32("UserId");

            if (!sessionUserId.HasValue || role != "student")
                return RedirectToAction("Login", "Auth");

            var record = await _context.AttendanceHomeworks
                .FirstOrDefaultAsync(r => r.RecordId == recordId && r.StudentId == sessionUserId.Value);

            if (record == null)
                return NotFound();

            var hasText = !string.IsNullOrWhiteSpace(submissionText);
            var hasImage = submissionImage != null && submissionImage.Length > 0;

            if (!hasText && !hasImage)
            {
                TempData["ErrorMessage"] = "الرجاء إدخال حل نصي أو رفع صورة للواجب قبل التسليم.";
                return RedirectToAction(nameof(Homeworks), new { studentId });
            }

            try
            {
                if (hasText)
                    record.SubmissionText = submissionText!.Trim();

                if (hasImage)
                {
                    const long maxBytes = 5 * 1024 * 1024; // 5 MB
                    if (submissionImage!.Length > maxBytes)
                    {
                        TempData["ErrorMessage"] = "حجم الصورة كبير جداً (الحد الأقصى 5 ميجابايت).";
                        return RedirectToAction(nameof(Homeworks), new { studentId });
                    }

                    var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".webp" };
                    var ext = Path.GetExtension(submissionImage.FileName).ToLowerInvariant();
                    if (!allowedExtensions.Contains(ext))
                    {
                        TempData["ErrorMessage"] = "يُسمح برفع الصور فقط (JPG, JPEG, PNG, WEBP).";
                        return RedirectToAction(nameof(Homeworks), new { studentId });
                    }

                    var webRoot = _environment.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                    var uploadsFolder = Path.Combine(webRoot, "uploads", "homeworks");
                    Directory.CreateDirectory(uploadsFolder);

                    var fileName = $"{Guid.NewGuid()}{ext}";
                    var filePath = Path.Combine(uploadsFolder, fileName);

                    await using (var stream = new FileStream(filePath, FileMode.Create))
                    {
                        await submissionImage.CopyToAsync(stream);
                    }

                    record.SubmissionImagePath = $"/uploads/homeworks/{fileName}";
                }

                record.HomeworkCompleted = true;
                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = "تم تسليم الواجب بنجاح وتم إخفاؤه من قائمة الواجبات المطلوبة.";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = $"تعذر حفظ التسليم: {ex.Message}";
            }

            return RedirectToAction(nameof(Homeworks), new { studentId });
        }

        public async Task<IActionResult> Details(int? id)
        {
            if (id == null) return NotFound();

            var student = await _context.Students
                .Include(s => s.StudentNavigation)
                .FirstOrDefaultAsync(m => m.StudentId == id);

            if (student == null) return NotFound();

            ViewBag.UserName = student.StudentNavigation?.FullName;
            return View(student);
        }

        public IActionResult Create()
        {
            ViewData["StudentId"] = new SelectList(_context.Users.Where(u => u.Role == "Student"), "UserId", "FullName");
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("StudentId,ParentId,GradeLevel")] Student student)
        {
            if (ModelState.IsValid)
            {
                _context.Add(student);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            ViewData["StudentId"] = new SelectList(_context.Users.Where(u => u.Role == "Student"), "UserId", "FullName", student.StudentId);
            return View(student);
        }

        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null) return NotFound();

            var student = await _context.Students.FindAsync(id);
            if (student == null) return NotFound();

            ViewBag.UserName = _context.Users.Where(u => u.UserId == student.StudentId).Select(u => u.FullName).FirstOrDefault();
            return View(student);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("StudentId,ParentId,GradeLevel")] Student student)
        {
            if (id != student.StudentId) return NotFound();

            var existingStudent = await _context.Students.FindAsync(id);
            if (existingStudent == null) return NotFound();

            existingStudent.GradeLevel = student.GradeLevel;
            if (student.ParentId > 0 && await _context.Parents.AnyAsync(p => p.ParentId == student.ParentId))
            {
                existingStudent.ParentId = student.ParentId;
            }

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!StudentExists(existingStudent.StudentId)) return NotFound();
                throw;
            }
            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null) return NotFound();

            var student = await _context.Students
                .FirstOrDefaultAsync(m => m.StudentId == id);

            if (student == null) return NotFound();

            ViewBag.UserName = _context.Users.Where(u => u.UserId == student.StudentId).Select(u => u.FullName).FirstOrDefault();
            return View(student);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var student = await _context.Students.FindAsync(id);
            if (student == null)
                return RedirectToAction(nameof(Index));

            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var relatedHomeworks = _context.AttendanceHomeworks.Where(a => a.StudentId == id);
                _context.AttendanceHomeworks.RemoveRange(relatedHomeworks);

                var relatedEvaluations = _context.WeeklyEvaluations.Where(e => e.StudentId == id);
                _context.WeeklyEvaluations.RemoveRange(relatedEvaluations);

                var relatedBehaviors = _context.StudentBehaviors.Where(b => b.StudentId == id);
                _context.StudentBehaviors.RemoveRange(relatedBehaviors);

                _context.Students.Remove(student);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["SuccessMessage"] = "تم حذف الطالب وسجلاته المرتبطة بنجاح.";
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = $"تعذر حذف الطالب لوجود ارتباطات في قاعدة البيانات: {ex.GetBaseException().Message}";
            }

            return RedirectToAction(nameof(Index));
        }

        private bool StudentExists(int id) => _context.Students.Any(e => e.StudentId == id);
    }
}
