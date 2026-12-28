using System;
using System.IO;

namespace ResolveHub.Config
{
    public static class AppSettings
    {
        public const string AppName    = "Resolve Hub";
        public const string AppVersion = "1.0.0";

        public const string HostelName             = "Hostel A";
        public const string InstitutionEmailDomain = "@uet.edu.pk";
        public const int    MaxStudentAgeYears     = 5;
        public const int    MaxFloorIncharges      = 3;
        public const int    MaxResidentTutors      = 1;
        public const int    MaxSeniorWardens       = 1;
        public const int    MaxAdmins              = 1;
        public const int    OverdueThresholdHours  = 48;

        public static readonly string[] Floors = ["Floor 1", "Floor 2", "Floor 3"];

        public const string PrimaryColorHex   = "#1A7F6E";
        public const string SecondaryColorHex = "#0D2B27";
        public const string BackgroundHex     = "#F7F9F8";
        public const string SurfaceHex        = "#FFFFFF";
        public const string TextDarkHex       = "#1C2B29";
        public const string TextMediumHex     = "#3D5550";
        public const string AccentGreenHex    = "#27AE85";

        public static string DatabasePath =>
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "ResolveHub",
                "resolvehub.db");

        public static string UploadsDirectory =>
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "ResolveHub",
                "Uploads");

        public const string TcpHost    = "127.0.0.1";
        public const int    TcpPort    = 5000;
        public const int    TcpTimeout = 5_000;

        public const int    ComplaintNumberBase = 1000;
    }
}
