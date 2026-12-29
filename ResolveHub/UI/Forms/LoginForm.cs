using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using ResolveHub.Config;
using ResolveHub.Core.Models;
using ResolveHub.Core.Security;
using ResolveHub.Data;
using ResolveHub.Network;
using ResolveHub.UI.Theme;

namespace ResolveHub.UI.Forms
{

    public sealed class LoginForm : Form
    {

        private readonly DatabaseService _db;
        private readonly bool            _allowModeSwitch;

        private TextBox   _txtEmail      = null!;
        private TextBox   _txtPassword   = null!;
        private Button    _btnLogin      = null!;
        private Label     _lblError      = null!;
        private CheckBox  _chkShowPwd    = null!;
        private LinkLabel _lnkRegister   = null!;
        private TextBox?  _txtServerIp;
        private TextBox?  _txtServerPort;
        private Label?    _lblNetStatus;

        public LoginForm(DatabaseService db, bool allowModeSwitch = true)
        {
            _db              = db ?? throw new ArgumentNullException(nameof(db));
            _allowModeSwitch = allowModeSwitch;
            InitializeComponent();
            if (_allowModeSwitch && _db.IsRemoteMode)
                Shown += async (_, _) => await TestServerConnectionAsync(silentSuccess: false);
        }

        private void InitializeComponent()
        {

            Text            = "Resolve Hub — Login";
            Size            = new Size(1000, 680);
            MinimumSize     = new Size(800, 580);
            StartPosition   = FormStartPosition.CenterScreen;
            BackColor       = AppTheme.Background;
            FormBorderStyle = FormBorderStyle.Sizable;
            DoubleBuffered  = true;

            var root = new TableLayoutPanel
            {
                Dock        = DockStyle.Fill,
                ColumnCount = 2,
                RowCount    = 1,
                Padding     = Padding.Empty
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            Controls.Add(root);

            var leftPanel = BuildBrandPanel();
            root.Controls.Add(leftPanel, 0, 0);

            var rightPanel = BuildFormPanel();
            root.Controls.Add(rightPanel, 1, 0);
        }

        private Panel BuildBrandPanel()
        {
            var panel = new Panel
            {
                Dock      = DockStyle.Fill,
                BackColor = AppTheme.Secondary,
                Padding   = new Padding(AppTheme.SpaceXL)
            };

            var layout = new TableLayoutPanel
            {
                Dock        = DockStyle.Fill,
                ColumnCount = 1,
                RowCount    = 4,
                BackColor   = Color.Transparent
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 15f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 15f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 20f));
            panel.Controls.Add(layout);

            var logoLabel = new Label
            {
                Text      = "🏫",
                Font      = new Font("Segoe UI Emoji", 36f),
                ForeColor = Color.White,
                AutoSize  = false,
                Dock      = DockStyle.Fill,
                TextAlign = ContentAlignment.BottomLeft
            };
            layout.Controls.Add(logoLabel, 0, 0);

            var appName = new Label
            {
                Text      = "Resolve Hub",
                Font      = new Font("Segoe UI", 24f, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize  = false,
                Dock      = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };
            layout.Controls.Add(appName, 0, 1);

            var tagline = new Label
            {
                Text      = "Student Grievance\nManagement System\n\nRaise. Track.\nResolve.",
                Font      = new Font("Segoe UI", 14f, FontStyle.Regular),
                ForeColor = ColorTranslator.FromHtml("#A8D5CC"),
                AutoSize  = false,
                Dock      = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };
            layout.Controls.Add(tagline, 0, 2);

            var version = new Label
            {
                Text      = $"Version {Config.AppSettings.AppVersion}",
                Font      = AppTheme.FontCaption,
                ForeColor = ColorTranslator.FromHtml("#6B8A84"),
                AutoSize  = false,
                Dock      = DockStyle.Fill,
                TextAlign = ContentAlignment.BottomLeft
            };
            layout.Controls.Add(version, 0, 3);

            return panel;
        }

        private Panel BuildFormPanel()
        {
            var outer = new Panel
            {
                Dock      = DockStyle.Fill,
                BackColor = AppTheme.Background,
                Padding   = new Padding(AppTheme.SpaceXL, 0, AppTheme.SpaceXL, 0)
            };

            var centreLayout = new TableLayoutPanel
            {
                Dock        = DockStyle.Fill,
                ColumnCount = 1,
                RowCount    = 3,
                BackColor   = Color.Transparent
            };
            centreLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, _allowModeSwitch ? 92 : 40));
            centreLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 85f));
            centreLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 15f));
            outer.Controls.Add(centreLayout);

            if (_allowModeSwitch)
                centreLayout.Controls.Add(BuildNetworkBar(), 0, 0);

            var card = BuildCard();
            centreLayout.Controls.Add(card, 0, 1);

            return outer;
        }

        private Panel BuildNetworkBar()
        {
            var wrap = new Panel
            {
                Dock    = DockStyle.Fill,
                Padding = new Padding(0, 14, 0, 8),
                BackColor = Color.Transparent
            };

            var bar = new Panel
            {
                Dock      = DockStyle.Fill,
                BackColor = AppTheme.Surface,
                Padding   = new Padding(12, 8, 12, 8)
            };
            bar.Paint += PaintCardBorder;

            var lblHost = AppTheme.TextLabel("Server IP:", AppTheme.FontCaption, AppTheme.TextMedium);
            _txtServerIp = new TextBox
            {
                Font        = AppTheme.FontBodySmall,
                BackColor   = AppTheme.Background,
                ForeColor   = AppTheme.TextDark,
                BorderStyle = BorderStyle.FixedSingle,
                Text        = _db.IsRemoteMode ? _db.RemoteHost : AppSettings.ServerHost,
                Width       = 130
            };

            var lblPort = AppTheme.TextLabel("Port:", AppTheme.FontCaption, AppTheme.TextMedium);
            _txtServerPort = new TextBox
            {
                Font        = AppTheme.FontBodySmall,
                BackColor   = AppTheme.Background,
                ForeColor   = AppTheme.TextDark,
                BorderStyle = BorderStyle.FixedSingle,
                Text        = (_db.IsRemoteMode ? _db.RemotePort : AppSettings.ServerPort).ToString(),
                Width       = 55
            };

            var btnConnect = AppTheme.PrimaryButton("Connect");
            btnConnect.Height      = 28;
            btnConnect.MinimumSize = new Size(82, 28);
            btnConnect.Font        = AppTheme.FontBodySmall;
            btnConnect.Padding     = new Padding(8, 2, 8, 2);
            btnConnect.Click += async (_, _) => await ConnectRemoteAsync();

            var btnLocal = AppTheme.GhostButton("Local");
            btnLocal.Height      = 28;
            btnLocal.MinimumSize = new Size(64, 28);
            btnLocal.Font        = AppTheme.FontBodySmall;
            btnLocal.Click += (_, _) =>
            {
                _db.EnableLocalMode();
                AppSettings.SaveNetworkConfig(AppSettings.TcpHost, AppSettings.TcpPort, false);
                if (_lblNetStatus != null)
                {
                    _lblNetStatus.Text      = "● Local Offline Mode (this laptop's database)";
                    _lblNetStatus.ForeColor = AppTheme.TextMedium;
                }
            };

            _lblNetStatus = AppTheme.TextLabel(
                _db.IsRemoteMode
                    ? $"● Remote Client -> {_db.RemoteHost}:{_db.RemotePort} (checking…)"
                    : "● Local Offline Mode (this laptop's database)",
                AppTheme.FontCaption,
                _db.IsRemoteMode ? AppTheme.Primary : AppTheme.TextMedium);

            bar.Controls.AddRange([lblHost, _txtServerIp, lblPort, _txtServerPort, btnConnect, btnLocal, _lblNetStatus]);
            bar.Resize += (_, _) =>
            {
                lblHost.Location        = new Point(10, 10);
                _txtServerIp.Location   = new Point(lblHost.Right + 4, 7);
                lblPort.Location        = new Point(_txtServerIp.Right + 8, 10);
                _txtServerPort.Location = new Point(lblPort.Right + 4, 7);
                btnConnect.Location     = new Point(_txtServerPort.Right + 8, 6);
                btnLocal.Location       = new Point(btnConnect.Right + 6, 6);
                _lblNetStatus.Location  = new Point(10, 38);
            };

            wrap.Controls.Add(bar);
            return wrap;
        }

        private async Task ConnectRemoteAsync()
        {
            if (_txtServerIp == null || _txtServerPort == null || _lblNetStatus == null) return;
            string host = _txtServerIp.Text.Trim();
            if (string.IsNullOrWhiteSpace(host) ||
                !int.TryParse(_txtServerPort.Text.Trim(), out int port) ||
                port <= 0 || port > 65535)
            {
                _lblNetStatus.ForeColor = AppTheme.Danger;
                _lblNetStatus.Text      = "● Enter a valid Server IP and Port (1–65535).";
                return;
            }

            _db.EnableRemoteClient(host, port);
            AppSettings.SaveNetworkConfig(host, port, true);
            await TestServerConnectionAsync(silentSuccess: false);
        }

        private async Task TestServerConnectionAsync(bool silentSuccess)
        {
            if (_lblNetStatus == null || _lblNetStatus.IsDisposed) return;

            string host = _db.RemoteHost;
            int    port = _db.RemotePort;
            _lblNetStatus.ForeColor = AppTheme.TextMedium;
            _lblNetStatus.Text      = $"● Connecting to {host}:{port}…";

            var sw = Stopwatch.StartNew();
            var resp = await LocalTcpClient.SendAsync(host, port, "PING");
            sw.Stop();

            if (IsDisposed || _lblNetStatus.IsDisposed) return;

            if (resp.Success)
            {
                if (!silentSuccess)
                {
                    _lblNetStatus.ForeColor = AppTheme.Success;
                    _lblNetStatus.Text      = $"● Connected to Server {host}:{port} ({sw.ElapsedMilliseconds} ms)";
                }
            }
            else
            {
                _lblNetStatus.ForeColor = AppTheme.Danger;
                _lblNetStatus.Text      = $"● Server unreachable at {host}:{port} — start Server on host laptop";
            }
        }

        private Panel BuildCard()
        {
            var card = new Panel
            {
                Dock      = DockStyle.Fill,
                BackColor = AppTheme.Surface,
                Padding   = new Padding(AppTheme.SpaceXL),
                Margin    = new Padding(0)
            };
            card.Paint += PaintCardBorder;

            var layout = new TableLayoutPanel
            {
                Dock        = DockStyle.Fill,
                ColumnCount = 1,
                RowCount    = 9,
                BackColor   = Color.Transparent
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            card.Controls.Add(layout);

            var heading = new Label
            {
                Text      = "Welcome back",
                Font      = AppTheme.FontHeading1,
                ForeColor = AppTheme.TextDark,
                AutoSize  = false,
                Dock      = DockStyle.Fill,
                TextAlign = ContentAlignment.BottomLeft
            };
            layout.Controls.Add(heading, 0, 0);

            var sub = new Label
            {
                Text      = "Sign in to your account",
                Font      = AppTheme.FontBody,
                ForeColor = AppTheme.TextMedium,
                AutoSize  = false,
                Dock      = DockStyle.Fill,
                TextAlign = ContentAlignment.TopLeft
            };
            layout.Controls.Add(sub, 0, 1);

            layout.Controls.Add(new Label { Dock = DockStyle.Fill, BackColor = Color.Transparent }, 0, 2);

            var lblEmail = AppTheme.FieldLabel("Email address");
            lblEmail.Dock = DockStyle.Fill;
            layout.Controls.Add(lblEmail, 0, 3);

            _txtEmail = new TextBox
            {
                Dock        = DockStyle.Fill,
                Font        = AppTheme.FontBody,
                BackColor   = AppTheme.Background,
                ForeColor   = AppTheme.TextDark,
                BorderStyle = BorderStyle.FixedSingle,
                PlaceholderText = "2024cs042@uet.edu.pk"
            };
            layout.Controls.Add(_txtEmail, 0, 4);

            var lblPwd = AppTheme.FieldLabel("Password");
            lblPwd.Dock = DockStyle.Fill;
            layout.Controls.Add(lblPwd, 0, 5);

            _txtPassword = new TextBox
            {
                Dock            = DockStyle.Fill,
                Font            = AppTheme.FontBody,
                BackColor       = AppTheme.Background,
                ForeColor       = AppTheme.TextDark,
                BorderStyle     = BorderStyle.FixedSingle,
                UseSystemPasswordChar = true,
                PlaceholderText = "Enter your password"
            };
            layout.Controls.Add(_txtPassword, 0, 6);

            var optRow = new TableLayoutPanel
            {
                Dock        = DockStyle.Fill,
                ColumnCount = 2,
                RowCount    = 1,
                BackColor   = Color.Transparent,
                Margin      = new Padding(0)
            };
            optRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            optRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

            _chkShowPwd = new CheckBox
            {
                Text      = "Show password",
                Font      = AppTheme.FontBodySmall,
                ForeColor = AppTheme.TextMedium,
                Anchor    = AnchorStyles.Left | AnchorStyles.Top,
                AutoSize  = true
            };
            _chkShowPwd.CheckedChanged += (_, _) =>
                _txtPassword.UseSystemPasswordChar = !_chkShowPwd.Checked;
            optRow.Controls.Add(_chkShowPwd, 0, 0);

            _lblError = new Label
            {
                Text      = "",
                Font      = AppTheme.FontBodySmall,
                ForeColor = AppTheme.Danger,
                AutoSize  = false,
                Dock      = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight
            };
            optRow.Controls.Add(_lblError, 1, 0);
            layout.Controls.Add(optRow, 0, 7);

            var bottomLayout = new TableLayoutPanel
            {
                Dock        = DockStyle.Fill,
                ColumnCount = 1,
                RowCount    = 3,
                BackColor   = Color.Transparent,
                Margin      = new Padding(0)
            };
            bottomLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, AppTheme.SpaceMD));
            bottomLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, AppTheme.ButtonHeight));
            bottomLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            bottomLayout.Controls.Add(new Label { BackColor = Color.Transparent }, 0, 0);

            _btnLogin = AppTheme.PrimaryButton("Sign In");
            _btnLogin.Dock   = DockStyle.Fill;
            _btnLogin.Click += BtnLogin_ClickAsync;
            bottomLayout.Controls.Add(_btnLogin, 0, 1);

            _lnkRegister = new LinkLabel
            {
                Text      = "Don't have an account? Register here",
                Font      = AppTheme.FontBody,
                LinkColor = AppTheme.Primary,
                ActiveLinkColor = AppTheme.PrimaryDark,
                TextAlign = ContentAlignment.MiddleCenter,
                Dock      = DockStyle.Fill
            };
            _lnkRegister.LinkClicked += (_, _) => OpenRegisterForm();
            bottomLayout.Controls.Add(_lnkRegister, 0, 2);

            layout.Controls.Add(bottomLayout, 0, 8);

            _txtPassword.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter) BtnLogin_ClickAsync(this, EventArgs.Empty);
            };

            return card;
        }

        private async void BtnLogin_ClickAsync(object? sender, EventArgs e)
        {
            _lblError.Text  = "";
            _btnLogin.Enabled = false;
            _btnLogin.Text  = "Signing in…";

            try
            {
                string email    = _txtEmail.Text.Trim();
                string password = _txtPassword.Text;

                if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
                {
                    ShowError("Please enter your email and password.");
                    return;
                }

                User? user = await Task.Run(() => _db.FindUserByEmail(email));

                if (user is null || !SecureHasher.Verify(password, user.PasswordHash))
                {
                    ShowError("Invalid email or password.");
                    return;
                }

                Form dashboard = user.Role switch
                {
                    UserRole.FloorIncharge => new FloorInchargeDashboardForm(_db, user),
                    UserRole.ResidentTutor => new RtDashboardForm(_db, user),
                    UserRole.SeniorWarden  => new SeniorWardenDashboardForm(_db, user),
                    UserRole.Admin         => new AdminDashboardForm(_db, user),
                    _                      => new StudentDashboardForm(_db, user)
                };

                LaunchDashboard(dashboard);
            }
            catch (Exception ex)
            {
                ShowError($"An error occurred: {ex.Message}");
            }
            finally
            {
                _btnLogin.Enabled = true;
                _btnLogin.Text    = "Sign In";
            }
        }

        private void LaunchDashboard(Form dashboard)
        {
            if (WindowState == FormWindowState.Maximized)
            {
                dashboard.WindowState = FormWindowState.Maximized;
            }
            else if (WindowState == FormWindowState.Normal && (Width > 1000 || Height > 680))
            {
                dashboard.StartPosition = FormStartPosition.Manual;
                int w = Math.Max(dashboard.Size.Width, Width);
                int h = Math.Max(dashboard.Size.Height, Height);
                dashboard.Bounds = new Rectangle(Location.X, Location.Y, w, h);
            }

            void OnLoggedOut(object? s, EventArgs e)
            {
                if (dashboard.WindowState == FormWindowState.Maximized)
                {
                    WindowState = FormWindowState.Maximized;
                }
                else if (dashboard.WindowState == FormWindowState.Normal)
                {
                    WindowState = FormWindowState.Normal;
                    Bounds = dashboard.Bounds;
                }
                _txtPassword.Text = "";
                _lblError.Text    = "";
                Show();
            }

            if (dashboard is StudentDashboardForm sd) sd.LoggedOut += OnLoggedOut;
            else if (dashboard is FloorInchargeDashboardForm fd) fd.LoggedOut += OnLoggedOut;
            else if (dashboard is RtDashboardForm rtd) rtd.LoggedOut += OnLoggedOut;
            else if (dashboard is SeniorWardenDashboardForm swd) swd.LoggedOut += OnLoggedOut;
            else if (dashboard is AdminDashboardForm ad) ad.LoggedOut += OnLoggedOut;

            dashboard.FormClosed += (_, args) =>
            {
                if (args is FormClosedEventArgs fce && fce.CloseReason != CloseReason.UserClosing)
                    return;
                if (!Visible) Close();
            };

            dashboard.Show();
            Hide();
        }

        private void OpenRegisterForm()
        {
            var register = new RegisterForm(_db);
            register.RegistrationSucceeded += OnRegistrationSucceeded;
            register.ShowDialog(this);
        }

        private void OnRegistrationSucceeded(User user)
        {
            _txtEmail.Text    = user.Email;
            _txtPassword.Text = "";
            _txtPassword.Focus();
        }

        private void ShowError(string message) => _lblError.Text = message;

        private static void PaintCardBorder(object? sender, PaintEventArgs e)
        {
            if (sender is not Panel p) return;
            using var pen = new Pen(AppTheme.Border, 1);
            e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
        }
    }
}
