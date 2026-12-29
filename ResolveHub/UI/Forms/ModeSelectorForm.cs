using System;
using System.Drawing;
using System.Windows.Forms;
using ResolveHub.Config;
using ResolveHub.UI.Theme;

namespace ResolveHub.UI.Forms
{
    public enum LaunchMode
    {
        Cancel          = 0,
        ServerHost      = 1,
        RemoteClient    = 2,
        StandaloneLocal = 3
    }

    public sealed class ModeSelectorForm : Form
    {
        public LaunchMode SelectedMode { get; private set; } = LaunchMode.Cancel;
        public string     ServerHost   { get; private set; } = AppSettings.ServerHost;
        public int        ServerPort   { get; private set; } = AppSettings.ServerPort;

        private TextBox _txtServerIp   = null!;
        private TextBox _txtServerPort = null!;

        public ModeSelectorForm()
        {
            InitializeComponent();
        }

        private void InitializeComponent()
        {
            Text            = "Resolve Hub — Network Mode Selection";
            Size            = new Size(620, 490);
            MinimumSize     = new Size(560, 460);
            StartPosition   = FormStartPosition.CenterScreen;
            BackColor       = AppTheme.Background;
            Font            = AppTheme.FontBody;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox     = false;

            var header = new Panel
            {
                Dock      = DockStyle.Top,
                Height    = 84,
                BackColor = AppTheme.Secondary,
                Padding   = new Padding(24, 16, 24, 14)
            };
            var lblTitle = new Label
            {
                Text      = "Resolve Hub — Choose Laptop Role",
                Font      = AppTheme.FontHeading2,
                ForeColor = Color.White,
                AutoSize  = true,
                Location  = new Point(24, 14)
            };
            var lblSub = new Label
            {
                Text      = "1 Member Laptop acts as Server (Host) · 3 Laptops act as Clients over LAN TCP",
                Font      = AppTheme.FontBodySmall,
                ForeColor = ColorTranslator.FromHtml("#A8D5CC"),
                AutoSize  = true,
                Location  = new Point(24, 48)
            };
            header.Controls.AddRange([lblTitle, lblSub]);

            var body = new Panel
            {
                Dock    = DockStyle.Fill,
                Padding = new Padding(24, 18, 24, 18)
            };

            // Card 1: Server Mode
            var srvCard = new SurfaceCard
            {
                Dock    = DockStyle.Top,
                Height  = 112,
                Accent  = AppTheme.Primary,
                Padding = new Padding(18, 14, 18, 14)
            };
            var lblSrvH = AppTheme.TextLabel("1. Host as Server (1 Member Laptop)", AppTheme.FontHeading3, AppTheme.TextDark);
            var lblSrvD = AppTheme.TextLabel(
                $"Shares the central SQLite database over TCP Port {AppSettings.TcpPort}. Your IP: {string.Join(", ", AppSettings.GetLocalIPv4Addresses())}",
                AppTheme.FontBodySmall, AppTheme.TextMedium);
            var btnServer = AppTheme.PrimaryButton("Start Server Host");
            btnServer.Height      = 38;
            btnServer.MinimumSize = new Size(165, 38);
            btnServer.Click += (_, _) =>
            {
                SelectedMode = LaunchMode.ServerHost;
                DialogResult = DialogResult.OK;
                Close();
            };
            srvCard.Controls.AddRange([lblSrvH, lblSrvD, btnServer]);
            srvCard.Resize += (_, _) =>
            {
                var a = srvCard.DisplayRectangle;
                btnServer.Location = new Point(a.Right - btnServer.Width, a.Top + (a.Height - btnServer.Height) / 2);
                int maxW = Math.Max(140, btnServer.Left - a.Left - 14);
                lblSrvH.MaximumSize = new Size(maxW, 0);
                lblSrvD.MaximumSize = new Size(maxW, 0);
                lblSrvH.Location    = new Point(a.Left, a.Top);
                lblSrvD.Location    = new Point(a.Left, lblSrvH.Bottom + 4);
            };

            var spacer1 = new Panel { Dock = DockStyle.Top, Height = 14 };

            // Card 2: Client Mode
            var cliCard = new SurfaceCard
            {
                Dock    = DockStyle.Top,
                Height  = 152,
                Accent  = AppTheme.Success,
                Padding = new Padding(18, 14, 18, 14)
            };
            var lblCliH = AppTheme.TextLabel("2. Connect as Client (3 Client Laptops)", AppTheme.FontHeading3, AppTheme.TextDark);
            var lblCliD = AppTheme.TextLabel(
                "Enter the Server Laptop's IPv4 address and Port to connect over LAN:",
                AppTheme.FontBodySmall, AppTheme.TextMedium);

            var lblIp = AppTheme.FieldLabel("Server IP:");
            _txtServerIp = new TextBox
            {
                Font        = AppTheme.FontBody,
                BackColor   = AppTheme.Background,
                ForeColor   = AppTheme.TextDark,
                BorderStyle = BorderStyle.FixedSingle,
                Text        = AppSettings.IsRemoteClientMode ? AppSettings.ServerHost : "192.168.1.10",
                Width       = 175
            };
            var lblPort = AppTheme.FieldLabel("Port:");
            _txtServerPort = new TextBox
            {
                Font        = AppTheme.FontBody,
                BackColor   = AppTheme.Background,
                ForeColor   = AppTheme.TextDark,
                BorderStyle = BorderStyle.FixedSingle,
                Text        = AppSettings.ServerPort.ToString(),
                Width       = 70
            };

            var btnClient = AppTheme.PrimaryButton("Connect & Sign In");
            btnClient.Height      = 38;
            btnClient.MinimumSize = new Size(165, 38);
            btnClient.Click += (_, _) =>
            {
                string ip = _txtServerIp.Text.Trim();
                if (string.IsNullOrWhiteSpace(ip))
                {
                    MessageBox.Show("Please enter the Server Laptop's IP address.", "Validation",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (!int.TryParse(_txtServerPort.Text.Trim(), out int port) || port <= 0 || port > 65535)
                {
                    MessageBox.Show("Please enter a valid TCP port (1–65535).", "Validation",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                ServerHost   = ip;
                ServerPort   = port;
                SelectedMode = LaunchMode.RemoteClient;
                AppSettings.SaveNetworkConfig(ip, port, true);
                DialogResult = DialogResult.OK;
                Close();
            };

            cliCard.Controls.AddRange([lblCliH, lblCliD, lblIp, _txtServerIp, lblPort, _txtServerPort, btnClient]);
            cliCard.Resize += (_, _) =>
            {
                var a = cliCard.DisplayRectangle;
                lblCliH.MaximumSize = new Size(a.Width, 0);
                lblCliD.MaximumSize = new Size(a.Width, 0);
                lblCliH.Location    = new Point(a.Left, a.Top);
                lblCliD.Location    = new Point(a.Left, lblCliH.Bottom + 4);

                int rowY = lblCliD.Bottom + 14;
                lblIp.Location         = new Point(a.Left, rowY + 5);
                _txtServerIp.Location  = new Point(lblIp.Right + 6, rowY + 2);
                lblPort.Location       = new Point(_txtServerIp.Right + 12, rowY + 5);
                _txtServerPort.Location = new Point(lblPort.Right + 6, rowY + 2);
                btnClient.Location     = new Point(a.Right - btnClient.Width, rowY - 2);
            };

            var spacer2 = new Panel { Dock = DockStyle.Top, Height = 12 };

            var btnStandalone = AppTheme.GhostButton("Or Run Standalone Offline Mode (Single Laptop Only)");
            btnStandalone.Dock   = DockStyle.Top;
            btnStandalone.Height = 38;
            btnStandalone.Click += (_, _) =>
            {
                SelectedMode = LaunchMode.StandaloneLocal;
                AppSettings.SaveNetworkConfig(AppSettings.TcpHost, AppSettings.TcpPort, false);
                DialogResult = DialogResult.OK;
                Close();
            };

            body.Controls.Add(btnStandalone);
            body.Controls.Add(spacer2);
            body.Controls.Add(cliCard);
            body.Controls.Add(spacer1);
            body.Controls.Add(srvCard);

            Controls.Add(body);
            Controls.Add(header);
        }
    }
}
