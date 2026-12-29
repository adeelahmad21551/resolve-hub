using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using ResolveHub.Config;
using ResolveHub.Data;
using ResolveHub.Network;
using ResolveHub.UI.Theme;

namespace ResolveHub.UI.Forms
{
    public sealed class ServerHostForm : Form
    {
        private readonly DatabaseService _db;
        private readonly LocalTcpServer  _server = new();
        private readonly int             _port;
        private readonly ConcurrentQueue<string> _pendingLogs = new();
        private readonly System.Windows.Forms.Timer _uiTimer  = new() { Interval = 250 };

        private Label   _lblStatus       = null!;
        private TextBox _txtIps          = null!;
        private Label   _lblReqCount     = null!;
        private Label   _lblClientCount  = null!;
        private Label   _lblDbSummary    = null!;
        private TextBox _txtLog          = null!;
        private Button  _btnOpenClient   = null!;
        private Button  _btnFirewall     = null!;
        private Button  _btnClearLog     = null!;

        public ServerHostForm(DatabaseService db, int port = AppSettings.TcpPort)
        {
            _db   = db ?? throw new ArgumentNullException(nameof(db));
            _port = port is > 0 and <= 65535 ? port : AppSettings.TcpPort;

            InitializeComponent();
            StartHostServer();
            _uiTimer.Tick += (_, _) => FlushUiUpdates();
            _uiTimer.Start();
        }

        private void InitializeComponent()
        {
            Text            = "Resolve Hub — LAN Host Server";
            Size            = new Size(980, 700);
            MinimumSize     = new Size(820, 580);
            StartPosition   = FormStartPosition.CenterScreen;
            BackColor       = AppTheme.Background;
            Font            = AppTheme.FontBody;
            FormBorderStyle = FormBorderStyle.Sizable;
            DoubleBuffered  = true;

            var header = new Panel
            {
                Dock      = DockStyle.Top,
                Height    = 78,
                BackColor = AppTheme.Secondary,
                Padding   = new Padding(24, 14, 24, 14)
            };

            var lblTitle = new Label
            {
                Text      = "Resolve Hub — Network Server Host",
                Font      = AppTheme.FontHeading2,
                ForeColor = Color.White,
                AutoSize  = true,
                Location  = new Point(24, 12)
            };
            var lblSub = new Label
            {
                Text      = "1 Server Laptop + 3 Client Laptops over TCP/IP Socket",
                Font      = AppTheme.FontBodySmall,
                ForeColor = ColorTranslator.FromHtml("#A8D5CC"),
                AutoSize  = true,
                Location  = new Point(24, 44)
            };
            _lblStatus = new Label
            {
                Text      = "STARTING…",
                Font      = new Font(AppTheme.FontBody, FontStyle.Bold),
                ForeColor = AppTheme.Success,
                AutoSize  = false,
                Dock      = DockStyle.Right,
                Width     = 260,
                TextAlign = ContentAlignment.MiddleRight
            };
            header.Controls.Add(lblTitle);
            header.Controls.Add(lblSub);
            header.Controls.Add(_lblStatus);

            var body = new Panel
            {
                Dock    = DockStyle.Fill,
                Padding = new Padding(22, 18, 22, 18)
            };

            // Endpoint card
            var infoCard = new SurfaceCard
            {
                Dock    = DockStyle.Top,
                Height  = 136,
                Accent  = AppTheme.Primary,
                Padding = new Padding(18, 14, 18, 12)
            };

            var lblIpPrompt = AppTheme.TextLabel(
                $"Give one of these LAN IPv4 addresses + Port {_port} to the 3 Client laptops:",
                AppTheme.FontLabel, AppTheme.TextDark);
            lblIpPrompt.Font = new Font(AppTheme.FontLabel, FontStyle.Bold);

            _txtIps = new TextBox
            {
                ReadOnly    = true,
                Font        = new Font("Consolas", 11.5f, FontStyle.Bold),
                BackColor   = AppTheme.Background,
                ForeColor   = AppTheme.PrimaryDark,
                BorderStyle = BorderStyle.FixedSingle,
                Text        = string.Join("   |   ", AppSettings.GetLocalIPv4Addresses())
            };

            var btnCopyIp = AppTheme.GhostButton("Copy Primary IP");
            btnCopyIp.Height      = 36;
            btnCopyIp.MinimumSize = new Size(135, 36);
            btnCopyIp.Click += (_, _) =>
            {
                string primary = AppSettings.GetLocalIPv4Addresses().FirstOrDefault() ?? "127.0.0.1";
                Clipboard.SetText(primary);
                MessageBox.Show($"Copied Server IP: {primary}\nPort: {_port}", "Copied",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            _btnFirewall = AppTheme.GhostButton($"Allow Port {_port} (Firewall)");
            _btnFirewall.Height      = 36;
            _btnFirewall.MinimumSize = new Size(195, 36);
            _btnFirewall.Click += (_, _) => TryAddFirewallRule();

            _btnOpenClient = AppTheme.PrimaryButton("Open Client Login (This Laptop)");
            _btnOpenClient.Height      = 36;
            _btnOpenClient.MinimumSize = new Size(235, 36);
            _btnOpenClient.Click += (_, _) => OpenLocalClientLogin();

            infoCard.Controls.AddRange([lblIpPrompt, _txtIps, btnCopyIp, _btnFirewall, _btnOpenClient]);
            infoCard.Resize += (_, _) =>
            {
                var a = infoCard.DisplayRectangle;
                lblIpPrompt.Location = new Point(a.Left, a.Top);
                _txtIps.SetBounds(a.Left, lblIpPrompt.Bottom + 6, Math.Max(220, a.Width - btnCopyIp.Width - 12), 30);
                btnCopyIp.Location   = new Point(_txtIps.Right + 10, _txtIps.Top - 2);
                int btnY = _txtIps.Bottom + 12;
                _btnOpenClient.Location = new Point(a.Left, btnY);
                _btnFirewall.Location   = new Point(_btnOpenClient.Right + 10, btnY);
            };

            // Stats row
            var statsRow = new TableLayoutPanel
            {
                Dock        = DockStyle.Top,
                Height      = 96,
                ColumnCount = 3,
                RowCount    = 1,
                Padding     = new Padding(0, 12, 0, 12),
                BackColor   = Color.Transparent
            };
            statsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            statsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            statsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));

            statsRow.Controls.Add(MakeStat("TCP Requests Served", AppTheme.Primary, out _lblReqCount), 0, 0);
            statsRow.Controls.Add(MakeStat("Client IPs Seen",     AppTheme.Success, out _lblClientCount), 1, 0);
            statsRow.Controls.Add(MakeStat("Host Database",       AppTheme.Warning, out _lblDbSummary), 2, 0);

            // Live log card
            var logCard = new SurfaceCard
            {
                Dock    = DockStyle.Fill,
                Padding = new Padding(16, 12, 16, 14)
            };

            var logHeader = new Panel { Dock = DockStyle.Top, Height = 36 };
            var lblLogTitle = AppTheme.TextLabel("Live Client-Server TCP Traffic Log", AppTheme.FontHeading3, AppTheme.TextDark);
            lblLogTitle.Location = new Point(0, 4);
            _btnClearLog = AppTheme.GhostButton("Clear Log");
            _btnClearLog.Height      = 32;
            _btnClearLog.MinimumSize = new Size(95, 32);
            _btnClearLog.Dock        = DockStyle.Right;
            _btnClearLog.Click += (_, _) => _txtLog.Clear();
            logHeader.Controls.Add(lblLogTitle);
            logHeader.Controls.Add(_btnClearLog);

            _txtLog = new TextBox
            {
                Dock        = DockStyle.Fill,
                Multiline   = true,
                ReadOnly    = true,
                ScrollBars  = ScrollBars.Vertical,
                BackColor   = ColorTranslator.FromHtml("#0F1F1D"),
                ForeColor   = ColorTranslator.FromHtml("#B8F2E4"),
                Font        = new Font("Consolas", 9.5f),
                BorderStyle = BorderStyle.None
            };

            logCard.Controls.Add(_txtLog);
            logCard.Controls.Add(logHeader);

            body.Controls.Add(logCard);
            body.Controls.Add(statsRow);
            body.Controls.Add(infoCard);

            Controls.Add(body);
            Controls.Add(header);
        }

        private static SurfaceCard MakeStat(string caption, Color accent, out Label valueLbl)
        {
            var card = new SurfaceCard
            {
                Dock    = DockStyle.Fill,
                Margin  = new Padding(0, 0, 10, 0),
                Accent  = accent,
                Padding = new Padding(14, 10, 14, 8)
            };
            var cap = AppTheme.TextLabel(caption, AppTheme.FontCaption, AppTheme.TextMedium);
            var val = AppTheme.TextLabel("0", AppTheme.FontHeading2, AppTheme.TextDark);
            card.Controls.Add(cap);
            card.Controls.Add(val);
            card.Resize += (_, _) =>
            {
                var a = card.DisplayRectangle;
                cap.Location = new Point(a.Left, a.Top);
                val.Location = new Point(a.Left, cap.Bottom + 4);
            };
            valueLbl = val;
            return card;
        }

        private void StartHostServer()
        {
            _server.OnLogMessage += msg => _pendingLogs.Enqueue(msg);
            try
            {
                _server.StartHost(_db, _port, listenOnAllInterfaces: true);
                _lblStatus.Text      = $"● ONLINE (PORT {_port})";
                _lblStatus.ForeColor = ColorTranslator.FromHtml("#4BE3B5");
                RefreshDbSummary();
            }
            catch (Exception ex)
            {
                _lblStatus.Text      = "● PORT BUSY / ERROR";
                _lblStatus.ForeColor = ColorTranslator.FromHtml("#FF8080");
                _pendingLogs.Enqueue($"[ERROR] Failed to bind TCP port {_port}: {ex.Message}");
                MessageBox.Show(
                    $"Could not start TCP server on port {_port}:\n{ex.Message}\n\n" +
                    "Close any other running ResolveHub instance and try again.",
                    "Server Port Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void FlushUiUpdates()
        {
            if (IsDisposed) return;

            while (_pendingLogs.TryDequeue(out string? line))
            {
                if (_txtLog.TextLength > 32_000)
                    _txtLog.Text = _txtLog.Text[^16_000..];
                _txtLog.AppendText(line + Environment.NewLine);
            }

            _lblReqCount.Text    = _server.TotalRequests.ToString();
            _lblClientCount.Text = _server.UniqueClientCount.ToString();
            RefreshDbSummary();
        }

        private void RefreshDbSummary()
        {
            try
            {
                var stats = _db.GetDatabaseStats();
                _lblDbSummary.Text = $"{stats.TotalUsers} Users · {stats.TotalComplaints} Complaints";
            }
            catch
            {
            }
        }

        private void OpenLocalClientLogin()
        {
            _db.EnableLocalMode();
            var login = new LoginForm(_db, allowModeSwitch: false);
            login.Show(this);
        }

        private void TryAddFirewallRule()
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName        = "netsh",
                    Arguments       = $"advfirewall firewall add rule name=\"ResolveHub TCP {_port}\" dir=in action=allow protocol=TCP localport={_port}",
                    UseShellExecute = true,
                    Verb            = "runas",
                    WindowStyle     = ProcessWindowStyle.Hidden
                };
                var proc = Process.Start(psi);
                proc?.WaitForExit(5000);
                MessageBox.Show(
                    $"Windows Firewall inbound rule for TCP Port {_port} applied.\n" +
                    "The 3 client laptops can now connect to this server's LAN IP.",
                    "Firewall Updated", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Could not add firewall rule automatically ({ex.Message}).\n\n" +
                    $"Run this in an Administrator Command Prompt:\n" +
                    $"netsh advfirewall firewall add rule name=\"ResolveHub TCP {_port}\" dir=in action=allow protocol=TCP localport={_port}",
                    "Manual Firewall Step", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _uiTimer.Stop();
            _uiTimer.Dispose();
            _server.Stop();
            _server.Dispose();
            base.OnFormClosed(e);
        }
    }
}
