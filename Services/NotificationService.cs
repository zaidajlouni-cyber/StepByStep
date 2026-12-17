using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using StepByStep.Models;

namespace StepByStep.Services
{
    public class NotificationService
    {
        private readonly StepByStepDbContext _context;

        public NotificationService(StepByStepDbContext context)
        {
            _context = context;
        }

        public async Task NotifyStudentAndParentAsync(
            int studentUserId,
            string title,
            string message,
            string type = "General",
            string? targetUrl = null)
        {
            int? linkedParentId = null;

            var student = await _context.Students
                .FirstOrDefaultAsync(s => s.StudentId == studentUserId);

            if (student != null && student.ParentId > 0)
            {
                linkedParentId = student.ParentId;
            }

            if (studentUserId > 0 && linkedParentId.HasValue)
            {
                _context.Notifications.Add(new Notification
                {
                    UserId = studentUserId,
                    ParentId = linkedParentId.Value,
                    Title = title,
                    Message = message,
                    Type = type,
                    TargetUrl = targetUrl,
                    IsRead = false,
                    SentAt = DateTime.Now,
                    CreatedAt = DateTime.Now
                });
            }

            if (linkedParentId.HasValue && linkedParentId.Value != studentUserId)
            {
                _context.Notifications.Add(new Notification
                {
                    UserId = linkedParentId.Value,
                    ParentId = linkedParentId.Value,
                    Title = title,
                    Message = message,
                    Type = type,
                    TargetUrl = targetUrl,
                    IsRead = false,
                    SentAt = DateTime.Now,
                    CreatedAt = DateTime.Now
                });
            }

            await _context.SaveChangesAsync();
        }
    }
}