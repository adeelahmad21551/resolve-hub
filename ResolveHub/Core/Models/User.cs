using System;

namespace ResolveHub.Core.Models
{
    public enum UserRole
    {
        Student       = 0,
        FloorIncharge = 1,
        ResidentTutor = 2,
        SeniorWarden  = 3,
        Admin         = 4
    }

    public class User
    {
        public int      Id           { get; set; }
        public string   FullName     { get; set; } = string.Empty;
        public string   Email        { get; set; } = string.Empty;
        public string   StudentId    { get; set; } = string.Empty;
        public string   PasswordHash { get; set; } = string.Empty;
        public string   HostelName   { get; set; } = string.Empty;
        public string   RoomNumber   { get; set; } = string.Empty;
        public UserRole Role         { get; set; } = UserRole.Student;
        public DateTime CreatedAt    { get; set; } = DateTime.UtcNow;
        public bool     IsActive     { get; set; } = true;
    }
}
