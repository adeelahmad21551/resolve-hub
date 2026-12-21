using System;

namespace ResolveHub.Core.Models
{
    public enum ComplaintStatus
    {
        Pending    = 0,
        InProgress = 1,
        Resolved   = 2,
        Rejected   = 3
    }

    public enum UrgencyLevel
    {
        Low      = 1,
        Medium   = 2,
        High     = 3,
        Critical = 4
    }

    public class Complaint
    {
        public int    Id              { get; set; }
        public string ComplaintNumber { get; set; } = string.Empty;
        public string Title           { get; set; } = string.Empty;
        public string Description     { get; set; } = string.Empty;

        public string Category   { get; set; } = string.Empty;
        public string HostelName { get; set; } = string.Empty;
        public string FloorName  { get; set; } = string.Empty;
        public string RoomNumber { get; set; } = string.Empty;

        public string? ImagePath { get; set; }
        public byte[]? ImageData { get; set; }

        public UrgencyLevel Urgency        { get; set; } = UrgencyLevel.Medium;
        public int          DuplicateCount { get; set; } = 0;

        public ComplaintStatus Status    { get; set; } = ComplaintStatus.Pending;
        public DateTime        CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime?       UpdatedAt { get; set; }

        public int    StudentId      { get; set; }
        public string StudentName    { get; set; } = string.Empty;
        public int?   AssignedToId   { get; set; }
        public string AssignedToName { get; set; } = string.Empty;

        public bool IsEmergency => Urgency == UrgencyLevel.Critical;

        public string CompositeKey =>
            $"{Category.Trim().ToLower()}:{HostelName.Trim().ToLower()}";

        public double HoursPending =>
            (DateTime.UtcNow - CreatedAt).TotalHours;

        public double Priority =>
            ((int)Urgency * 10.0)
            + (HoursPending * 1.5)
            + (DuplicateCount * 5.0);
    }
}
