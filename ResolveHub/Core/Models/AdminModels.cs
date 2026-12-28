using System;

namespace ResolveHub.Core.Models
{
    public class SystemAuditLog
    {
        public int      Id         { get; set; }
        public int?     ActorId    { get; set; }
        public string   ActorName  { get; set; } = string.Empty;
        public string   ActorRole  { get; set; } = string.Empty;
        public string   Action     { get; set; } = string.Empty;
        public string   Target     { get; set; } = string.Empty;
        public string   Details    { get; set; } = string.Empty;
        public DateTime CreatedAt  { get; set; } = DateTime.UtcNow;
    }

    public class NetworkDevice
    {
        public int       Id            { get; set; }
        public string    HostelName    { get; set; } = string.Empty;
        public string    FloorName     { get; set; } = string.Empty;
        public string    DeviceLabel   { get; set; } = string.Empty;
        public string    IpAddress     { get; set; } = string.Empty;
        public double?   LastLatencyMs { get; set; }
        public int?      LastLossPct   { get; set; }
        public string    LastStatus    { get; set; } = "Untested";
        public DateTime? LastCheckedAt { get; set; }
    }

    public class DatabaseStats
    {
        public string DatabasePath       { get; set; } = string.Empty;
        public long   DatabaseSizeBytes  { get; set; }
        public string UploadsPath        { get; set; } = string.Empty;
        public int    UploadsFileCount   { get; set; }
        public long   UploadsSizeBytes   { get; set; }
        public int    TotalUsers         { get; set; }
        public int    ActiveUsers        { get; set; }
        public int    TotalComplaints    { get; set; }
        public int    TotalSupporters    { get; set; }
        public int    TotalRemarks       { get; set; }
        public int    TotalAuditLogs     { get; set; }
        public int    TotalNetworkDevices { get; set; }
    }
}
