using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StepByStep.Helpers;
using StepByStep.Models;
using StepByStep.Services;

namespace StepByStep.Controllers
{
    [RoleAuthorize("Attendance", "Admin")]
    public class AttendanceController : Controller
    {
        private readonly StepByStepDbContext _context;
        private readonly NotificationService _notificationService;

        public AttendanceController(StepByStepDbContext context, NotificationService notificationService)
        {
            _context = context;
            _notificationService = notificationService;
        }

        private async Task<List<User>> GetAttendanceOfficersAsync()
        {
            return await _context.Users
                .Where(u => u.Role != null && u.Role.ToLower() == "attendance")
                .OrderBy(u => u.FullName)
                .ToListAsync();
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? gradeLevel = null, DateOnly? date = null)
        {
            var role = HttpContext.Session.GetString("UserRole")?.ToLower();
            var officers = await GetAttendanceOfficersAsync();
            var officerNames = officers
                .Select(u => u.FullName)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .ToList();

            var attendanceOfficerName = officerNames.Any() ? string.Join("، ", officerNames) : "غير محدد";

            ViewBag.IsAdminViewOnly = (role == "admin");
            ViewBag.AttendanceOfficers = officers;
            ViewBag.AttendanceOfficerName = attendanceOfficerName;

            // إذا كان المستخدم أدمن، يعرض له فقط اسم مسؤول الحضور والغياب بدون كشف الطلاب
            if (role == "admin")
            {
                return View(new List<Student>());
            }

            var selectedDate = date ?? DateOnly.FromDateTime(DateTime.Today);

            var grades = await _context.Students
                .Select(s => s.GradeLevel)
                .Where(g => !string.IsNullOrWhiteSpace(g))
                .Distinct()
                .OrderBy(g => g)
                .ToListAsync();

            var selectedGrade = !string.IsNullOrWhiteSpace(gradeLevel) ? gradeLevel : grades.FirstOrDefault();

            var students = new List<Student>();
            var absentStudentIds = new HashSet<int>();

            if (!string.IsNullOrWhiteSpace(selectedGrade))
            {
                students = await _context.Students
                    .Include(s => s.StudentNavigation)
                    .Where(s => s.GradeLevel == selectedGrade)
                    .OrderBy(s => s.StudentNavigation != null ? s.StudentNavigation.FullName : "")
                    .ToListAsync();

                var studentIds = students.Select(s => s.StudentId).ToList();

                var absentRecords = await _context.AttendanceHomeworks
                    .Where(a => studentIds.Contains(a.StudentId) && a.RecordDate == selectedDate && a.IsPresent == false)
                    .Select(a => a.StudentId)
                    .Distinct()
                    .ToListAsync();

                absentStudentIds = new HashSet<int>(absentRecords);
            }

            ViewBag.Grades = grades;
            ViewBag.SelectedGrade = selectedGrade;
            ViewBag.SelectedDate = $"{selectedDate.Year:0000}-{selectedDate.Month:00}-{selectedDate.Day:00}";
            ViewBag.AbsentStudentIds = absentStudentIds;

            return View(students);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveAttendance(string gradeLevel, DateOnly recordDate, List<int>? absentIds)
        {
            var role = HttpContext.Session.GetString("UserRole")?.ToLower();
            if (role == "admin")
            {
                TempData["ErrorMessage"] = "تسجيل الحضور والغياب من صلاحية مسؤول الحضور والغياب فقط.";
                return RedirectToAction(nameof(Index));
            }

            absentIds ??= new List<int>();
            var absentSet = new HashSet<int>(absentIds);

            var classStudents = await _context.Students
                .Where(s => s.GradeLevel == gradeLevel)
                .ToListAsync();

            var defaultSubjectId = await _context.Subjects
                .Select(s => s.SubjectId)
                .FirstOrDefaultAsync();

            if (defaultSubjectId == 0)
            {
                TempData["ErrorMessage"] = "يجب إضافة مادة واحدة على الأقل في النظام قبل تسجيل الحضور.";
                return RedirectToAction(nameof(Index), new { gradeLevel, date = recordDate });
            }

            var newlyAbsentStudentIds = new List<int>();

            foreach (var student in classStudents)
            {
                bool isPresent = !absentSet.Contains(student.StudentId);

                var existingRecords = await _context.AttendanceHomeworks
                    .Where(a => a.StudentId == student.StudentId && a.RecordDate == recordDate)
                    .ToListAsync();

                if (existingRecords.Any())
                {
                    foreach (var rec in existingRecords)
                    {
                        rec.IsPresent = isPresent;
                    }
                }
                else if (!isPresent)
                {
                    _context.AttendanceHomeworks.Add(new AttendanceHomework
                    {
                        StudentId = student.StudentId,
                        SubjectId = defaultSubjectId,
                        RecordDate = recordDate,
                        IsPresent = false,
                        HomeworkCompleted = false
                    });
                }

                if (!isPresent && student.StudentId > 0)
                {
                    newlyAbsentStudentIds.Add(student.StudentId);
                }
            }

            await _context.SaveChangesAsync();

            var dateText = $"{recordDate.Year:0000}-{recordDate.Month:00}-{recordDate.Day:00}";
            var officers = await GetAttendanceOfficersAsync();
            var officerNames = officers
                .Select(u => u.FullName)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .ToList();
            var attendanceOfficerName = officerNames.Any() ? string.Join("، ", officerNames) : "غير محدد";

            foreach (var studentId in newlyAbsentStudentIds.Distinct())
            {
                await _notificationService.NotifyStudentAndParentAsync(
                    studentUserId: studentId,
                    title: "تسجيل غياب",
                    message: $"تم تسجيل غياب بتاريخ {dateText} للصف ({gradeLevel}) — مسؤول الحضور: {attendanceOfficerName}.",
                    type: "Absence",
                    targetUrl: "/Notifications/Index"
                );
            }

            TempData["SuccessMessage"] = $"تم حفظ كشف الحضور والغياب للصف ({gradeLevel}) بتاريخ {dateText} بنجاح.";

            return RedirectToAction(nameof(Index), new { gradeLevel, date = recordDate });
        }
    }
}