using System;

namespace ResolveHub.Core.Models
{
    public class ComplaintRemark
    {
        public int              Id             { get; set; }
        public int              ComplaintId    { get; set; }
        public int              AuthorId       { get; set; }
        public string           AuthorName     { get; set; } = string.Empty;
        public string           AuthorRole     { get; set; } = string.Empty;
        public string           Remark         { get; set; } = string.Empty;
        public ComplaintStatus? StatusSnapshot { get; set; }
        public DateTime         CreatedAt      { get; set; } = DateTime.UtcNow;
    }

    public class StudentSummary
    {
        public int      Id                  { get; set; }
        public string   FullName            { get; set; } = string.Empty;
        public string   RegistrationNumber  { get; set; } = string.Empty;
        public string   Email               { get; set; } = string.Empty;
        public string   HostelName          { get; set; } = string.Empty;
        public string   RoomNumber          { get; set; } = string.Empty;
        public DateTime CreatedAt           { get; set; } = DateTime.UtcNow;
        public int      TotalComplaints     { get; set; }
        public int      ActiveComplaints    { get; set; }
        public int      EmergencyComplaints { get; set; }
    }

    public class StaffSummary
    {
        public int      Id               { get; set; }
        public string   FullName         { get; set; } = string.Empty;
        public string   StaffId          { get; set; } = string.Empty;
        public string   Email            { get; set; } = string.Empty;
        public string   HostelName       { get; set; } = string.Empty;
        public string   Assignment       { get; set; } = string.Empty;
        public UserRole Role             { get; set; }
        public bool     IsActive         { get; set; }
        public DateTime CreatedAt        { get; set; } = DateTime.UtcNow;
        public int      AssignedTotal    { get; set; }
        public int      AssignedActive   { get; set; }
        public int      AssignedResolved { get; set; }
        public int      RemarksCount     { get; set; }
    }
}
