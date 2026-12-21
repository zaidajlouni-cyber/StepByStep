using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using StepByStep.Helpers;
using StepByStep.Models;
using StepByStep.Services;

namespace StepByStep.Controllers
{
    [RoleAuthorize("Teacher", "Admin")]
    public class TeachersController : Controller
    {
        private readonly StepByStepDbContext _context;
        private readonly NotificationService _notificationService;

        public TeachersController(StepByStepDbContext context, NotificationService notificationService)
        {
            _context = context;
            _notificationService = notificationService;
        }

        private async Task<(int TeacherId, string TeacherName, List<Subject> Subjects, List<Student> Students, List<string> Grades, List<AttendanceHomework> Submissions, List<StudentBehavior> Behaviors)>
            LoadTeacherDashboardDataAsync(int? teacherId)
        {
            var currentTeacherId = teacherId ?? HttpContext.Session.GetInt32("UserId") ?? 0;

            var teacherSubjects = await _context.Subjects
                .Where(sub => sub.TeacherId == currentTeacherId)
                .ToListAsync();

            var subjectIds = teacherSubjects.Select(s => s.SubjectId).ToList();

            var students = await _context.Students
                .Include(s => s.StudentNavigation)
                .OrderBy(s => s.GradeLevel)
                .ToListAsync();

            var grades = students
                .Select(s => s.GradeLevel)
                .Where(g => !string.IsNullOrWhiteSpace(g))
                .Distinct()
                .ToList();

            var homeworkSubmissions = await _context.AttendanceHomeworks
                .Include(h => h.Student)
                    .ThenInclude(s => s.StudentNavigation)
                .Include(h => h.Subject)
                .Where(h => subjectIds.Contains(h.SubjectId))
                .OrderByDescending(h => h.RecordDate)
                .ThenByDescending(h => h.RecordId)
                .ToListAsync();

            var recentBehaviors = await _context.StudentBehaviors
                .Include(b => b.Student)
                    .ThenInclude(s => s.StudentNavigation)
                .Where(b => b.TeacherId == currentTeacherId)
                .OrderByDescending(b => b.CreatedAt)
                .Take(10)
                .ToListAsync();

            var teacherName = HttpContext.Session.GetString("UserName")
                ?? await _context.Users.Where(u => u.UserId == currentTeacherId).Select(u => u.FullName).FirstOrDefaultAsync()
                ?? "المعلم";

            return (currentTeacherId, teacherName, teacherSubjects, students, grades, homeworkSubmissions, recentBehaviors);
        }

        private void PopulateTeacherViewBag(string activeTab, int? teacherId, string teacherName, List<Subject> subjects, List<Student> students, List<string> grades, List<AttendanceHomework> submissions, List<StudentBehavior> behaviors)
        {
            ViewBag.ActiveTab = activeTab;
            ViewBag.TeacherId = teacherId;
            ViewBag.TeacherName = teacherName;
            ViewBag.TeacherSubjects = subjects;
            ViewBag.Students = students;
            ViewBag.Grades = grades;
            ViewBag.HomeworkSubmissions = submissions;
            ViewBag.RecentBehaviors = behaviors;
        }

        public async Task<IActionResult> Index()
        {
            var teachers = await _context.Teachers
                .Include(t => t.TeacherNavigation)
                .ToListAsync();
            return View(teachers);
        }

        [HttpGet]
        public async Task<IActionResult> Dashboard(int? teacherId = null)
        {
            var currentTeacherId = teacherId ?? HttpContext.Session.GetInt32("UserId");
            if (!currentTeacherId.HasValue)
                return RedirectToAction("Login", "Auth");

            var data = await LoadTeacherDashboardDataAsync(teacherId);
            PopulateTeacherViewBag("overview", teacherId, data.TeacherName, data.Subjects, data.Students, data.Grades, data.Submissions, data.Behaviors);
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Homeworks(int? teacherId = null)
        {
            var currentTeacherId = teacherId ?? HttpContext.Session.GetInt32("UserId");
            if (!currentTeacherId.HasValue)
                return RedirectToAction("Login", "Auth");

            var data = await LoadTeacherDashboardDataAsync(teacherId);
            PopulateTeacherViewBag("homeworks", teacherId, data.TeacherName, data.Subjects, data.Students, data.Grades, data.Submissions, data.Behaviors);
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Behaviors(int? teacherId = null)
        {
            var currentTeacherId = teacherId ?? HttpContext.Session.GetInt32("UserId");
            if (!currentTeacherId.HasValue)
                return RedirectToAction("Login", "Auth");

            var data = await LoadTeacherDashboardDataAsync(teacherId);
            PopulateTeacherViewBag("behaviors", teacherId, data.TeacherName, data.Subjects, data.Students, data.Grades, data.Submissions, data.Behaviors);
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Submissions(int? teacherId = null)
        {
            var currentTeacherId = teacherId ?? HttpContext.Session.GetInt32("UserId");
            if (!currentTeacherId.HasValue)
                return RedirectToAction("Login", "Auth");

            var data = await LoadTeacherDashboardDataAsync(teacherId);
            PopulateTeacherViewBag("submissions", teacherId, data.TeacherName, data.Subjects, data.Students, data.Grades, data.Submissions, data.Behaviors);
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> StudentsList(int? teacherId = null)
        {
            var currentTeacherId = teacherId ?? HttpContext.Session.GetInt32("UserId");
            if (!currentTeacherId.HasValue)
                return RedirectToAction("Login", "Auth");

            var data = await LoadTeacherDashboardDataAsync(teacherId);
            PopulateTeacherViewBag("students", teacherId, data.TeacherName, data.Subjects, data.Students, data.Grades, data.Submissions, data.Behaviors);
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendBehavior(int studentId, string behaviorType, string notes, int? teacherId = null)
        {
            int? currentTeacherId = teacherId ?? HttpContext.Session.GetInt32("UserId");
            if (!currentTeacherId.HasValue)
                return RedirectToAction("Login", "Auth");

            if (string.IsNullOrWhiteSpace(notes))
            {
                TempData["ErrorMessage"] = "يرجى كتابة ملاحظة السلوك قبل الإرسال.";
                return RedirectToAction(nameof(Behaviors), new { teacherId });
            }

            var teacherExists = await _context.Teachers.AnyAsync(t => t.TeacherId == currentTeacherId.Value);
            if (!teacherExists)
            {
                _context.Teachers.Add(new Teacher
                {
                    TeacherId = currentTeacherId.Value,
                    Specialization = "عام"
                });
                await _context.SaveChangesAsync();
            }

            _context.StudentBehaviors.Add(new StudentBehavior
            {
                StudentId = studentId,
                TeacherId = currentTeacherId.Value,
                BehaviorType = string.IsNullOrWhiteSpace(behaviorType) ? "ملاحظة سلوكية" : behaviorType.Trim(),
                Notes = notes.Trim(),
                CreatedAt = DateTime.Now
            });

            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = "تم إرسال تقرير السلوك إلى ولي أمر الطالب بنجاح (لا يظهر للطالب).";

            return RedirectToAction(nameof(Behaviors), new { teacherId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AssignHomeworkToClass(string gradeLevel, int subjectId, bool homeworkCompleted, string? homeworkDescription, int? teacherId = null)
        {
            int? currentTeacherId = teacherId ?? HttpContext.Session.GetInt32("UserId");
            if (!currentTeacherId.HasValue)
                return RedirectToAction("Login", "Auth");

            var subject = await _context.Subjects
                .FirstOrDefaultAsync(sub => sub.SubjectId == subjectId && sub.TeacherId == currentTeacherId.Value);

            if (subject == null)
            {
                TempData["ErrorMessage"] = "لا يمكنك إضافة واجب لمادة غير مسندة إليك.";
                return RedirectToAction(nameof(Homeworks), new { teacherId });
            }

            var classStudents = await _context.Students
                .Where(s => s.GradeLevel == gradeLevel)
                .ToListAsync();

            if (!classStudents.Any())
            {
                TempData["ErrorMessage"] = "لا يوجد طلاب في هذا الصف.";
                return RedirectToAction(nameof(Homeworks), new { teacherId });
            }

            var today = DateOnly.FromDateTime(DateTime.Today);
            var cleanedDescription = string.IsNullOrWhiteSpace(homeworkDescription) ? null : homeworkDescription.Trim();

            foreach (var student in classStudents)
            {
                var existingRecord = await _context.AttendanceHomeworks
                    .FirstOrDefaultAsync(a => a.StudentId == student.StudentId && a.SubjectId == subjectId && a.RecordDate == today);

                if (existingRecord != null)
                {
                    existingRecord.HomeworkCompleted = homeworkCompleted;
                    if (cleanedDescription != null)
                        existingRecord.HomeworkDescription = cleanedDescription;
                }
                else
                {
                    _context.AttendanceHomeworks.Add(new AttendanceHomework
                    {
                        StudentId = student.StudentId,
                        SubjectId = subjectId,
                        RecordDate = today,
                        IsPresent = true,
                        HomeworkCompleted = homeworkCompleted,
                        HomeworkDescription = cleanedDescription
                    });
                }
            }

            await _context.SaveChangesAsync();

            var homeworkMsg = string.IsNullOrWhiteSpace(cleanedDescription)
                ? $"تم إضافة واجب جديد في مادة ({subject.SubjectName}) للصف ({gradeLevel})."
                : $"تم إضافة واجب ({cleanedDescription}) في مادة ({subject.SubjectName}) للصف ({gradeLevel}).";

            foreach (var student in classStudents.Where(s => s.StudentId > 0))
            {
                await _notificationService.NotifyStudentAndParentAsync(
                    studentUserId: student.StudentId,
                    title: "واجب جديد",
                    message: homeworkMsg,
                    type: "Homework",
                    targetUrl: "/Notifications/Index"
                );
            }

            TempData["SuccessMessage"] = $"تم حفظ الواجب لجميع طلاب الصف ({gradeLevel}) بنجاح.";
            return RedirectToAction(nameof(Homeworks), new { teacherId });
        }

        public async Task<IActionResult> Details(int? id)
        {
            if (id == null) return NotFound();

            var teacher = await _context.Teachers
                .Include(t => t.TeacherNavigation)
                .FirstOrDefaultAsync(m => m.TeacherId == id);

            if (teacher == null) return NotFound();

            ViewBag.UserName = teacher.TeacherNavigation?.FullName;
            return View(teacher);
        }

        public IActionResult Create()
        {
            ViewData["TeacherId"] = new SelectList(_context.Users.Where(u => u.Role == "Teacher"), "UserId", "FullName");
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("TeacherId,Specialization")] Teacher teacher)
        {
            if (ModelState.IsValid)
            {
                _context.Add(teacher);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            ViewData["TeacherId"] = new SelectList(_context.Users.Where(u => u.Role == "Teacher"), "UserId", "FullName", teacher.TeacherId);
            return View(teacher);
        }

        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null) return NotFound();

            var teacher = await _context.Teachers.FindAsync(id);
            if (teacher == null) return NotFound();

            ViewBag.UserName = _context.Users.Where(u => u.UserId == teacher.TeacherId).Select(u => u.FullName).FirstOrDefault();
            return View(teacher);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("TeacherId,Specialization")] Teacher teacher)
        {
            if (id != teacher.TeacherId) return NotFound();

            try
            {
                _context.Update(teacher);
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!TeacherExists(teacher.TeacherId)) return NotFound();
                throw;
            }
            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null) return NotFound();

            var teacher = await _context.Teachers
                .Include(t => t.TeacherNavigation)
                .FirstOrDefaultAsync(m => m.TeacherId == id);

            if (teacher == null) return NotFound();

            ViewBag.UserName = teacher.TeacherNavigation?.FullName;
            return View(teacher);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var teacher = await _context.Teachers.FindAsync(id);
            if (teacher != null)
            {
                _context.Teachers.Remove(teacher);
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> AddEvaluation(int? teacherId = null)
        {
            int? currentTeacherId = teacherId ?? HttpContext.Session.GetInt32("UserId");

            var students = await _context.Students
                .Include(s => s.StudentNavigation)
                .OrderBy(s => s.GradeLevel)
                .ToListAsync();

            var grades = students
                .Select(s => s.GradeLevel)
                .Where(g => !string.IsNullOrWhiteSpace(g))
                .Distinct()
                .ToList();

            var subjectsQuery = _context.Subjects.AsQueryable();
            if (currentTeacherId.HasValue)
                subjectsQuery = subjectsQuery.Where(sub => sub.TeacherId == currentTeacherId.Value);

            var subjects = await subjectsQuery
                .Select(sub => new { sub.SubjectId, sub.SubjectName })
                .ToListAsync();

            ViewBag.Grades = grades;
            ViewBag.StudentsList = students;
            ViewBag.Students = new SelectList(students.Select(s => new
            {
                s.StudentId,
                DisplayName = s.StudentNavigation != null
                    ? $"{s.StudentNavigation.FullName} ({s.GradeLevel})"
                    : $"Student #{s.StudentId} ({s.GradeLevel})"
            }), "StudentId", "DisplayName");
            ViewBag.Subjects = new SelectList(subjects, "SubjectId", "SubjectName");
            ViewBag.TeacherId = teacherId;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddEvaluation(WeeklyEvaluation evaluation, int? teacherId = null)
        {
            ModelState.Remove(nameof(WeeklyEvaluation.Student));
            ModelState.Remove(nameof(WeeklyEvaluation.Subject));

            int? currentTeacherId = teacherId ?? HttpContext.Session.GetInt32("UserId");

            if (currentTeacherId.HasValue)
            {
                var ownsSubject = await _context.Subjects
                    .AnyAsync(sub => sub.SubjectId == evaluation.SubjectId && sub.TeacherId == currentTeacherId.Value);

                if (!ownsSubject)
                    ModelState.AddModelError(nameof(evaluation.SubjectId), "لا يمكنك تقييم مادة غير مسندة إليك.");
            }

            if (ModelState.IsValid)
            {
                if (evaluation.EvaluationDate == null)
                    evaluation.EvaluationDate = DateOnly.FromDateTime(DateTime.Today);

                _context.WeeklyEvaluations.Add(evaluation);
                await _context.SaveChangesAsync();

                var student = await _context.Students.FirstOrDefaultAsync(s => s.StudentId == evaluation.StudentId);
                var subjectName = await _context.Subjects
                    .Where(sub => sub.SubjectId == evaluation.SubjectId)
                    .Select(sub => sub.SubjectName)
                    .FirstOrDefaultAsync() ?? "المادة";

                if (student != null && student.StudentId > 0)
                {
                    await _notificationService.NotifyStudentAndParentAsync(
                        studentUserId: student.StudentId,
                        title: "تقييم أسبوعي جديد",
                        message: $"تم إضافة تقييم جديد في مادة ({subjectName}).",
                        type: "Grade",
                        targetUrl: "/Notifications/Index"
                    );
                }

                return RedirectToAction(nameof(Dashboard), new { teacherId });
            }

            var studentsPost = await _context.Students
                .Include(s => s.StudentNavigation)
                .OrderBy(s => s.GradeLevel)
                .ToListAsync();

            var subjectsQuery = _context.Subjects.AsQueryable();
            if (currentTeacherId.HasValue)
                subjectsQuery = subjectsQuery.Where(sub => sub.TeacherId == currentTeacherId.Value);

            var subjects = await subjectsQuery
                .Select(sub => new { sub.SubjectId, sub.SubjectName })
                .ToListAsync();

            ViewBag.Grades = studentsPost
                .Select(s => s.GradeLevel)
                .Where(g => !string.IsNullOrWhiteSpace(g))
                .Distinct()
                .ToList();
            ViewBag.StudentsList = studentsPost;
            ViewBag.Students = new SelectList(studentsPost.Select(s => new
            {
                s.StudentId,
                DisplayName = s.StudentNavigation != null
                    ? $"{s.StudentNavigation.FullName} ({s.GradeLevel})"
                    : $"Student #{s.StudentId} ({s.GradeLevel})"
            }), "StudentId", "DisplayName", evaluation.StudentId);
            ViewBag.Subjects = new SelectList(subjects, "SubjectId", "SubjectName", evaluation.SubjectId);
            ViewBag.TeacherId = teacherId;
            return View(evaluation);
        }

        private bool TeacherExists(int id) => _context.Teachers.Any(e => e.TeacherId == id);
    }
}