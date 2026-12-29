using System;
using System.Collections.Generic;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;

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
        public const int    TcpTimeout = 15_000;

        public const int    ComplaintNumberBase = 1000;

        // -----------------------------------------------------------------
        // Runtime Client-Server LAN Settings (loaded from network-config.json)
        // -----------------------------------------------------------------
        public static string ServerHost { get; set; } = TcpHost;
        public static int    ServerPort { get; set; } = TcpPort;
        public static bool   IsRemoteClientMode { get; set; }

        private sealed record NetworkConfigDto(string ServerHost, int ServerPort, bool IsRemoteClientMode);

        private static string LocalConfigPath =>
            Path.Combine(AppContext.BaseDirectory, "network-config.json");

        private static string UserConfigPath =>
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "ResolveHub",
                "network-config.json");

        public static void LoadNetworkConfig()
        {
            string? path = File.Exists(UserConfigPath)
                ? UserConfigPath
                : (File.Exists(LocalConfigPath) ? LocalConfigPath : null);

            if (path is null) return;

            try
            {
                string json = File.ReadAllText(path);
                var dto = JsonSerializer.Deserialize<NetworkConfigDto>(json);
                if (dto is null) return;

                if (!string.IsNullOrWhiteSpace(dto.ServerHost))
                    ServerHost = dto.ServerHost.Trim();
                if (dto.ServerPort is > 0 and <= 65535)
                    ServerPort = dto.ServerPort;
                IsRemoteClientMode = dto.IsRemoteClientMode;
            }
            catch
            {
            }
        }

        public static void SaveNetworkConfig(string host, int port, bool isRemoteClientMode)
        {
            ServerHost = string.IsNullOrWhiteSpace(host) ? TcpHost : host.Trim();
            ServerPort = port is > 0 and <= 65535 ? port : TcpPort;
            IsRemoteClientMode = isRemoteClientMode;

            try
            {
                var dto = new NetworkConfigDto(ServerHost, ServerPort, IsRemoteClientMode);
                string json = JsonSerializer.Serialize(dto, new JsonSerializerOptions { WriteIndented = true });
                Directory.CreateDirectory(Path.GetDirectoryName(UserConfigPath)!);
                File.WriteAllText(UserConfigPath, json);
            }
            catch
            {
            }
        }

        public static List<string> GetLocalIPv4Addresses()
        {
            var ips = new List<string>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                    var props = ni.GetIPProperties();
                    foreach (UnicastIPAddressInformation addr in props.UnicastAddresses)
                    {
                        if (addr.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ip = addr.Address.ToString();
                        if (!ip.StartsWith("169.254.", StringComparison.Ordinal))
                            ips.Add(ip);
                    }
                }
            }
            catch
            {
            }
            if (ips.Count == 0) ips.Add("127.0.0.1");
            return ips;
        }
    }
}
