using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using ResolveHub.Config;
using ResolveHub.Core.Engine;
using ResolveHub.Core.Models;
using ResolveHub.Core.Security;
using ResolveHub.Data;
using ResolveHub.Network;
using ResolveHub.UI.Theme;

namespace ResolveHub.UI.Forms
{
    public sealed class AdminDashboardForm : Form
    {
        private const string RoleDisplayName = "Admin";

        public event EventHandler? LoggedOut;

        private readonly DatabaseService _db;
        private readonly User            _currentUser;
        private readonly LocalTcpServer  _server = new();
        private readonly Font            _boldFont;

        private ComplaintEngine       _engine        = new();
        private List<User>            _allUsers      = [];
        private List<Complaint>       _allComplaints = [];
        private List<ComplaintRemark> _allRemarks    = [];
        private List<SystemAuditLog>  _auditLogs     = [];
        private List<StaffSummary>    _authorities   = [];
        private List<NetworkDevice>   _devices       = [];
        private DatabaseStats         _dbStats       = new();
        private bool                  _serverRunning = false;
        private bool                  _isLoggingOut  = false;
        private bool                  _resourcesDisposed = false;

        private Panel _contentArea   = null!;
        private Panel _activeSideBtn = null!;
        private Panel _navDashboard  = null!;
        private Panel _navUsers      = null!;
        private Panel _navComplaints = null!;
        private Panel _navNetwork    = null!;
        private Panel _navAnalytics  = null!;
        private Panel _navDatabase   = null!;
        private Panel _navAudit      = null!;
        private Panel _navProfile    = null!;

        private Label _topWhoLabel       = null!;
        private Label _sidebarUserName   = null!;
        private Label _sidebarUserMeta   = null!;
        private Label _complaintsNavText = null!;

        private string?       _pendingSearchFilter;
        private EventHandler? _activeContentResizeHandler;

        public AdminDashboardForm(DatabaseService db, User user)
        {
            _db          = db   ?? throw new ArgumentNullException(nameof(db));
            _currentUser = user ?? throw new ArgumentNullException(nameof(user));
            _boldFont    = new Font(AppTheme.FontBody, FontStyle.Bold);

            ReloadData();
            InitializeComponent();

            try
            {
                _server.Start();
                _serverRunning = true;
            }
            catch
            {
                _serverRunning = false;
            }
        }

        private void ReloadData()
        {
            _engine        = new ComplaintEngine();
            _allComplaints = _db.GetAllComplaints();
            foreach (var c in _allComplaints)
                _engine.Ingest(c);

            _allUsers    = _db.GetAllUsers(includeInactive: true);
            _allRemarks  = _db.GetAllComplaintRemarks();
            _auditLogs   = _db.GetSystemAuditLogs(500);
            _authorities = _db.GetAllAuthoritySummaries();
            _devices     = _db.GetNetworkDevices();
            _dbStats     = _db.GetDatabaseStats();
        }

        private void LogAction(string action, string target, string details)
        {
            _db.LogSystemAudit(_currentUser.Id, _currentUser.FullName, RoleDisplayName, action, target, details);
        }

        private List<Complaint> GetOrderedComplaints() => _engine.GetAllByPriority().ToList();

        private static bool IsOpen(Complaint c) =>
            c.Status == ComplaintStatus.Pending || c.Status == ComplaintStatus.InProgress;

        private static bool IsOverdue(Complaint c) =>
            IsOpen(c) && c.HoursPending >= AppSettings.OverdueThresholdHours;

        private static string FormatRole(UserRole role) => role switch
        {
            UserRole.FloorIncharge => "Floor Incharge",
            UserRole.ResidentTutor => "Resident Tutor",
            UserRole.SeniorWarden  => "Senior Warden",
            UserRole.Admin         => "Admin",
            _                      => "Student"
        };

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
            return $"{bytes / (1024.0 * 1024.0):F2} MB";
        }

        private static string FormatLocation(Complaint c)
        {
            bool hasFloor = !string.IsNullOrWhiteSpace(c.FloorName);
            bool hasRoom  = !string.IsNullOrWhiteSpace(c.RoomNumber);
            if (hasFloor && hasRoom) return $"{c.FloorName} · {c.RoomNumber}";
            if (hasRoom)  return c.RoomNumber;
            if (hasFloor) return c.FloorName;
            return "—";
        }

        private static string ResolveFloorBucket(Complaint c)
        {
            if (!string.IsNullOrWhiteSpace(c.FloorName))
            {
                foreach (var f in AppSettings.Floors)
                    if (c.FloorName.Equals(f, StringComparison.OrdinalIgnoreCase))
                        return f;
            }

            string r = c.RoomNumber.Trim();
            if (r.StartsWith("1", StringComparison.Ordinal)) return "Floor 1";
            if (r.StartsWith("2", StringComparison.Ordinal)) return "Floor 2";
            if (r.StartsWith("3", StringComparison.Ordinal)) return "Floor 3";
            return "Other";
        }

        private void InitializeComponent()
        {
            Text            = "Resolve Hub — Admin Control Center";
            Size            = new Size(1320, 840);
            MinimumSize     = new Size(1120, 720);
            StartPosition   = FormStartPosition.CenterScreen;
            BackColor       = AppTheme.Background;
            Font            = AppTheme.FontBody;
            FormBorderStyle = FormBorderStyle.Sizable;
            AutoScaleMode   = AutoScaleMode.Dpi;
            DoubleBuffered  = true;

            var root = new TableLayoutPanel
            {
                Dock        = DockStyle.Fill,
                ColumnCount = 2,
                RowCount    = 1
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, AppTheme.SidebarWidth));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            Controls.Add(root);

            root.Controls.Add(BuildSidebar(), 0, 0);

            var mainCol = new TableLayoutPanel
            {
                Dock        = DockStyle.Fill,
                ColumnCount = 1,
                RowCount    = 2,
                BackColor   = AppTheme.Background
            };
            int topH = Math.Max(58, AppTheme.LineHeight(AppTheme.FontBody, 28));
            mainCol.RowStyles.Add(new RowStyle(SizeType.Absolute, topH));
            mainCol.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.Controls.Add(mainCol, 1, 0);

            mainCol.Controls.Add(BuildTopBar(), 0, 0);

            _contentArea = new Panel
            {
                Dock       = DockStyle.Fill,
                AutoScroll = true,
                BackColor  = AppTheme.Background,
                Padding    = new Padding(28, 22, 28, 24)
            };
            mainCol.Controls.Add(_contentArea, 0, 1);

            UpdateNavBadges();
            ShowDashboard();
        }

        private Panel BuildSidebar()
        {
            var sidebar = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Secondary };

            int brandH  = Math.Max(96, AppTheme.LineHeight(AppTheme.FontHeading3, 48));
            int logoutH = 46;
            int userH   = AppTheme.LineHeight(AppTheme.FontNavActive, 6)
                        + AppTheme.LineHeight(AppTheme.FontCaption, 6) + 32;

            var layout = new TableLayoutPanel
            {
                Dock        = DockStyle.Fill,
                ColumnCount = 1,
                RowCount    = 4,
                BackColor   = Color.Transparent
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, brandH));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, logoutH));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, userH));
            sidebar.Controls.Add(layout);

            layout.Controls.Add(BuildBrand(brandH), 0, 0);

            var nav = new FlowLayoutPanel
            {
                Dock          = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents  = false,
                AutoScroll    = true,
                Padding       = new Padding(AppTheme.SpaceSM, 0, AppTheme.SpaceSM, 0),
                BackColor     = Color.Transparent
            };
            _navDashboard  = AddNavItem(nav, AppTheme.IconHome,     "Overview",           ShowDashboard, true);
            _navUsers      = AddNavItem(nav, AppTheme.IconContact,  "User Management",    ShowUserManagement);
            _navComplaints = AddNavItem(nav, AppTheme.IconList,     "All Complaints",     ShowAllComplaints);
            _navNetwork    = AddNavItem(nav, AppTheme.IconBell,     "Network & Server",   ShowNetworkAndServer);
            _navAnalytics  = AddNavItem(nav, AppTheme.IconStack,    "System Analytics",   ShowAnalytics);
            _navDatabase   = AddNavItem(nav, AppTheme.IconEdit,     "Database & Storage", ShowDatabaseMaintenance);
            _navAudit      = AddNavItem(nav, AppTheme.IconCalendar, "Audit & History",    ShowAuditAndHistory);
            _navProfile    = AddNavItem(nav, AppTheme.IconWrench,   "Profile",            ShowProfile);

            _complaintsNavText = _navComplaints.Controls.OfType<Label>().First(l => l.Tag as string == "text");

            layout.Controls.Add(nav, 0, 1);
            layout.Controls.Add(BuildLogoutBlock(), 0, 2);
            layout.Controls.Add(BuildUserBlock(), 0, 3);
            return sidebar;
        }

        private Panel BuildBrand(int height)
        {
            var brand = new Panel { Dock = DockStyle.Fill, Height = height, BackColor = Color.Transparent };
            var name = new Label
            {
                Text        = "Resolve Hub",
                Font        = new Font("Segoe UI", 13.5f, FontStyle.Bold),
                ForeColor   = Color.White,
                AutoSize    = false,
                AutoEllipsis = false,
                UseMnemonic = false,
                TextAlign   = ContentAlignment.MiddleLeft,
                BackColor   = Color.Transparent
            };
            brand.Controls.Add(name);
            brand.Paint += (_, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                int size = 34;
                var rect = new Rectangle(14, (brand.Height - size) / 2, size, size);
                using var brush = new SolidBrush(AppTheme.Primary);
                e.Graphics.FillEllipse(brush, rect);
                using var markFont = new Font("Segoe UI", 13.5f, FontStyle.Bold);
                TextRenderer.DrawText(e.Graphics, "R", markFont, rect, Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            };
            void LayoutBrand()
            {
                int row = Math.Max(name.Font.Height + 10, 36);
                name.SetBounds(56, (brand.Height - row) / 2, Math.Max(60, brand.Width - 62), row);
            }
            brand.Resize += (_, _) => LayoutBrand();
            LayoutBrand();
            return brand;
        }

        private Panel BuildLogoutBlock()
        {
            var wrap = new Panel
            {
                Dock      = DockStyle.Fill,
                BackColor = Color.Transparent,
                Padding   = new Padding(12, 4, 12, 6)
            };
            var logoutBtn = new Button
            {
                Dock      = DockStyle.Fill,
                Text      = "⏻  Sign Out",
                Font      = AppTheme.FontBody,
                ForeColor = ColorTranslator.FromHtml("#D8EEE9"),
                BackColor = ColorTranslator.FromHtml("#143933"),
                FlatStyle = FlatStyle.Flat,
                Cursor    = Cursors.Hand,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding   = new Padding(10, 0, 10, 0)
            };
            logoutBtn.FlatAppearance.BorderSize         = 0;
            logoutBtn.FlatAppearance.MouseOverBackColor = AppTheme.Primary;
            logoutBtn.Click += (_, _) => PerformLogout();
            wrap.Controls.Add(logoutBtn);
            return wrap;
        }

        private Panel BuildUserBlock()
        {
            var userPanel = new Panel
            {
                Dock      = DockStyle.Fill,
                BackColor = AppTheme.PrimaryDark,
                Padding   = new Padding(20, 10, 16, 10)
            };
            _sidebarUserName = AppTheme.TextLabel(_currentUser.FullName, AppTheme.FontNavActive, Color.White);
            _sidebarUserMeta = AppTheme.TextLabel(
                $"{RoleDisplayName} · {_currentUser.StudentId}",
                AppTheme.FontCaption,
                ColorTranslator.FromHtml("#B7D9D1"));

            userPanel.Controls.Add(_sidebarUserName);
            userPanel.Controls.Add(_sidebarUserMeta);
            userPanel.Resize += (_, _) =>
            {
                var area = userPanel.DisplayRectangle;
                _sidebarUserName.MaximumSize = new Size(area.Width, 0);
                _sidebarUserMeta.MaximumSize = new Size(area.Width, 0);
                _sidebarUserName.Location    = new Point(area.Left, area.Top);
                _sidebarUserMeta.Location    = new Point(area.Left, _sidebarUserName.Bottom + 2);
            };
            return userPanel;
        }

        private Panel BuildTopBar()
        {
            var bar = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Surface, Padding = new Padding(28, 0, 28, 0) };
            bar.Paint += (_, e) =>
            {
                using var pen = new Pen(AppTheme.Border, 1);
                e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1);
            };
            _topWhoLabel = new Label
            {
                Text        = FormatTopBarWho(),
                Font        = AppTheme.FontBody,
                ForeColor   = AppTheme.TextMedium,
                AutoSize    = false,
                UseMnemonic = false,
                AutoEllipsis = true,
                Dock        = DockStyle.Fill,
                TextAlign   = ContentAlignment.MiddleLeft
            };
            var version = new Label
            {
                Text        = $"Resolve Hub   |   Version {AppSettings.AppVersion}",
                Font        = AppTheme.FontBodySmall,
                ForeColor   = AppTheme.TextLight,
                AutoSize    = false,
                UseMnemonic = false,
                Dock        = DockStyle.Right,
                Width       = 260,
                TextAlign   = ContentAlignment.MiddleRight
            };
            bar.Controls.Add(_topWhoLabel);
            bar.Controls.Add(version);
            return bar;
        }

        private string FormatTopBarWho() =>
            $"{RoleDisplayName}: {_currentUser.FullName}   ·   System Control" +
            (string.IsNullOrWhiteSpace(_currentUser.RoomNumber) ? "" : $" ({_currentUser.RoomNumber})");

        private void RefreshUserChrome()
        {
            if (_topWhoLabel != null)     _topWhoLabel.Text     = FormatTopBarWho();
            if (_sidebarUserName != null) _sidebarUserName.Text = _currentUser.FullName;
            if (_sidebarUserMeta != null) _sidebarUserMeta.Text = $"{RoleDisplayName} · {_currentUser.StudentId}";
        }

        private Panel AddNavItem(FlowLayoutPanel host, string icon, string label, Action onClick, bool active = false)
        {
            int itemW = Math.Max(180, host.ClientSize.Width > 0
                ? host.ClientSize.Width - host.Padding.Horizontal
                : AppTheme.SidebarWidth - AppTheme.SpaceSM * 2);
            int itemH = Math.Max(42, AppTheme.LineHeight(AppTheme.FontNavActive, 18));

            var item = new Panel
            {
                Size      = new Size(itemW, itemH),
                Margin    = new Padding(0, 0, 0, 3),
                Cursor    = Cursors.Hand,
                BackColor = active ? AppTheme.Primary : Color.Transparent
            };

            var iconLbl = new Label
            {
                Text        = icon,
                Font        = AppTheme.IconFont(12f),
                ForeColor   = active ? Color.White : ColorTranslator.FromHtml("#9DC8BE"),
                AutoSize    = false,
                Size        = new Size(26, itemH),
                Location    = new Point(8, 0),
                TextAlign   = ContentAlignment.MiddleCenter,
                BackColor   = Color.Transparent,
                UseMnemonic = false,
                Cursor      = Cursors.Hand,
                Tag         = "icon"
            };

            var textLbl = new Label
            {
                Text         = label,
                Font         = active ? AppTheme.FontNavActive : AppTheme.FontNav,
                ForeColor    = active ? Color.White : ColorTranslator.FromHtml("#D8EEE9"),
                AutoSize     = false,
                AutoEllipsis = false,
                UseMnemonic  = false,
                Size         = new Size(Math.Max(100, itemW - 42), itemH),
                Location     = new Point(38, 0),
                TextAlign    = ContentAlignment.MiddleLeft,
                BackColor    = Color.Transparent,
                Cursor       = Cursors.Hand,
                Tag          = "text"
            };

            void SyncNavWidth()
            {
                if (host.ClientSize.Width <= 0) return;
                int w = Math.Max(160, host.ClientSize.Width - host.Padding.Horizontal);
                item.Width    = w;
                textLbl.Width = Math.Max(100, w - 42);
            }
            host.Resize += (_, _) => SyncNavWidth();
            item.Resize += (_, _) =>
            {
                iconLbl.Height = item.Height;
                textLbl.Height = item.Height;
                textLbl.Width  = Math.Max(100, item.Width - 42);
            };

            item.Controls.Add(iconLbl);
            item.Controls.Add(textLbl);

            void OnClick(object? s, EventArgs e)
            {
                ActivateNav(item);
                onClick();
            }

            void OnEnter(object? s, EventArgs e)
            {
                if (item != _activeSideBtn)
                    item.BackColor = ColorTranslator.FromHtml("#143933");
            }

            void OnLeave(object? s, EventArgs e)
            {
                if (item != _activeSideBtn)
                    item.BackColor = Color.Transparent;
            }

            item.Click += OnClick;
            iconLbl.Click += OnClick;
            textLbl.Click += OnClick;
            item.MouseEnter += OnEnter;
            iconLbl.MouseEnter += OnEnter;
            textLbl.MouseEnter += OnEnter;
            item.MouseLeave += OnLeave;
            iconLbl.MouseLeave += OnLeave;
            textLbl.MouseLeave += OnLeave;

            host.Controls.Add(item);
            if (active) _activeSideBtn = item;
            return item;
        }

        private void ActivateNav(Panel target)
        {
            if (_activeSideBtn != null)
            {
                _activeSideBtn.BackColor = Color.Transparent;
                foreach (var l in _activeSideBtn.Controls.OfType<Label>())
                {
                    bool isText = l.Tag as string == "text";
                    l.ForeColor = isText ? ColorTranslator.FromHtml("#D8EEE9") : ColorTranslator.FromHtml("#9DC8BE");
                    if (isText) l.Font = AppTheme.FontNav;
                }
            }

            _activeSideBtn = target;
            _activeSideBtn.BackColor = AppTheme.Primary;
            foreach (var l in _activeSideBtn.Controls.OfType<Label>())
            {
                l.ForeColor = Color.White;
                if (l.Tag as string == "text") l.Font = AppTheme.FontNavActive;
            }
        }

        private void Go(Panel nav, Action show) { ActivateNav(nav); show(); }

        private void UpdateNavBadges()
        {
            if (_complaintsNavText == null) return;
            int criticalOpen = _allComplaints.Count(c => c.IsEmergency && IsOpen(c));

            _complaintsNavText.Text = criticalOpen > 0
                ? $"Complaints ({criticalOpen}!)"
                : "All Complaints";

            if (_activeSideBtn != _navComplaints)
            {
                _complaintsNavText.ForeColor = criticalOpen > 0
                    ? ColorTranslator.FromHtml("#FF9B9B")
                    : ColorTranslator.FromHtml("#D8EEE9");
            }
        }

        private void ResetContent()
        {
            if (_activeContentResizeHandler != null)
            {
                _contentArea.Resize -= _activeContentResizeHandler;
                _activeContentResizeHandler = null;
            }
            while (_contentArea.Controls.Count > 0)
            {
                var ctrl = _contentArea.Controls[0];
                _contentArea.Controls.RemoveAt(0);
                ctrl.Dispose();
            }
            _contentArea.AutoScrollPosition = Point.Empty;
        }

        private void AttachContentPage(Panel page, EventHandler layoutPage)
        {
            page.Resize += layoutPage;
            _activeContentResizeHandler = layoutPage;
            _contentArea.Resize += layoutPage;
            _contentArea.Controls.Add(page);
            layoutPage(page, EventArgs.Empty);
        }

        private void CleanupResources()
        {
            if (_resourcesDisposed) return;
            _resourcesDisposed = true;
            try { _server.Stop(); } catch { }
            try { _server.Dispose(); } catch { }
            _boldFont.Dispose();
        }

        private void PerformLogout()
        {
            _isLoggingOut = true;
            CleanupResources();
            LoggedOut?.Invoke(this, EventArgs.Empty);
            Close();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (!_isLoggingOut) CleanupResources();
            base.OnFormClosed(e);
        }

        // =====================================================================
        // SECTION A: SYSTEM OVERVIEW
        // =====================================================================
        private void ShowDashboard()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var ordered       = GetOrderedComplaints();
            int totalUsers    = _allUsers.Count;
            int activeUsers   = _allUsers.Count(u => u.IsActive);
            int inactiveUsers = totalUsers - activeUsers;
            int totalComp     = ordered.Count;
            int openComp      = ordered.Count(IsOpen);
            int emergencies   = ordered.Count(c => c.IsEmergency && IsOpen(c));
            int overdueCount  = ordered.Count(IsOverdue);

            int cntAdmin = _allUsers.Count(u => u.IsActive && u.Role == UserRole.Admin);
            int cntSw    = _allUsers.Count(u => u.IsActive && u.Role == UserRole.SeniorWarden);
            int cntRt    = _allUsers.Count(u => u.IsActive && u.Role == UserRole.ResidentTutor);
            int cntFi    = _allUsers.Count(u => u.IsActive && u.Role == UserRole.FloorIncharge);
            int cntStu   = _allUsers.Count(u => u.IsActive && u.Role == UserRole.Student);

            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };

            var title = AppTheme.TextLabel("Admin Control Center", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel(
                "System-wide governance over user accounts, authority quotas, complaints, network diagnostics, and SQLite storage.",
                AppTheme.FontBody, AppTheme.TextMedium);
            var date  = AppTheme.TextLabel(DateTime.Now.ToString("dddd, dd MMM yyyy"), AppTheme.FontBody, AppTheme.TextMedium);

            var btnUsers = AppTheme.PrimaryButton("Manage Users");
            btnUsers.AutoSize = true;
            btnUsers.Click += (_, _) => Go(_navUsers, ShowUserManagement);

            var btnExport = AppTheme.GhostButton("Export System Report");
            btnExport.AutoSize = true;
            btnExport.Click += (_, _) => ExportSystemReportCsv();

            int statH   = Math.Max(124, AppTheme.FontBodySmall.Height + AppTheme.FontStat.Height + 56);
            var cUsers  = MakeStatCard("Total Users",      AppTheme.IconContact, AppTheme.Secondary, totalUsers.ToString());
            var cActive = MakeStatCard("Active Accounts",  AppTheme.IconCheck,   AppTheme.Success,   activeUsers.ToString());
            var cComp   = MakeStatCard("Total Complaints", AppTheme.IconStack,   AppTheme.Primary,   totalComp.ToString());
            var cOpen   = MakeStatCard("Open Queue",       AppTheme.IconClock,   AppTheme.Pending,   openComp.ToString());
            var cEmerg  = MakeStatCard("Active Emergency", AppTheme.IconBell,    AppTheme.Danger,    emergencies.ToString());
            SurfaceCard[] kpiCards = [cUsers, cActive, cComp, cOpen, cEmerg];

            var metricsStrip = new SurfaceCard { Padding = new Padding(18, 12, 18, 12) };
            var stripLabels = new[]
            {
                ("Authority Quotas", $"SW {cntSw}/{AppSettings.MaxSeniorWardens} · RT {cntRt}/{AppSettings.MaxResidentTutors} · FI {cntFi}/{AppSettings.MaxFloorIncharges}", AppTheme.TextDark),
                ("Students",         $"{cntStu} active", AppTheme.Primary),
                ("SQLite DB",        FormatBytes(_dbStats.DatabaseSizeBytes), AppTheme.TextDark),
                ("Uploads Storage",  $"{_dbStats.UploadsFileCount} files · {FormatBytes(_dbStats.UploadsSizeBytes)}", AppTheme.TextMedium),
                ("TCP Server",       _serverRunning ? $"Online ({AppSettings.TcpPort})" : "Standby / Busy", _serverRunning ? AppTheme.Success : AppTheme.Warning)
            };
            var stripWidgets = stripLabels.Select(item =>
            {
                var p = new Panel { BackColor = Color.Transparent };
                var lblCap = AppTheme.TextLabel(item.Item1, AppTheme.FontCaption, AppTheme.TextLight);
                var lblVal = AppTheme.TextLabel(item.Item2, _boldFont, item.Item3);
                p.Controls.Add(lblCap);
                p.Controls.Add(lblVal);
                p.Resize += (_, _) =>
                {
                    int maxW = Math.Max(40, p.ClientSize.Width);
                    lblCap.MaximumSize = new Size(maxW, 0);
                    lblVal.MaximumSize = new Size(maxW, 0);
                    lblCap.Location = new Point(0, 0);
                    lblVal.Location = new Point(0, lblCap.Bottom + 4);
                };
                return p;
            }).ToArray();
            foreach (var w in stripWidgets) metricsStrip.Controls.Add(w);

            var alertCard = new SurfaceCard
            {
                Accent  = emergencies > 0 ? AppTheme.Danger : (overdueCount > 0 || inactiveUsers > 0 ? AppTheme.Warning : AppTheme.Success),
                Padding = new Padding(18, 14, 18, 14)
            };
            string alertTitleText;
            string alertMetaText;
            string alertActionText;
            Action alertAction;

            if (emergencies > 0)
            {
                var top = ordered.First(c => c.IsEmergency && IsOpen(c));
                alertTitleText  = $"Critical Emergency Active ({emergencies}): {top.ComplaintNumber} — {top.Title}";
                alertMetaText   = $"Location: {FormatLocation(top)}  ·  Student: {top.StudentName}  ·  Assignee: {(string.IsNullOrWhiteSpace(top.AssignedToName) ? "Unassigned" : top.AssignedToName)}";
                alertActionText = "Inspect Complaints →";
                alertAction     = () => Go(_navComplaints, ShowAllComplaints);
            }
            else if (overdueCount > 0)
            {
                alertTitleText  = $"{overdueCount} open complaint(s) have exceeded the {AppSettings.OverdueThresholdHours}-hour SLA";
                alertMetaText   = "Review overdue tickets, reassign authority owners, or escalate urgency inside All Complaints.";
                alertActionText = "Open Complaints →";
                alertAction     = () => Go(_navComplaints, ShowAllComplaints);
            }
            else if (cntSw == 0 || cntRt == 0 || cntFi < AppSettings.MaxFloorIncharges)
            {
                alertTitleText  = "Authority role slots available for provisioning";
                alertMetaText   = $"Current active seats — Admin: {cntAdmin}/{AppSettings.MaxAdmins}, Senior Warden: {cntSw}/{AppSettings.MaxSeniorWardens}, RT: {cntRt}/{AppSettings.MaxResidentTutors}, FI: {cntFi}/{AppSettings.MaxFloorIncharges}.";
                alertActionText = "Provision Users →";
                alertAction     = () => Go(_navUsers, ShowUserManagement);
            }
            else
            {
                alertTitleText  = "All systems healthy — zero active emergencies and all authority slots filled";
                alertMetaText   = $"{totalUsers} registered user(s), {totalComp} complaint(s), and {_auditLogs.Count} admin audit event(s) stored in SQLite.";
                alertActionText = "Run Diagnostics →";
                alertAction     = () => Go(_navNetwork, ShowNetworkAndServer);
            }

            var alertTitle = AppTheme.TextLabel(alertTitleText, AppTheme.FontHeading3, emergencies > 0 ? AppTheme.Danger : AppTheme.TextDark);
            var alertMeta  = AppTheme.TextLabel(alertMetaText, AppTheme.FontBodySmall, AppTheme.TextMedium);
            var alertLink  = MakeLink(alertActionText, emergencies > 0 ? AppTheme.Danger : AppTheme.Primary, alertAction);
            alertCard.Controls.AddRange([alertTitle, alertMeta, alertLink]);

            var roleBars = BuildBarChartCard(
                "Active Users by Role",
                "Current account distribution across authority tiers",
                [
                    MakeBar("Students",        cntStu,   Math.Max(1, activeUsers), AppTheme.Primary),
                    MakeBar("Floor Incharges", cntFi,    Math.Max(1, activeUsers), AppTheme.InProgress),
                    MakeBar("Resident Tutor",  cntRt,    Math.Max(1, activeUsers), AppTheme.Warning),
                    MakeBar("Senior Warden",   cntSw,    Math.Max(1, activeUsers), AppTheme.Secondary),
                    MakeBar("Admin",           cntAdmin, Math.Max(1, activeUsers), AppTheme.Success)
                ]);

            var statusBars = BuildBarChartCard(
                "Complaints by Status",
                "System-wide grievance pipeline",
                [
                    MakeBar("Pending",     ordered.Count(c => c.Status == ComplaintStatus.Pending),    totalComp, AppTheme.Pending),
                    MakeBar("In Progress", ordered.Count(c => c.Status == ComplaintStatus.InProgress), totalComp, AppTheme.InProgress),
                    MakeBar("Resolved",    ordered.Count(c => c.Status == ComplaintStatus.Resolved),   totalComp, AppTheme.Resolved),
                    MakeBar("Rejected",    ordered.Count(c => c.Status == ComplaintStatus.Rejected),   totalComp, AppTheme.Danger)
                ]);

            var logCard  = new SurfaceCard();
            var logTitle = AppTheme.TextLabel("Recent Admin Activity", AppTheme.FontHeading3, AppTheme.TextDark);
            var logSub   = AppTheme.TextLabel("Latest privileged actions logged by Admin accounts (user changes, deletions, maintenance).", AppTheme.FontBodySmall, AppTheme.TextMedium);
            var viewLog  = MakeLink("Full Audit Log →", AppTheme.Primary, () => Go(_navAudit, ShowAuditAndHistory));

            Control logGrid;
            if (_auditLogs.Count == 0)
            {
                logGrid = BuildEmptyState("No admin events yet", "Actions like creating users, resetting passwords, deleting complaints, or backing up the database appear here.");
            }
            else
            {
                var g = CreateBaseGrid();
                g.Columns.Add(new DataGridViewTextBoxColumn { Name = "cTime",   HeaderText = "Timestamp", FillWeight = 16 });
                g.Columns.Add(new DataGridViewTextBoxColumn { Name = "cActor",  HeaderText = "Admin",     FillWeight = 16 });
                g.Columns.Add(new DataGridViewTextBoxColumn { Name = "cAction", HeaderText = "Action",    FillWeight = 18 });
                g.Columns.Add(new DataGridViewTextBoxColumn { Name = "cTarget", HeaderText = "Target",    FillWeight = 18 });
                g.Columns.Add(new DataGridViewTextBoxColumn { Name = "cDetail", HeaderText = "Details",   FillWeight = 32 });
                foreach (var entry in _auditLogs.Take(8))
                {
                    g.Rows.Add(
                        entry.CreatedAt.ToLocalTime().ToString("dd MMM yyyy HH:mm"),
                        entry.ActorName,
                        entry.Action,
                        entry.Target,
                        entry.Details);
                }
                logGrid = g;
            }
            logCard.Controls.AddRange([logTitle, logSub, viewLog, logGrid]);

            page.Controls.AddRange([title, sub, date, btnUsers, btnExport, metricsStrip, alertCard, roleBars, statusBars, logCard]);
            foreach (var c in kpiCards) page.Controls.Add(c);

            void LayoutPage(object? s, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 120) return;

                int rightBtnsW = btnUsers.Width + btnExport.Width + 14;
                int textW      = Math.Max(180, w - rightBtnsW - 24);
                title.MaximumSize = new Size(textW, 0);
                sub.MaximumSize   = new Size(textW, 0);
                title.Location    = new Point(0, 0);
                sub.Location      = new Point(0, title.Bottom + 5);
                date.Location     = new Point(Math.Max(0, w - date.Width), 4);
                btnUsers.Location  = new Point(Math.Max(0, w - btnUsers.Width), Math.Max(sub.Top, sub.Bottom - btnUsers.Height));
                btnExport.Location = new Point(Math.Max(0, btnUsers.Left - btnExport.Width - 10), btnUsers.Top);

                int y   = Math.Max(sub.Bottom, btnUsers.Bottom) + 18;
                int gap = 14;
                int cw  = Math.Max(110, (w - gap * (kpiCards.Length - 1)) / kpiCards.Length);
                for (int i = 0; i < kpiCards.Length; i++)
                    kpiCards[i].SetBounds(i * (cw + gap), y, cw, statH);

                y += statH + 14;
                int[] weights = [30, 13, 13, 24, 20];
                int innerW = Math.Max(300, w - metricsStrip.Padding.Horizontal);
                int maxCellH = 0;
                for (int i = 0; i < stripWidgets.Length; i++)
                {
                    int sw = Math.Max(60, (int)(innerW * weights[i] / 100.0) - 8);
                    var labels = stripWidgets[i].Controls.OfType<Label>().ToList();
                    if (labels.Count < 2) continue;
                    foreach (var l in labels) l.MaximumSize = new Size(sw, 0);
                    int ch = labels[0].GetPreferredSize(new Size(sw, 0)).Height
                           + 4
                           + labels[1].GetPreferredSize(new Size(sw, 0)).Height
                           + 4;
                    if (ch > maxCellH) maxCellH = ch;
                }
                int stripH = Math.Max(78, maxCellH + metricsStrip.Padding.Vertical + 4);
                metricsStrip.SetBounds(0, y, w, stripH);
                var sa = metricsStrip.DisplayRectangle;
                int sx = sa.Left;
                for (int i = 0; i < stripWidgets.Length; i++)
                {
                    int sw = i == stripWidgets.Length - 1
                        ? Math.Max(60, sa.Right - sx)
                        : Math.Max(60, (int)(sa.Width * weights[i] / 100.0));
                    stripWidgets[i].SetBounds(sx, sa.Top, Math.Max(54, sw - 6), sa.Height);
                    sx += sw;
                }

                y += stripH + 14;
                var aa = alertCard.DisplayRectangle;
                alertLink.Location     = new Point(Math.Max(aa.Left, aa.Right - alertLink.Width), aa.Top + 2);
                int atw                = Math.Max(120, alertLink.Left - aa.Left - 14);
                alertTitle.MaximumSize = new Size(atw, 0);
                alertMeta.MaximumSize  = new Size(atw, 0);
                alertTitle.Location    = new Point(aa.Left, aa.Top);
                alertMeta.Location     = new Point(aa.Left, alertTitle.Bottom + 4);
                int ah = alertMeta.Bottom + alertCard.Padding.Bottom + 4;
                alertCard.SetBounds(0, y, w, ah);

                y += ah + 14;
                int halfW  = (w - gap) / 2;
                int chartH = Math.Max(235, 5 * 36 + 86);
                roleBars.SetBounds(0, y, halfW, chartH);
                statusBars.SetBounds(halfW + gap, y, w - halfW - gap, chartH);

                y += chartH + 14;
                int lh = Math.Max(290, _contentArea.ClientSize.Height - y - 8);
                logCard.SetBounds(0, y, w, lh);
                page.Height = logCard.Bottom + 8;

                var la = logCard.DisplayRectangle;
                logTitle.Location  = new Point(la.Left, la.Top);
                viewLog.Location   = new Point(Math.Max(la.Left, la.Right - viewLog.Width), la.Top + 2);
                logSub.MaximumSize = new Size(Math.Max(100, viewLog.Left - la.Left - 12), 0);
                logSub.Location    = new Point(la.Left, logTitle.Bottom + 4);
                int gt = logSub.Bottom + 12;
                logGrid.SetBounds(la.Left, gt, la.Width, Math.Max(100, la.Bottom - gt));
            }

            AttachContentPage(page, LayoutPage);
        }

        // =====================================================================
        // SECTION B: USER MANAGEMENT (FULL LIFECYCLE ACROSS ALL ROLES)
        // =====================================================================
        private void ShowUserManagement()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };

            var title = AppTheme.TextLabel("User & Account Management", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel("Provision new accounts, edit user details, reset passwords, and control account activation across all roles.", AppTheme.FontBody, AppTheme.TextMedium);

            var btnCreate = MakeCompactButton(AppTheme.PrimaryButton("+ Create User"), 40, 125);
            var btnExport = MakeCompactButton(AppTheme.GhostButton("Export Users CSV"), 40, 145);

            var filterCard = new SurfaceCard { Padding = new Padding(16, 12, 16, 12) };
            var txtSearch  = new TextBox
            {
                Font            = AppTheme.FontBody,
                BackColor       = AppTheme.Background,
                ForeColor       = AppTheme.TextDark,
                BorderStyle     = BorderStyle.FixedSingle,
                PlaceholderText = "Search name, ID, email, or room/floor…"
            };
            var cmbRole   = MakeFilterCombo(["All Roles", "Admin", "Senior Warden", "Resident Tutor", "Floor Incharge", "Student"], 160);
            var cmbStatus = MakeFilterCombo(["All Status", "Active Only", "Inactive Only"], 135);
            var lblCount  = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.TextLight);
            filterCard.Controls.AddRange([txtSearch, cmbRole, cmbStatus, lblCount]);

            var gridCard = new SurfaceCard();
            var grid     = CreateBaseGrid();
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colDbId",   HeaderText = "#",           FillWeight = 5  });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colName",   HeaderText = "Full Name",   FillWeight = 19 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colRole",   HeaderText = "Role",        FillWeight = 13 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colCode",   HeaderText = "ID / Reg",    FillWeight = 12 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colEmail",  HeaderText = "Email",       FillWeight = 22 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colRoom",   HeaderText = "Floor / Room", FillWeight = 11 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStatus", HeaderText = "Status",      FillWeight = 8  });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colJoined", HeaderText = "Created",     FillWeight = 10 });

            grid.CellFormatting += (_, e) =>
            {
                if (e.RowIndex < 0 || e.CellStyle is null) return;
                if (e.ColumnIndex == 6 && e.Value is string st)
                {
                    e.CellStyle.Font      = _boldFont;
                    e.CellStyle.ForeColor = st == "Active" ? AppTheme.Success : AppTheme.Danger;
                }
                if (e.ColumnIndex == 2 && e.Value is string rl && rl == "Admin")
                {
                    e.CellStyle.Font      = _boldFont;
                    e.CellStyle.ForeColor = AppTheme.Primary;
                }
            };
            gridCard.Controls.Add(grid);

            var actionCard = new SurfaceCard { Padding = new Padding(20, 14, 20, 14) };
            var lblSel     = AppTheme.TextLabel("Select a user account above to edit, reset password, or change activation status.", AppTheme.FontHeading3, AppTheme.TextDark);
            var lblMeta    = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.TextMedium);

            var btnEdit     = MakeCompactButton(AppTheme.PrimaryButton("Edit User"), 38, 110);
            btnEdit.Enabled = false;
            var btnResetPwd = MakeCompactButton(AppTheme.GhostButton("Reset Password"), 38, 145);
            btnResetPwd.Enabled = false;
            var btnToggle   = MakeCompactButton(AppTheme.GhostButton("Deactivate"), 38, 125);
            btnToggle.Enabled = false;
            var btnViewComp = MakeCompactButton(AppTheme.GhostButton("View Complaints"), 38, 148);
            btnViewComp.Enabled = false;

            actionCard.Controls.AddRange([lblSel, lblMeta, btnEdit, btnResetPwd, btnToggle, btnViewComp]);

            List<User> currentFiltered = [];
            User? selectedUser = null;

            void BindUser(User? u)
            {
                selectedUser = u;
                if (u is null)
                {
                    lblSel.Text = "Select a user account above to edit, reset password, or change activation status.";
                    lblMeta.Text = "";
                    btnEdit.Enabled = btnResetPwd.Enabled = btnToggle.Enabled = btnViewComp.Enabled = false;
                    return;
                }

                string selfTag = u.Id == _currentUser.Id ? "  [Current Session]" : "";
                lblSel.Text  = $"{u.FullName} — {FormatRole(u.Role)} ({u.StudentId}){selfTag}";
                lblMeta.Text = $"Email: {u.Email}  ·  Location: {u.HostelName} / {u.RoomNumber}  ·  Status: {(u.IsActive ? "Active" : "Inactive")}  ·  Joined: {u.CreatedAt.ToLocalTime():dd MMM yyyy}";

                btnEdit.Enabled     = true;
                btnResetPwd.Enabled = true;
                btnViewComp.Enabled = true;
                btnToggle.Enabled   = u.Id != _currentUser.Id;
                btnToggle.Text      = u.IsActive ? "Deactivate" : "Reactivate";
                btnToggle.ForeColor = u.IsActive ? AppTheme.Danger : AppTheme.Success;
                btnToggle.FlatAppearance.BorderColor = u.IsActive ? AppTheme.Danger : AppTheme.Success;
            }

            void ApplyFilter()
            {
                string q   = txtSearch.Text.Trim().ToLowerInvariant();
                string rlF = cmbRole.SelectedItem?.ToString() ?? "All Roles";
                string stF = cmbStatus.SelectedItem?.ToString() ?? "All Status";

                IEnumerable<User> query = _allUsers;
                if (!string.IsNullOrEmpty(q))
                {
                    query = query.Where(u =>
                        u.FullName.ToLowerInvariant().Contains(q) ||
                        u.StudentId.ToLowerInvariant().Contains(q) ||
                        u.Email.ToLowerInvariant().Contains(q) ||
                        u.RoomNumber.ToLowerInvariant().Contains(q));
                }
                if (rlF != "All Roles")
                    query = query.Where(u => FormatRole(u.Role) == rlF);
                if (stF == "Active Only") query = query.Where(u => u.IsActive);
                else if (stF == "Inactive Only") query = query.Where(u => !u.IsActive);

                currentFiltered = query.ToList();
                grid.Rows.Clear();
                foreach (var u in currentFiltered)
                {
                    grid.Rows.Add(
                        u.Id,
                        u.FullName,
                        FormatRole(u.Role),
                        u.StudentId,
                        u.Email,
                        u.RoomNumber,
                        u.IsActive ? "Active" : "Inactive",
                        u.CreatedAt.ToLocalTime().ToString("dd MMM yyyy"));
                }
                lblCount.Text = $"{currentFiltered.Count} of {_allUsers.Count} account(s)";
                if (lblCount.Parent is Panel fp)
                    lblCount.Location = new Point(Math.Max(cmbStatus.Right + 10, fp.DisplayRectangle.Right - lblCount.Width), lblCount.Top);

                int? keepId = selectedUser?.Id;
                BindUser(keepId.HasValue ? currentFiltered.FirstOrDefault(u => u.Id == keepId.Value) : null);
            }

            grid.SelectionChanged += (_, _) =>
            {
                if (grid.SelectedRows.Count == 0) { BindUser(null); return; }
                if (int.TryParse(grid.SelectedRows[0].Cells[0].Value?.ToString(), out int uid))
                    BindUser(_allUsers.FirstOrDefault(u => u.Id == uid));
            };

            btnCreate.Click += (_, _) =>
            {
                if (ShowCreateUserDialog())
                {
                    ReloadData();
                    ApplyFilter();
                }
            };

            btnEdit.Click += (_, _) =>
            {
                if (selectedUser is null) return;
                if (ShowEditUserDialog(selectedUser))
                {
                    ReloadData();
                    if (selectedUser.Id == _currentUser.Id)
                    {
                        var fresh = _db.GetUserById(_currentUser.Id);
                        if (fresh != null)
                        {
                            _currentUser.FullName   = fresh.FullName;
                            _currentUser.Email      = fresh.Email;
                            _currentUser.RoomNumber = fresh.RoomNumber;
                            RefreshUserChrome();
                        }
                    }
                    ApplyFilter();
                }
            };

            btnResetPwd.Click += (_, _) =>
            {
                if (selectedUser is null) return;
                if (ShowResetPasswordDialog(selectedUser))
                {
                    if (selectedUser.Id == _currentUser.Id)
                    {
                        var fresh = _db.GetUserById(_currentUser.Id);
                        if (fresh != null) _currentUser.PasswordHash = fresh.PasswordHash;
                    }
                    ReloadData();
                }
            };

            btnToggle.Click += (_, _) =>
            {
                if (selectedUser is null) return;
                if (selectedUser.Id == _currentUser.Id)
                {
                    MessageBox.Show("You cannot deactivate your own active Admin session.", "Blocked", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                bool targetActive = !selectedUser.IsActive;
                string verb = targetActive ? "reactivate" : "deactivate";
                if (MessageBox.Show(
                    $"Are you sure you want to {verb} {selectedUser.FullName} ({FormatRole(selectedUser.Role)})?",
                    "Confirm Status Change",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) != DialogResult.Yes)
                    return;

                try
                {
                    _db.SetUserActiveStatus(selectedUser.Id, targetActive);
                    LogAction(
                        targetActive ? "USER_REACTIVATED" : "USER_DEACTIVATED",
                        $"{selectedUser.StudentId} ({selectedUser.FullName})",
                        $"Role: {FormatRole(selectedUser.Role)}, New Status: {(targetActive ? "Active" : "Inactive")}");
                    ReloadData();
                    ApplyFilter();
                    MessageBox.Show($"Account for {selectedUser.FullName} is now {(targetActive ? "Active" : "Inactive")}.",
                        "Account Updated", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "Action Blocked", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };

            btnViewComp.Click += (_, _) =>
            {
                if (selectedUser is null) return;
                _pendingSearchFilter = selectedUser.FullName;
                Go(_navComplaints, ShowAllComplaints);
            };

            btnExport.Click += (_, _) => ExportUsersCsv(currentFiltered);

            txtSearch.TextChanged          += (_, _) => ApplyFilter();
            cmbRole.SelectedIndexChanged   += (_, _) => ApplyFilter();
            cmbStatus.SelectedIndexChanged += (_, _) => ApplyFilter();

            page.Controls.AddRange([title, sub, btnCreate, btnExport, filterCard, gridCard, actionCard]);

            void LayoutPage(object? s, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 120) return;

                title.Location     = new Point(0, 0);
                sub.MaximumSize    = new Size(Math.Max(180, w - 310), 0);
                sub.Location       = new Point(0, title.Bottom + 4);
                btnCreate.Location = new Point(Math.Max(0, w - btnCreate.Width), 6);
                btnExport.Location = new Point(Math.Max(0, btnCreate.Left - btnExport.Width - 10), 6);

                int y = Math.Max(sub.Bottom, btnCreate.Bottom) + 14;
                int inputH = Math.Max(30, txtSearch.PreferredHeight);
                int rowH   = Math.Max(inputH, cmbRole.Height);
                int filterH = rowH + filterCard.Padding.Vertical + 4;
                filterCard.SetBounds(0, y, w, filterH);
                var fa = filterCard.DisplayRectangle;
                int reservedCountW = Math.Max(140, lblCount.PreferredSize.Width + 16);
                int searchW = Math.Clamp(fa.Width - cmbRole.Width - cmbStatus.Width - reservedCountW - 28, 160, 380);
                int ry = fa.Top + (fa.Height - inputH) / 2;
                int cy = fa.Top + (fa.Height - cmbRole.Height) / 2;
                txtSearch.SetBounds(fa.Left, ry, searchW, inputH);
                cmbRole.Location   = new Point(txtSearch.Right + 10, cy);
                cmbStatus.Location = new Point(cmbRole.Right + 8, cy);
                lblCount.Location  = new Point(Math.Max(cmbStatus.Right + 10, fa.Right - lblCount.Width), fa.Top + (fa.Height - lblCount.Height) / 2);

                y += filterCard.Height + 12;
                int actInnerW = Math.Max(200, w - actionCard.Padding.Horizontal);
                lblSel.MaximumSize  = new Size(actInnerW, 0);
                lblMeta.MaximumSize = new Size(actInnerW, 0);
                int estActH = actionCard.Padding.Top
                            + Math.Max(lblSel.PreferredHeight, AppTheme.FontHeading3.Height + 4) + 4
                            + Math.Max(lblMeta.PreferredHeight, AppTheme.FontBodySmall.Height + 4) + 14
                            + btnEdit.Height
                            + actionCard.Padding.Bottom + 6;
                int actH  = Math.Max(136, estActH);
                int gridH = Math.Max(220, _contentArea.ClientSize.Height - y - actH - 22);
                gridCard.SetBounds(0, y, w, gridH);
                var ga = gridCard.DisplayRectangle;
                grid.SetBounds(ga.Left, ga.Top, ga.Width, Math.Max(80, ga.Height));

                y += gridH + 12;
                actionCard.SetBounds(0, y, w, actH);
                var aa = actionCard.DisplayRectangle;
                lblSel.MaximumSize  = new Size(aa.Width, 0);
                lblMeta.MaximumSize = new Size(aa.Width, 0);
                lblSel.Location     = new Point(aa.Left, aa.Top);
                lblMeta.Location    = new Point(aa.Left, lblSel.Bottom + 4);
                int bx = aa.Left;
                int by = lblMeta.Bottom + 12;
                Button[] actBtns = [btnEdit, btnResetPwd, btnToggle, btnViewComp];
                foreach (var b in actBtns)
                {
                    if (bx > aa.Left && bx + b.Width > aa.Right)
                    {
                        bx = aa.Left;
                        by += b.Height + 8;
                    }
                    b.Location = new Point(bx, by);
                    bx += b.Width + 10;
                }
                int finalActH = by + btnEdit.Height + actionCard.Padding.Bottom + 2;
                if (actionCard.Height != finalActH) actionCard.Height = finalActH;

                page.Height = actionCard.Bottom + 8;
            }

            AttachContentPage(page, LayoutPage);
            ApplyFilter();
        }

        private bool ShowCreateUserDialog()
        {
            using var dlg = new Form
            {
                Text            = "Create User Account",
                Size            = new Size(500, 620),
                MinimumSize     = new Size(460, 560),
                StartPosition   = FormStartPosition.CenterParent,
                BackColor       = AppTheme.Background,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox     = false,
                MinimizeBox     = false,
                ShowIcon        = false
            };

            var panel = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(24) };
            int y = 0;

            Label AddCap(string t)
            {
                var l = AppTheme.FieldLabel(t);
                l.Location = new Point(24, y);
                y += 22;
                panel.Controls.Add(l);
                return l;
            }
            TextBox AddBox(string ph, bool pwd = false)
            {
                var tb = new TextBox
                {
                    Location = new Point(24, y),
                    Width = 432,
                    Height = 30,
                    Font = AppTheme.FontBody,
                    BackColor = AppTheme.Surface,
                    BorderStyle = BorderStyle.FixedSingle,
                    PlaceholderText = ph,
                    UseSystemPasswordChar = pwd
                };
                y += 40;
                panel.Controls.Add(tb);
                return tb;
            }

            AddCap("Role *");
            var cmbRole = MakeFilterCombo(["Student", "Floor Incharge", "Resident Tutor", "Senior Warden", "Admin"], 432);
            cmbRole.Location = new Point(24, y);
            y += 40;
            panel.Controls.Add(cmbRole);

            AddCap("Full Name *");
            var txtName = AddBox("e.g. Ayesha Khan");

            var lblId = AddCap("Student / Staff ID *");
            var txtId = AddBox("e.g. 2024-CS-042");

            AddCap($"Institution Email * (ending in {AppSettings.InstitutionEmailDomain})");
            var txtEmail = AddBox($"user{AppSettings.InstitutionEmailDomain}");

            var lblRoom = AddCap("Room / Floor / Office *");
            var txtRoom = AddBox("e.g. 204");
            var cmbFloor = MakeFilterCombo(AppSettings.Floors, 432);
            cmbFloor.Location = txtRoom.Location;
            cmbFloor.Visible = false;
            panel.Controls.Add(cmbFloor);

            AddCap("Password * (min 8 chars)");
            var txtPwd = AddBox("Enter password", pwd: true);

            AddCap("Confirm Password *");
            var txtCfm = AddBox("Re-enter password", pwd: true);

            var lblErr = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.Danger);
            lblErr.Location = new Point(24, y);
            lblErr.MaximumSize = new Size(432, 0);
            y += 38;
            panel.Controls.Add(lblErr);

            var btnSave = MakeCompactButton(AppTheme.PrimaryButton("Create Account"), 40, 170);
            btnSave.Location = new Point(24, y);
            var btnCancel = MakeCompactButton(AppTheme.GhostButton("Cancel"), 40, 110);
            btnCancel.Location = new Point(btnSave.Right + 12, y);
            btnCancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
            panel.Controls.Add(btnSave);
            panel.Controls.Add(btnCancel);
            dlg.ClientSize = new Size(496, Math.Max(dlg.ClientSize.Height, y + btnSave.Height + 30));

            cmbRole.SelectedIndexChanged += (_, _) =>
            {
                bool isFi = cmbRole.SelectedIndex == 1;
                txtRoom.Visible = !isFi;
                cmbFloor.Visible = isFi;
                lblId.Text = cmbRole.SelectedIndex switch
                {
                    1 => "Staff / Incharge ID *",
                    2 => "Staff / RT ID *",
                    3 => "Staff / Warden ID *",
                    4 => "Admin ID *",
                    _ => "Student ID *"
                };
                lblRoom.Text = isFi ? "Assigned Floor *" : (cmbRole.SelectedIndex == 0 ? "Room Number *" : "Office / Quarter *");
            };

            bool created = false;
            btnSave.Click += (_, _) =>
            {
                lblErr.Text = "";
                var role = (UserRole)cmbRole.SelectedIndex;
                string name  = txtName.Text.Trim();
                string sid   = txtId.Text.Trim();
                string email = txtEmail.Text.Trim().ToLowerInvariant();
                string room  = role == UserRole.FloorIncharge ? (cmbFloor.SelectedItem?.ToString() ?? "Floor 1") : txtRoom.Text.Trim();
                string pwd   = txtPwd.Text;

                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(sid) ||
                    string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(room) || string.IsNullOrWhiteSpace(pwd))
                {
                    lblErr.Text = "Please fill in all required fields.";
                    return;
                }
                if (!email.EndsWith(AppSettings.InstitutionEmailDomain, StringComparison.OrdinalIgnoreCase))
                {
                    lblErr.Text = $"Email must end with {AppSettings.InstitutionEmailDomain}.";
                    return;
                }
                if (role == UserRole.Student)
                {
                    string localPart = email[..^AppSettings.InstitutionEmailDomain.Length];
                    if (!Regex.IsMatch(localPart, @"^(\d{4})([a-z0-9._-]+)$"))
                    {
                        lblErr.Text = "Student email must start with 4-digit year (e.g. 2024cs042@uet.edu.pk).";
                        return;
                    }
                }
                if (pwd.Length < 8)
                {
                    lblErr.Text = "Password must be at least 8 characters.";
                    return;
                }
                if (pwd != txtCfm.Text)
                {
                    lblErr.Text = "Passwords do not match.";
                    return;
                }
                if (_db.EmailExists(email))
                {
                    lblErr.Text = "This email address is already registered.";
                    return;
                }
                if (_db.StudentIdExists(sid))
                {
                    lblErr.Text = "This Student/Staff ID is already registered.";
                    return;
                }
                if (role == UserRole.FloorIncharge && _db.FloorHasActiveIncharge(room))
                {
                    lblErr.Text = $"{room} already has an active Floor Incharge.";
                    return;
                }

                try
                {
                    var u = new User
                    {
                        FullName     = name,
                        StudentId    = sid,
                        Email        = email,
                        PasswordHash = SecureHasher.Hash(pwd),
                        HostelName   = AppSettings.HostelName,
                        RoomNumber   = room,
                        Role         = role,
                        IsActive     = true
                    };
                    _db.CreateUser(u);
                    LogAction("USER_CREATED", $"{sid} ({name})", $"Role: {FormatRole(role)}, Email: {email}, Room/Floor: {room}");
                    created = true;
                    dlg.DialogResult = DialogResult.OK;
                }
                catch (Exception ex)
                {
                    lblErr.Text = ex.Message;
                }
            };

            dlg.Controls.Add(panel);
            dlg.ShowDialog(this);
            return created;
        }

        private bool ShowEditUserDialog(User user)
        {
            using var dlg = new Form
            {
                Text            = $"Edit User — {user.StudentId}",
                Size            = new Size(490, 440),
                StartPosition   = FormStartPosition.CenterParent,
                BackColor       = AppTheme.Background,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox     = false,
                MinimizeBox     = false,
                ShowIcon        = false
            };

            var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24) };
            int y = 0;

            var info = AppTheme.TextLabel($"Role: {FormatRole(user.Role)}   ·   ID: {user.StudentId}   ·   Hostel: {user.HostelName}", AppTheme.FontBodySmall, AppTheme.TextMedium);
            info.Location = new Point(24, y);
            y += 28;
            panel.Controls.Add(info);

            Label AddCap(string t)
            {
                var l = AppTheme.FieldLabel(t);
                l.Location = new Point(24, y);
                y += 22;
                panel.Controls.Add(l);
                return l;
            }
            TextBox AddBox(string val)
            {
                var tb = new TextBox
                {
                    Location = new Point(24, y),
                    Width = 424,
                    Height = 30,
                    Font = AppTheme.FontBody,
                    BackColor = AppTheme.Surface,
                    BorderStyle = BorderStyle.FixedSingle,
                    Text = val
                };
                y += 42;
                panel.Controls.Add(tb);
                return tb;
            }

            AddCap("Full Name *");
            var txtName = AddBox(user.FullName);

            AddCap("Email *");
            var txtEmail = AddBox(user.Email);

            bool isFi = user.Role == UserRole.FloorIncharge;
            AddCap(isFi ? "Assigned Floor *" : "Room / Office *");
            TextBox? txtRoom = null;
            ComboBox? cmbFloor = null;
            if (isFi)
            {
                cmbFloor = MakeFilterCombo(AppSettings.Floors, 424);
                cmbFloor.Location = new Point(24, y);
                int idx = Array.FindIndex(AppSettings.Floors, f => f.Equals(user.RoomNumber, StringComparison.OrdinalIgnoreCase));
                cmbFloor.SelectedIndex = idx >= 0 ? idx : 0;
                y += 42;
                panel.Controls.Add(cmbFloor);
            }
            else
            {
                txtRoom = AddBox(user.RoomNumber);
            }

            var lblErr = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.Danger);
            lblErr.Location = new Point(24, y);
            lblErr.MaximumSize = new Size(424, 0);
            y += 38;
            panel.Controls.Add(lblErr);

            var btnSave = MakeCompactButton(AppTheme.PrimaryButton("Save Changes"), 40, 160);
            btnSave.Location = new Point(24, y);
            var btnCancel = MakeCompactButton(AppTheme.GhostButton("Cancel"), 40, 110);
            btnCancel.Location = new Point(btnSave.Right + 12, y);
            btnCancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
            panel.Controls.Add(btnSave);
            panel.Controls.Add(btnCancel);
            dlg.ClientSize = new Size(480, Math.Max(dlg.ClientSize.Height, y + btnSave.Height + 30));

            bool updated = false;
            btnSave.Click += (_, _) =>
            {
                lblErr.Text = "";
                string newName  = txtName.Text.Trim();
                string newEmail = txtEmail.Text.Trim().ToLowerInvariant();
                string newRoom  = isFi ? (cmbFloor!.SelectedItem?.ToString() ?? user.RoomNumber) : txtRoom!.Text.Trim();

                if (string.IsNullOrWhiteSpace(newName) || string.IsNullOrWhiteSpace(newEmail) || string.IsNullOrWhiteSpace(newRoom))
                {
                    lblErr.Text = "All fields are required.";
                    return;
                }
                if (!newEmail.EndsWith(AppSettings.InstitutionEmailDomain, StringComparison.OrdinalIgnoreCase))
                {
                    lblErr.Text = $"Email must end with {AppSettings.InstitutionEmailDomain}.";
                    return;
                }

                try
                {
                    _db.AdminUpdateUser(user.Id, newName, newEmail, newRoom);
                    LogAction("USER_UPDATED", $"{user.StudentId} ({newName})", $"Updated email={newEmail}, location={newRoom}");
                    updated = true;
                    dlg.DialogResult = DialogResult.OK;
                }
                catch (Exception ex)
                {
                    lblErr.Text = ex.Message;
                }
            };

            dlg.Controls.Add(panel);
            dlg.ShowDialog(this);
            return updated;
        }

        private bool ShowResetPasswordDialog(User user)
        {
            using var dlg = new Form
            {
                Text            = $"Reset Password — {user.FullName}",
                Size            = new Size(460, 320),
                StartPosition   = FormStartPosition.CenterParent,
                BackColor       = AppTheme.Background,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox     = false,
                MinimizeBox     = false,
                ShowIcon        = false
            };

            var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24) };
            var lblHint = AppTheme.TextLabel($"Set a new PBKDF2-hashed password for {user.Email}", AppTheme.FontBodySmall, AppTheme.TextMedium);
            lblHint.Location = new Point(24, 16);
            lblHint.MaximumSize = new Size(400, 0);

            var l1 = AppTheme.FieldLabel("New Password (min 8 chars)");
            l1.Location = new Point(24, 54);
            var t1 = new TextBox { Location = new Point(24, 76), Width = 394, Font = AppTheme.FontBody, UseSystemPasswordChar = true, BorderStyle = BorderStyle.FixedSingle };

            var l2 = AppTheme.FieldLabel("Confirm New Password");
            l2.Location = new Point(24, 114);
            var t2 = new TextBox { Location = new Point(24, 136), Width = 394, Font = AppTheme.FontBody, UseSystemPasswordChar = true, BorderStyle = BorderStyle.FixedSingle };

            var lblErr = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.Danger);
            lblErr.Location = new Point(24, 174);

            var btnSave = MakeCompactButton(AppTheme.PrimaryButton("Reset Password"), 40, 165);
            btnSave.Location = new Point(24, 206);
            var btnCancel = MakeCompactButton(AppTheme.GhostButton("Cancel"), 40, 110);
            btnCancel.Location = new Point(btnSave.Right + 12, 206);
            btnCancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
            dlg.ClientSize = new Size(452, Math.Max(dlg.ClientSize.Height, btnSave.Bottom + 30));

            bool reset = false;
            btnSave.Click += (_, _) =>
            {
                lblErr.Text = "";
                if (t1.Text.Length < 8) { lblErr.Text = "Password must be at least 8 characters."; return; }
                if (t1.Text != t2.Text) { lblErr.Text = "Passwords do not match."; return; }

                string hash = SecureHasher.Hash(t1.Text);
                _db.AdminUpdateUser(user.Id, user.FullName, user.Email, user.RoomNumber, hash);
                LogAction("PASSWORD_RESET", $"{user.StudentId} ({user.FullName})", $"Password reset for {FormatRole(user.Role)} account.");
                MessageBox.Show($"Password updated for {user.FullName}.", "Password Reset", MessageBoxButtons.OK, MessageBoxIcon.Information);
                reset = true;
                dlg.DialogResult = DialogResult.OK;
            };

            panel.Controls.AddRange([lblHint, l1, t1, l2, t2, lblErr, btnSave, btnCancel]);
            dlg.Controls.Add(panel);
            dlg.ShowDialog(this);
            return reset;
        }

        // =====================================================================
        // SECTION C: ALL COMPLAINTS (SYSTEM-WIDE CONTROL + ADMIN DELETE)
        // =====================================================================
        private void ShowAllComplaints()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };

            var title = AppTheme.TextLabel("All System Complaints", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel("Trie-powered search, authority delegation, urgency escalation, status remarks, and privileged complaint removal.", AppTheme.FontBody, AppTheme.TextMedium);

            var btnExport  = MakeCompactButton(AppTheme.GhostButton("Export CSV"), 40, 115);
            var btnRefresh = MakeCompactButton(AppTheme.PrimaryButton("Refresh"), 40, 98);

            var filterCard = new SurfaceCard { Padding = new Padding(16, 12, 16, 12) };
            var txtSearch  = new TextBox
            {
                Font            = AppTheme.FontBody,
                BackColor       = AppTheme.Background,
                ForeColor       = AppTheme.TextDark,
                BorderStyle     = BorderStyle.FixedSingle,
                PlaceholderText = "Search title, category, #ID, student, room…"
            };
            var lstSuggest = new ListBox
            {
                Font        = AppTheme.FontBodySmall,
                BackColor   = AppTheme.Surface,
                ForeColor   = AppTheme.TextDark,
                BorderStyle = BorderStyle.FixedSingle,
                Visible     = false,
                Height      = 120
            };

            var cmbStatus = MakeFilterCombo(["All Status", "Pending", "In Progress", "Resolved", "Rejected"], 120);
            var cmbFloor  = MakeFilterCombo(["All Floors", .. AppSettings.Floors], 112);
            var cmbUrg    = MakeFilterCombo(["All Urgency", "Low", "Medium", "High", "Critical"], 118);

            var assigneeOptions = new List<string> { "All Assignees", "Unassigned" };
            assigneeOptions.AddRange(_authorities.Select(s => s.FullName).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n));
            var cmbAssignee = MakeFilterCombo([.. assigneeOptions], 155);
            var cmbSort     = MakeFilterCombo(["Sort: Priority (Heap)", "Sort: Newest", "Sort: Oldest", "Sort: Supporters"], 158);
            var lblCount    = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.TextLight);

            if (!string.IsNullOrWhiteSpace(_pendingSearchFilter))
            {
                txtSearch.Text = _pendingSearchFilter;
                _pendingSearchFilter = null;
            }

            filterCard.Controls.AddRange([txtSearch, cmbStatus, cmbFloor, cmbUrg, cmbAssignee, cmbSort, lblCount]);

            var gridCard = new SurfaceCard();
            var grid     = BuildComplaintsGrid([], null, highlightEmergency: true);
            gridCard.Controls.Add(grid);

            List<Complaint> currentFiltered = [];
            ComplaintActionBundle actionBundle = null!;

            void ApplyFilters()
            {
                string q       = txtSearch.Text.Trim().ToLowerInvariant();
                string statusF = cmbStatus.SelectedItem?.ToString() ?? "All Status";
                string floorF  = cmbFloor.SelectedItem?.ToString() ?? "All Floors";
                string urgF    = cmbUrg.SelectedItem?.ToString() ?? "All Urgency";
                string assignF = cmbAssignee.SelectedItem?.ToString() ?? "All Assignees";
                int    sortIdx = cmbSort.SelectedIndex;

                IEnumerable<Complaint> query = sortIdx switch
                {
                    1 => _allComplaints.OrderByDescending(c => c.CreatedAt),
                    2 => _allComplaints.OrderBy(c => c.CreatedAt),
                    3 => _allComplaints.OrderByDescending(c => c.DuplicateCount).ThenByDescending(c => c.Priority),
                    _ => GetOrderedComplaints()
                };

                if (!string.IsNullOrEmpty(q))
                {
                    query = query.Where(c =>
                        c.ComplaintNumber.ToLowerInvariant().Contains(q) ||
                        c.Title.ToLowerInvariant().Contains(q) ||
                        c.Category.ToLowerInvariant().Contains(q) ||
                        c.StudentName.ToLowerInvariant().Contains(q) ||
                        c.RoomNumber.ToLowerInvariant().Contains(q) ||
                        c.FloorName.ToLowerInvariant().Contains(q) ||
                        c.Description.ToLowerInvariant().Contains(q));
                }

                if (statusF != "All Status")
                    query = query.Where(c => AppTheme.StatusLabel(c.Status) == statusF);
                if (floorF != "All Floors")
                    query = query.Where(c => ResolveFloorBucket(c).Equals(floorF, StringComparison.OrdinalIgnoreCase));
                if (urgF != "All Urgency")
                    query = query.Where(c => c.Urgency.ToString().Equals(urgF, StringComparison.OrdinalIgnoreCase));
                if (assignF == "Unassigned")
                    query = query.Where(c => c.AssignedToId is null);
                else if (assignF != "All Assignees")
                    query = query.Where(c => c.AssignedToName.Equals(assignF, StringComparison.OrdinalIgnoreCase));

                currentFiltered = query.ToList();
                PopulateComplaintsGrid(grid, currentFiltered, null);
                lblCount.Text = $"{currentFiltered.Count} of {_allComplaints.Count} shown";

                string? keepId = actionBundle?.SelectedComplaint?.ComplaintNumber;
                actionBundle?.Bind(keepId is null ? null : currentFiltered.FirstOrDefault(c => c.ComplaintNumber == keepId));
            }

            actionBundle = CreateAdminActionCard(() =>
            {
                ReloadData();
                UpdateNavBadges();
                ApplyFilters();
            });

            grid.SelectionChanged += (_, _) =>
            {
                if (grid.SelectedRows.Count == 0) { actionBundle.Bind(null); return; }
                string num = grid.SelectedRows[0].Cells[0].Value?.ToString() ?? "";
                actionBundle.Bind(_allComplaints.FirstOrDefault(c => c.ComplaintNumber == num));
            };

            txtSearch.TextChanged += (_, _) =>
            {
                string term = txtSearch.Text.Trim();
                if (term.Length >= 1)
                {
                    var suggestions = _engine.Suggest(term, 6);
                    lstSuggest.Items.Clear();
                    if (suggestions.Count > 0)
                    {
                        foreach (var s in suggestions) lstSuggest.Items.Add(s);
                        lstSuggest.Visible = true;
                        lstSuggest.BringToFront();
                    }
                    else lstSuggest.Visible = false;
                }
                else lstSuggest.Visible = false;
                ApplyFilters();
            };

            txtSearch.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) lstSuggest.Visible = false; };
            lstSuggest.Click += (_, _) =>
            {
                if (lstSuggest.SelectedItem is string val)
                {
                    txtSearch.Text = val;
                    txtSearch.SelectionStart = val.Length;
                    lstSuggest.Visible = false;
                }
            };

            cmbStatus.SelectedIndexChanged   += (_, _) => ApplyFilters();
            cmbFloor.SelectedIndexChanged    += (_, _) => ApplyFilters();
            cmbUrg.SelectedIndexChanged      += (_, _) => ApplyFilters();
            cmbAssignee.SelectedIndexChanged += (_, _) => ApplyFilters();
            cmbSort.SelectedIndexChanged     += (_, _) => ApplyFilters();

            btnRefresh.Click += (_, _) =>
            {
                ReloadData();
                UpdateNavBadges();
                actionBundle.RefreshAssignees();
                ApplyFilters();
            };
            btnExport.Click += (_, _) => ExportComplaintsCsv(currentFiltered, "admin_complaints_export.csv");

            page.Controls.AddRange([title, sub, btnExport, btnRefresh, filterCard, gridCard, actionBundle.Card, lstSuggest]);

            void LayoutPage(object? s, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 120) return;

                title.Location      = new Point(0, 0);
                sub.MaximumSize     = new Size(Math.Max(180, w - 240), 0);
                sub.Location        = new Point(0, title.Bottom + 4);
                btnRefresh.Location = new Point(Math.Max(0, w - btnRefresh.Width), 6);
                btnExport.Location  = new Point(Math.Max(0, btnRefresh.Left - btnExport.Width - 10), 6);

                int y = Math.Max(sub.Bottom, btnRefresh.Bottom) + 14;
                int inputH = Math.Max(30, txtSearch.PreferredHeight);
                var fa0 = filterCard.Padding;
                int innerW = Math.Max(200, w - fa0.Horizontal);
                txtSearch.SetBounds(fa0.Left, fa0.Top, Math.Min(380, Math.Max(180, innerW - Math.Max(140, lblCount.PreferredSize.Width + 20))), inputH);
                lblCount.Location = new Point(Math.Max(txtSearch.Right + 12, w - fa0.Right - lblCount.Width), fa0.Top + (inputH - lblCount.Height) / 2);

                int fx = fa0.Left;
                int row2Y = Math.Max(txtSearch.Bottom, lblCount.Bottom) + 10;
                ComboBox[] combos = [cmbStatus, cmbFloor, cmbUrg, cmbAssignee, cmbSort];
                foreach (var cb in combos)
                {
                    if (fx > fa0.Left && fx + cb.Width > w - fa0.Right)
                    {
                        fx = fa0.Left;
                        row2Y += cb.Height + 8;
                    }
                    cb.Location = new Point(fx, row2Y);
                    fx += cb.Width + 8;
                }
                int filterH = row2Y + cmbStatus.Height + fa0.Bottom + 2;
                filterCard.SetBounds(0, y, w, filterH);

                lstSuggest.SetBounds(filterCard.Left + fa0.Left, filterCard.Top + txtSearch.Bottom + 2, txtSearch.Width, 118);

                y += filterCard.Height + 12;
                actionBundle.Card.Width = w;
                actionBundle.Layout();
                int actionH = actionBundle.Card.Height;
                int gridH   = Math.Max(260, _contentArea.ClientSize.Height - y - actionH - 22);
                gridCard.SetBounds(0, y, w, gridH);
                var ga = gridCard.DisplayRectangle;
                grid.SetBounds(ga.Left, ga.Top, ga.Width, Math.Max(80, ga.Height));

                y += gridH + 12;
                actionBundle.Card.SetBounds(0, y, w, actionH);
                actionBundle.Layout();
                page.Height = actionBundle.Card.Bottom + 8;
            }

            AttachContentPage(page, LayoutPage);
            ApplyFilters();
        }

        // =====================================================================
        // SECTION D: NETWORK & SERVER DIAGNOSTICS + ROLE QUOTAS
        // =====================================================================
        private void ShowNetworkAndServer()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };
            var title = AppTheme.TextLabel("Network, Server & Quotas", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel("Check local TCP server connectivity, ping hostel access points / routers, and verify system quota configuration.", AppTheme.FontBody, AppTheme.TextMedium);

            // Top row: TCP Server Diagnostics + System Config Card
            var tcpCard = new SurfaceCard { Accent = _serverRunning ? AppTheme.Success : AppTheme.Warning, Padding = new Padding(20, 16, 20, 16) };
            var tcpTitle = AppTheme.TextLabel("TCP Loopback Server", AppTheme.FontHeading3, AppTheme.TextDark);
            var tcpInfo  = AppTheme.TextLabel(
                $"Endpoint: {AppSettings.TcpHost}:{AppSettings.TcpPort}   ·   Timeout: {AppSettings.TcpTimeout} ms\n" +
                $"Status: {(_serverRunning ? "Listening in this session" : "Busy / Managed by another instance")}",
                AppTheme.FontBodySmall, AppTheme.TextMedium);
            var lblTcpResult = AppTheme.TextLabel("Click Test PING or Check STATUS to probe the live socket.", AppTheme.FontBodySmall, AppTheme.TextLight);

            var btnPingTcp   = MakeCompactButton(AppTheme.PrimaryButton("Test PING"), 38, 110);
            var btnStatusTcp = MakeCompactButton(AppTheme.GhostButton("Check STATUS"), 38, 130);

            btnPingTcp.Click += async (_, _) =>
            {
                btnPingTcp.Enabled = false;
                lblTcpResult.ForeColor = AppTheme.TextMedium;
                lblTcpResult.Text = "Sending TCP PING…";
                var sw = Stopwatch.StartNew();
                var resp = await LocalTcpClient.SendAsync("PING");
                sw.Stop();
                if (IsDisposed || lblTcpResult.IsDisposed) return;
                lblTcpResult.ForeColor = resp.Success ? AppTheme.Success : AppTheme.Danger;
                lblTcpResult.Text = resp.Success
                    ? $"PING OK → {resp.Message} ({sw.ElapsedMilliseconds} ms)"
                    : $"PING FAILED → {resp.Message}";
                btnPingTcp.Enabled = true;
            };

            btnStatusTcp.Click += async (_, _) =>
            {
                btnStatusTcp.Enabled = false;
                lblTcpResult.ForeColor = AppTheme.TextMedium;
                lblTcpResult.Text = "Querying server STATUS…";
                var sw = Stopwatch.StartNew();
                var resp = await LocalTcpClient.SendAsync("STATUS");
                sw.Stop();
                if (IsDisposed || lblTcpResult.IsDisposed) return;
                lblTcpResult.ForeColor = resp.Success ? AppTheme.Success : AppTheme.Danger;
                lblTcpResult.Text = resp.Success
                    ? $"STATUS OK → {resp.Message} ({sw.ElapsedMilliseconds} ms)"
                    : $"STATUS FAILED → {resp.Message}";
                btnStatusTcp.Enabled = true;
            };
            tcpCard.Controls.AddRange([tcpTitle, tcpInfo, btnPingTcp, btnStatusTcp, lblTcpResult]);

            var cfgCard = new SurfaceCard { Accent = AppTheme.Primary, Padding = new Padding(20, 16, 20, 16) };
            var cfgTitle = AppTheme.TextLabel("System Policy & Quotas", AppTheme.FontHeading3, AppTheme.TextDark);
            int cAd = _allUsers.Count(u => u.IsActive && u.Role == UserRole.Admin);
            int cSw = _allUsers.Count(u => u.IsActive && u.Role == UserRole.SeniorWarden);
            int cRt = _allUsers.Count(u => u.IsActive && u.Role == UserRole.ResidentTutor);
            int cFi = _allUsers.Count(u => u.IsActive && u.Role == UserRole.FloorIncharge);
            var cfgBody = AppTheme.TextLabel(
                $"Hostel: {AppSettings.HostelName}   ·   Domain: {AppSettings.InstitutionEmailDomain}\n" +
                $"Student Age Limit: {AppSettings.MaxStudentAgeYears} yrs   ·   SLA Threshold: {AppSettings.OverdueThresholdHours} hrs\n" +
                $"Admin: {cAd}/{AppSettings.MaxAdmins}   ·   Senior Warden: {cSw}/{AppSettings.MaxSeniorWardens}   ·   RT: {cRt}/{AppSettings.MaxResidentTutors}   ·   FI: {cFi}/{AppSettings.MaxFloorIncharges}",
                AppTheme.FontBodySmall, AppTheme.TextMedium);
            cfgCard.Controls.AddRange([cfgTitle, cfgBody]);

            // Network Devices (AP / Router Ping Diagnostics)
            var devHeaderCard = new SurfaceCard { Padding = new Padding(20, 14, 20, 14) };
            var devTitle = AppTheme.TextLabel("Hostel Access Points & Routers (Ping Diagnostics)", AppTheme.FontHeading3, AppTheme.TextDark);
            var devSub   = AppTheme.TextLabel("Register block/floor router IP addresses so authorities can inspect latency and packet loss.", AppTheme.FontBodySmall, AppTheme.TextMedium);

            var txtLabel = new TextBox { Font = AppTheme.FontBodySmall, PlaceholderText = "Device label (e.g. Floor 1 AP)", BorderStyle = BorderStyle.FixedSingle, BackColor = AppTheme.Background };
            var cmbFloor = MakeFilterCombo(AppSettings.Floors, 110);
            var txtIp    = new TextBox { Font = AppTheme.FontBodySmall, PlaceholderText = "IP / Host (e.g. 192.168.1.1 or 127.0.0.1)", BorderStyle = BorderStyle.FixedSingle, BackColor = AppTheme.Background };

            var btnAddDev  = MakeCompactButton(AppTheme.PrimaryButton("Add Device"), 36, 108);
            var btnPingSel = MakeCompactButton(AppTheme.GhostButton("Ping Selected"), 36, 128);
            btnPingSel.Enabled = false;
            var btnPingAll = MakeCompactButton(AppTheme.GhostButton("Ping All"), 36, 95);
            var btnDelDev  = MakeCompactButton(AppTheme.GhostButton("Remove"), 36, 95);
            btnDelDev.Enabled = false;
            btnDelDev.ForeColor = AppTheme.Danger;
            btnDelDev.FlatAppearance.BorderColor = AppTheme.Danger;

            devHeaderCard.Controls.AddRange([devTitle, devSub, txtLabel, cmbFloor, txtIp, btnAddDev, btnPingSel, btnPingAll, btnDelDev]);

            var devGridCard = new SurfaceCard();
            var devGrid = CreateBaseGrid();
            devGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cId",     HeaderText = "#",          FillWeight = 5  });
            devGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cFloor",  HeaderText = "Floor",      FillWeight = 11 });
            devGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cLabel",  HeaderText = "Device",     FillWeight = 22 });
            devGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cIp",     HeaderText = "IP / Host",  FillWeight = 18 });
            devGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cLat",    HeaderText = "Avg Latency", FillWeight = 12 });
            devGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cLoss",   HeaderText = "Packet Loss", FillWeight = 11 });
            devGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cStatus", HeaderText = "Status",     FillWeight = 9  });
            devGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cChk",    HeaderText = "Last Checked", FillWeight = 14 });
            devGrid.CellFormatting += (_, e) =>
            {
                if (e.RowIndex < 0 || e.CellStyle is null) return;
                if (e.ColumnIndex == 6 && e.Value is string st)
                {
                    e.CellStyle.Font = _boldFont;
                    e.CellStyle.ForeColor = st == "Online" ? AppTheme.Success : (st == "Unreachable" ? AppTheme.Danger : AppTheme.TextLight);
                }
            };
            devGridCard.Controls.Add(devGrid);

            NetworkDevice? selectedDev = null;

            void PopulateDevices()
            {
                _devices = _db.GetNetworkDevices();
                devGrid.Rows.Clear();
                foreach (var d in _devices)
                {
                    devGrid.Rows.Add(
                        d.Id,
                        d.FloorName,
                        d.DeviceLabel,
                        d.IpAddress,
                        d.LastLatencyMs.HasValue ? $"{d.LastLatencyMs.Value:F1} ms" : "—",
                        d.LastLossPct.HasValue ? $"{d.LastLossPct.Value}%" : "—",
                        d.LastStatus,
                        d.LastCheckedAt.HasValue ? d.LastCheckedAt.Value.ToLocalTime().ToString("dd MMM HH:mm:ss") : "Never");
                }
                btnPingAll.Enabled = _devices.Count > 0;
            }

            async Task PingDeviceAsync(NetworkDevice dev)
            {
                int sent = 3;
                int lost = 0;
                long totalMs = 0;
                int okCount = 0;

                await Task.Run(() =>
                {
                    using var pinger = new Ping();
                    for (int i = 0; i < sent; i++)
                    {
                        try
                        {
                            var reply = pinger.Send(dev.IpAddress, 1200);
                            if (reply.Status == IPStatus.Success)
                            {
                                totalMs += reply.RoundtripTime;
                                okCount++;
                            }
                            else lost++;
                        }
                        catch
                        {
                            lost++;
                        }
                    }
                });

                int lossPct = (int)Math.Round(lost * 100.0 / sent);
                double? avgMs = okCount > 0 ? totalMs / (double)okCount : null;
                string status = okCount > 0 ? "Online" : "Unreachable";
                _db.UpdateNetworkDevicePing(dev.Id, avgMs, lossPct, status);
            }

            devGrid.SelectionChanged += (_, _) =>
            {
                if (devGrid.SelectedRows.Count == 0)
                {
                    selectedDev = null;
                    btnPingSel.Enabled = btnDelDev.Enabled = false;
                    return;
                }
                if (int.TryParse(devGrid.SelectedRows[0].Cells[0].Value?.ToString(), out int id))
                {
                    selectedDev = _devices.FirstOrDefault(d => d.Id == id);
                    btnPingSel.Enabled = btnDelDev.Enabled = selectedDev != null;
                }
            };

            btnAddDev.Click += (_, _) =>
            {
                string label = txtLabel.Text.Trim();
                string ip    = txtIp.Text.Trim();
                string floor = cmbFloor.SelectedItem?.ToString() ?? "Floor 1";
                if (string.IsNullOrWhiteSpace(label) || string.IsNullOrWhiteSpace(ip))
                {
                    MessageBox.Show("Enter both a device label and an IP address or hostname.", "Missing Input", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                _db.UpsertNetworkDevice(new NetworkDevice
                {
                    HostelName  = AppSettings.HostelName,
                    FloorName   = floor,
                    DeviceLabel = label,
                    IpAddress   = ip
                });
                LogAction("DEVICE_ADDED", label, $"{floor} · {ip}");
                txtLabel.Text = "";
                txtIp.Text    = "";
                PopulateDevices();
            };

            btnPingSel.Click += async (_, _) =>
            {
                if (selectedDev is null) return;
                btnPingSel.Enabled = false;
                btnPingAll.Enabled = false;
                await PingDeviceAsync(selectedDev);
                if (IsDisposed || devGrid.IsDisposed) return;
                PopulateDevices();
                btnPingSel.Enabled = selectedDev != null;
                btnPingAll.Enabled = _devices.Count > 0;
            };

            btnPingAll.Click += async (_, _) =>
            {
                if (_devices.Count == 0) return;
                btnPingAll.Enabled = false;
                btnPingSel.Enabled = false;
                foreach (var d in _devices.ToList())
                    await PingDeviceAsync(d);
                if (IsDisposed || devGrid.IsDisposed) return;
                LogAction("NETWORK_PING_ALL", $"{_devices.Count} device(s)", "Completed batch latency/loss diagnostic.");
                PopulateDevices();
                btnPingAll.Enabled = _devices.Count > 0;
                btnPingSel.Enabled = selectedDev != null;
            };

            btnDelDev.Click += (_, _) =>
            {
                if (selectedDev is null) return;
                if (MessageBox.Show($"Remove network device '{selectedDev.DeviceLabel}' ({selectedDev.IpAddress})?",
                    "Remove Device", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                _db.DeleteNetworkDevice(selectedDev.Id);
                LogAction("DEVICE_REMOVED", selectedDev.DeviceLabel, selectedDev.IpAddress);
                selectedDev = null;
                PopulateDevices();
                btnPingSel.Enabled = btnDelDev.Enabled = false;
            };

            page.Controls.AddRange([title, sub, tcpCard, cfgCard, devHeaderCard, devGridCard]);

            void LayoutPage(object? s, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 120) return;

                title.Location  = new Point(0, 0);
                sub.MaximumSize = new Size(w, 0);
                sub.Location    = new Point(0, title.Bottom + 4);

                int y = sub.Bottom + 16;
                int gap = 14;
                int halfW = (w - gap) / 2;
                int rightW = w - halfW - gap;

                int tcpInnerW = Math.Max(180, halfW - tcpCard.Padding.Horizontal);
                tcpTitle.Location = new Point(tcpCard.Padding.Left, tcpCard.Padding.Top);
                tcpInfo.MaximumSize = new Size(tcpInnerW, 0);
                tcpInfo.Location = new Point(tcpCard.Padding.Left, tcpTitle.Bottom + 6);
                btnPingTcp.Location = new Point(tcpCard.Padding.Left, tcpInfo.Bottom + 10);
                btnStatusTcp.Location = new Point(btnPingTcp.Right + 10, btnPingTcp.Top);
                lblTcpResult.MaximumSize = new Size(tcpInnerW, 0);
                lblTcpResult.Location = new Point(tcpCard.Padding.Left, btnPingTcp.Bottom + 8);
                int tcpNeedH = lblTcpResult.Bottom + tcpCard.Padding.Bottom + 4;

                int cfgInnerW = Math.Max(180, rightW - cfgCard.Padding.Horizontal);
                cfgTitle.Location = new Point(cfgCard.Padding.Left, cfgCard.Padding.Top);
                cfgBody.MaximumSize = new Size(cfgInnerW, 0);
                cfgBody.Location = new Point(cfgCard.Padding.Left, cfgTitle.Bottom + 10);
                int cfgNeedH = cfgBody.Bottom + cfgCard.Padding.Bottom + 4;

                int topCardH = Math.Max(175, Math.Max(tcpNeedH, cfgNeedH));
                tcpCard.SetBounds(0, y, halfW, topCardH);
                cfgCard.SetBounds(halfW + gap, y, rightW, topCardH);

                y += topCardH + 14;
                var dp = devHeaderCard.Padding;
                int devInnerW = Math.Max(200, w - dp.Horizontal);
                devTitle.Location = new Point(dp.Left, dp.Top);
                devSub.MaximumSize = new Size(devInnerW, 0);
                devSub.Location = new Point(dp.Left, devTitle.Bottom + 3);
                int ry = devSub.Bottom + 12;
                int inputH = Math.Max(30, txtLabel.PreferredHeight);
                txtLabel.SetBounds(dp.Left, ry + (btnAddDev.Height - inputH) / 2, 180, inputH);
                cmbFloor.Location = new Point(txtLabel.Right + 8, ry + (btnAddDev.Height - cmbFloor.Height) / 2);
                txtIp.SetBounds(cmbFloor.Right + 8, ry + (btnAddDev.Height - inputH) / 2, Math.Max(170, Math.Min(250, devInnerW - 310)), inputH);
                int bx = txtIp.Right + 10;
                int by = ry;
                Button[] devBtns = [btnAddDev, btnPingSel, btnPingAll, btnDelDev];
                foreach (var b in devBtns)
                {
                    if (bx > dp.Left && bx + b.Width > w - dp.Right)
                    {
                        bx = dp.Left;
                        by += b.Height + 8;
                    }
                    b.Location = new Point(bx, by);
                    bx += b.Width + 8;
                }
                int devCardH = Math.Max(btnAddDev.Height + by, txtIp.Bottom) + dp.Bottom + 4;
                devHeaderCard.SetBounds(0, y, w, devCardH);

                y += devHeaderCard.Height + 12;
                int gridH = Math.Max(240, _contentArea.ClientSize.Height - y - 10);
                devGridCard.SetBounds(0, y, w, gridH);
                var ga = devGridCard.DisplayRectangle;
                devGrid.SetBounds(ga.Left, ga.Top, ga.Width, Math.Max(80, ga.Height));

                page.Height = devGridCard.Bottom + 8;
            }

            AttachContentPage(page, LayoutPage);
            PopulateDevices();
        }

        // =====================================================================
        // SECTION E: SYSTEM ANALYTICS & REPORTS
        // =====================================================================
        private void ShowAnalytics()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var ordered = GetOrderedComplaints();
            int total   = ordered.Count;
            int totalUsers = Math.Max(1, _allUsers.Count);

            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };
            var title = AppTheme.TextLabel("System Analytics & Reports", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel("Aggregate user adoption, grievance trends, severity mix, and authority resolution metrics.", AppTheme.FontBody, AppTheme.TextMedium);

            var btnExport = AppTheme.PrimaryButton("Export Full System Report (CSV)");
            btnExport.AutoSize = true;
            btnExport.Click += (_, _) => ExportSystemReportCsv();

            var roleItems = new List<BarItem>
            {
                MakeBar("Students",        _allUsers.Count(u => u.Role == UserRole.Student),       totalUsers, AppTheme.Primary),
                MakeBar("Floor Incharges", _allUsers.Count(u => u.Role == UserRole.FloorIncharge), totalUsers, AppTheme.InProgress),
                MakeBar("Resident Tutor",  _allUsers.Count(u => u.Role == UserRole.ResidentTutor), totalUsers, AppTheme.Warning),
                MakeBar("Senior Warden",   _allUsers.Count(u => u.Role == UserRole.SeniorWarden),  totalUsers, AppTheme.Secondary),
                MakeBar("Admin",           _allUsers.Count(u => u.Role == UserRole.Admin),         totalUsers, AppTheme.Success)
            };

            var statusItems = new List<BarItem>
            {
                MakeBar("Pending",     ordered.Count(c => c.Status == ComplaintStatus.Pending),    total, AppTheme.Pending),
                MakeBar("In Progress", ordered.Count(c => c.Status == ComplaintStatus.InProgress), total, AppTheme.InProgress),
                MakeBar("Resolved",    ordered.Count(c => c.Status == ComplaintStatus.Resolved),   total, AppTheme.Resolved),
                MakeBar("Rejected",    ordered.Count(c => c.Status == ComplaintStatus.Rejected),   total, AppTheme.Danger)
            };

            var urgencyItems = new List<BarItem>
            {
                MakeBar("Critical", ordered.Count(c => c.Urgency == UrgencyLevel.Critical), total, AppTheme.Danger),
                MakeBar("High",     ordered.Count(c => c.Urgency == UrgencyLevel.High),     total, AppTheme.Warning),
                MakeBar("Medium",   ordered.Count(c => c.Urgency == UrgencyLevel.Medium),   total, AppTheme.Primary),
                MakeBar("Low",      ordered.Count(c => c.Urgency == UrgencyLevel.Low),      total, AppTheme.TextLight)
            };

            var catItems = ordered
                .GroupBy(c => string.IsNullOrWhiteSpace(c.Category) ? "Other" : c.Category, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .Take(8)
                .Select((g, i) => MakeBar(g.Key, g.Count(), total, i % 2 == 0 ? AppTheme.Primary : AppTheme.Secondary))
                .ToList();

            var cardRoles   = BuildBarChartCard("Users by Role",         "Total registered accounts across all tiers", roleItems);
            var cardStatus  = BuildBarChartCard("Status Distribution",   "Breakdown of all complaints", statusItems);
            var cardUrgency = BuildBarChartCard("Urgency Distribution",  "Severity classification across complaints", urgencyItems);
            var cardCat     = BuildBarChartCard("Category Frequency",    "Top reported grievance categories", catItems);

            var perfCard  = new SurfaceCard { Padding = new Padding(20, 16, 20, 16) };
            var perfTitle = AppTheme.TextLabel("Authority Resolution Performance", AppTheme.FontHeading3, AppTheme.TextDark);
            var perfSub   = AppTheme.TextLabel("Assigned vs resolved complaints and remark counts across Admin, Senior Warden, RT, and Floor Incharges.", AppTheme.FontBodySmall, AppTheme.TextMedium);
            var perfGrid  = CreateBaseGrid();
            perfGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cName",   HeaderText = "Authority",       FillWeight = 22 });
            perfGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cRole",   HeaderText = "Role",            FillWeight = 16 });
            perfGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cArea",   HeaderText = "Floor / Office",  FillWeight = 14 });
            perfGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cTot",    HeaderText = "Assigned",        FillWeight = 10 });
            perfGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cOpen",   HeaderText = "Open",            FillWeight = 10 });
            perfGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cDone",   HeaderText = "Resolved",        FillWeight = 10 });
            perfGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cRem",    HeaderText = "Remarks",         FillWeight = 9  });
            perfGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cRate",   HeaderText = "Rate",            FillWeight = 9  });

            foreach (var st in _authorities.OrderByDescending(s => s.AssignedResolved).ThenBy(s => s.FullName))
            {
                double rate = st.AssignedTotal == 0 ? 0 : st.AssignedResolved * 100.0 / st.AssignedTotal;
                perfGrid.Rows.Add(
                    st.FullName + (st.IsActive ? "" : " (Inactive)"),
                    FormatRole(st.Role),
                    st.Assignment,
                    st.AssignedTotal,
                    st.AssignedActive,
                    st.AssignedResolved,
                    st.RemarksCount,
                    $"{rate:F0}%");
            }
            perfCard.Controls.AddRange([perfTitle, perfSub, perfGrid]);

            page.Controls.AddRange([title, sub, btnExport, cardRoles, cardStatus, cardUrgency, cardCat, perfCard]);

            void LayoutPage(object? s, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 120) return;

                title.Location     = new Point(0, 0);
                sub.MaximumSize    = new Size(Math.Max(180, w - 300), 0);
                sub.Location       = new Point(0, title.Bottom + 4);
                btnExport.Location = new Point(Math.Max(0, w - btnExport.Width), 6);

                int y     = Math.Max(sub.Bottom, btnExport.Bottom) + 18;
                int gap   = 14;
                int halfW = (w - gap) / 2;

                int row1H = 235;
                cardRoles.SetBounds(0, y, halfW, row1H);
                cardStatus.SetBounds(halfW + gap, y, w - halfW - gap, row1H);

                y += row1H + gap;
                int row2H = 265;
                cardUrgency.SetBounds(0, y, halfW, row2H);
                cardCat.SetBounds(halfW + gap, y, w - halfW - gap, row2H);

                y += row2H + gap;
                int perfH = Math.Max(220, Math.Min(360, 120 + _authorities.Count * 38));
                perfCard.SetBounds(0, y, w, perfH);
                var pa = perfCard.DisplayRectangle;
                perfTitle.Location = new Point(pa.Left, pa.Top);
                perfSub.Location   = new Point(pa.Left, perfTitle.Bottom + 4);
                int gt = perfSub.Bottom + 12;
                perfGrid.SetBounds(pa.Left, gt, pa.Width, Math.Max(80, pa.Bottom - gt));

                page.Height = perfCard.Bottom + 12;
            }

            AttachContentPage(page, LayoutPage);
        }

        // =====================================================================
        // SECTION F: DATABASE & STORAGE MAINTENANCE
        // =====================================================================
        private void ShowDatabaseMaintenance()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };
            var title = AppTheme.TextLabel("Database & Storage Maintenance", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel("Inspect SQLite storage metrics, create hot backups, run VACUUM optimization, and clean orphaned uploads.", AppTheme.FontBody, AppTheme.TextMedium);

            int statH = Math.Max(112, AppTheme.FontBodySmall.Height + AppTheme.FontStat.Height + 48);
            var cDbSize  = MakeStatCard("SQLite Size",       AppTheme.IconStack,  AppTheme.Primary,    FormatBytes(_dbStats.DatabaseSizeBytes));
            var cUploads = MakeStatCard("Uploaded Files",    AppTheme.IconEdit,   AppTheme.InProgress, _dbStats.UploadsFileCount.ToString());
            var cUpSize  = MakeStatCard("Uploads Size",      AppTheme.IconClock,  AppTheme.Warning,    FormatBytes(_dbStats.UploadsSizeBytes));
            var cRows    = MakeStatCard("Total DB Records",  AppTheme.IconCheck,  AppTheme.Secondary,
                (_dbStats.TotalUsers + _dbStats.TotalComplaints + _dbStats.TotalSupporters + _dbStats.TotalRemarks + _dbStats.TotalAuditLogs + _dbStats.TotalNetworkDevices).ToString());

            var pathsCard = new SurfaceCard { Padding = new Padding(20, 16, 20, 16) };
            var pathsTitle = AppTheme.TextLabel("Storage Locations", AppTheme.FontHeading3, AppTheme.TextDark);
            var pathsBody  = AppTheme.TextLabel(
                $"SQLite Database: {_dbStats.DatabasePath}\n" +
                $"Uploads Directory: {_dbStats.UploadsPath}\n" +
                $"Journal Mode: WAL (Write-Ahead Logging)  ·  Foreign Keys: ON",
                AppTheme.FontBodySmall, AppTheme.TextMedium);
            pathsCard.Controls.AddRange([pathsTitle, pathsBody]);

            var tblCard  = new SurfaceCard { Padding = new Padding(20, 16, 20, 16) };
            var tblTitle = AppTheme.TextLabel("Table Row Counts", AppTheme.FontHeading3, AppTheme.TextDark);
            var tblGrid  = CreateBaseGrid();
            tblGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cTbl",  HeaderText = "SQLite Table", FillWeight = 35 });
            tblGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cDesc", HeaderText = "Purpose",      FillWeight = 48 });
            tblGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cCnt",  HeaderText = "Rows",         FillWeight = 17 });
            tblGrid.Rows.Add("Users",               "All registered student, staff, warden, and admin accounts", _dbStats.TotalUsers);
            tblGrid.Rows.Add("Complaints",          "Grievances, priority metadata, and embedded BLOB images",   _dbStats.TotalComplaints);
            tblGrid.Rows.Add("ComplaintSupporters", "Merged duplicate complaint student links",                  _dbStats.TotalSupporters);
            tblGrid.Rows.Add("ComplaintRemarks",    "Delegation, escalation, and status remark trail",           _dbStats.TotalRemarks);
            tblGrid.Rows.Add("SystemAuditLogs",     "Privileged Admin action history",                           _dbStats.TotalAuditLogs);
            tblGrid.Rows.Add("NetworkDevices",      "Registered hostel AP / router ping targets",                _dbStats.TotalNetworkDevices);
            tblCard.Controls.AddRange([tblTitle, tblGrid]);

            var opsCard  = new SurfaceCard { Padding = new Padding(20, 16, 20, 16) };
            var opsTitle = AppTheme.TextLabel("Maintenance Tools", AppTheme.FontHeading3, AppTheme.TextDark);
            var opsSub   = AppTheme.TextLabel("All operations execute safely under the DatabaseService thread lock and are recorded in the Audit Log.", AppTheme.FontBodySmall, AppTheme.TextMedium);
            var lblOpMsg = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.Primary);

            var btnBackup       = MakeCompactButton(AppTheme.PrimaryButton("Backup Database (.db)"), 40, 178);
            var btnVacuum       = MakeCompactButton(AppTheme.GhostButton("Optimize / VACUUM"), 40, 168);
            var btnCleanOrphans = MakeCompactButton(AppTheme.GhostButton("Clean Orphaned Uploads"), 40, 188);

            btnBackup.Click += (_, _) =>
            {
                using var sfd = new SaveFileDialog
                {
                    Filter   = "SQLite Database (*.db)|*.db",
                    FileName = $"resolvehub_backup_{DateTime.Now:yyyyMMdd_HHmm}.db",
                    Title    = "Save Hot Database Backup"
                };
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    _db.BackupDatabase(sfd.FileName);
                    LogAction("DB_BACKUP", Path.GetFileName(sfd.FileName), $"Backup saved to {sfd.FileName}");
                    lblOpMsg.ForeColor = AppTheme.Success;
                    lblOpMsg.Text = $"Backup saved cleanly to {sfd.FileName}";
                }
                catch (Exception ex)
                {
                    lblOpMsg.ForeColor = AppTheme.Danger;
                    lblOpMsg.Text = $"Backup failed: {ex.Message}";
                }
            };

            btnVacuum.Click += (_, _) =>
            {
                try
                {
                    long before = _db.GetDatabaseStats().DatabaseSizeBytes;
                    _db.OptimizeDatabase();
                    long after = _db.GetDatabaseStats().DatabaseSizeBytes;
                    LogAction("DB_VACUUM", "resolvehub.db", $"Size: {FormatBytes(before)} → {FormatBytes(after)}");
                    UpdateStatCardValue(cDbSize, FormatBytes(after));
                    lblOpMsg.ForeColor = AppTheme.Success;
                    lblOpMsg.Text = $"Database optimized (VACUUM complete): {FormatBytes(before)} → {FormatBytes(after)}";
                }
                catch (Exception ex)
                {
                    lblOpMsg.ForeColor = AppTheme.Danger;
                    lblOpMsg.Text = $"Optimization failed: {ex.Message}";
                }
            };

            btnCleanOrphans.Click += (_, _) =>
            {
                var orphans = _db.GetOrphanedUploadFiles();
                if (orphans.Count == 0)
                {
                    lblOpMsg.ForeColor = AppTheme.Success;
                    lblOpMsg.Text = "No orphaned files found in the Uploads directory.";
                    return;
                }

                if (MessageBox.Show(
                    $"Found {orphans.Count} unreferenced upload file(s). Delete them permanently?",
                    "Clean Orphaned Files",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) != DialogResult.Yes)
                    return;

                int removed = _db.DeleteOrphanedUploadFiles();
                LogAction("UPLOADS_CLEANED", AppSettings.UploadsDirectory, $"Removed {removed} orphaned file(s).");
                _dbStats = _db.GetDatabaseStats();
                UpdateStatCardValue(cUploads, _dbStats.UploadsFileCount.ToString());
                UpdateStatCardValue(cUpSize, FormatBytes(_dbStats.UploadsSizeBytes));
                lblOpMsg.ForeColor = AppTheme.Success;
                lblOpMsg.Text = $"Cleaned {removed} orphaned file(s).";
            };

            opsCard.Controls.AddRange([opsTitle, opsSub, btnBackup, btnVacuum, btnCleanOrphans, lblOpMsg]);
            page.Controls.AddRange([title, sub, cDbSize, cUploads, cUpSize, cRows, pathsCard, tblCard, opsCard]);

            void LayoutPage(object? s, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 120) return;

                title.Location  = new Point(0, 0);
                sub.MaximumSize = new Size(w, 0);
                sub.Location    = new Point(0, title.Bottom + 4);

                int y = sub.Bottom + 16;
                int gap = 14;
                int cw = (w - gap * 3) / 4;
                cDbSize.SetBounds(0, y, cw, statH);
                cUploads.SetBounds(cw + gap, y, cw, statH);
                cUpSize.SetBounds((cw + gap) * 2, y, cw, statH);
                cRows.SetBounds((cw + gap) * 3, y, w - (cw + gap) * 3, statH);

                y += statH + 14;
                var pp = pathsCard.Padding;
                pathsTitle.Location = new Point(pp.Left, pp.Top);
                pathsBody.MaximumSize = new Size(Math.Max(200, w - pp.Horizontal), 0);
                pathsBody.Location = new Point(pp.Left, pathsTitle.Bottom + 6);
                pathsCard.SetBounds(0, y, w, Math.Max(110, pathsBody.Bottom + pp.Bottom + 4));

                y += pathsCard.Height + 14;
                tblCard.SetBounds(0, y, w, 290);
                var ta = tblCard.DisplayRectangle;
                tblTitle.Location = new Point(ta.Left, ta.Top);
                tblGrid.SetBounds(ta.Left, tblTitle.Bottom + 10, ta.Width, Math.Max(140, ta.Bottom - tblTitle.Bottom - 10));

                y += tblCard.Height + 14;
                var op = opsCard.Padding;
                opsTitle.Location = new Point(op.Left, op.Top);
                opsSub.MaximumSize = new Size(Math.Max(200, w - op.Horizontal), 0);
                opsSub.Location = new Point(op.Left, opsTitle.Bottom + 4);
                int by = opsSub.Bottom + 14;
                int bx = op.Left;
                foreach (var b in new[] { btnBackup, btnVacuum, btnCleanOrphans })
                {
                    if (bx > op.Left && bx + b.Width > w - op.Right)
                    {
                        bx = op.Left;
                        by += b.Height + 8;
                    }
                    b.Location = new Point(bx, by);
                    bx += b.Width + 10;
                }
                lblOpMsg.MaximumSize = new Size(Math.Max(200, w - op.Horizontal), 0);
                lblOpMsg.Location = new Point(op.Left, by + btnBackup.Height + 10);
                opsCard.SetBounds(0, y, w, Math.Max(156, lblOpMsg.Bottom + op.Bottom + 4));

                page.Height = opsCard.Bottom + 12;
            }

            AttachContentPage(page, LayoutPage);
        }

        // =====================================================================
        // SECTION G: AUDIT LOG & CLOSED HISTORY
        // =====================================================================
        private void ShowAuditAndHistory()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var complaintMap = _allComplaints.ToDictionary(c => c.Id);

            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };
            var title = AppTheme.TextLabel("Audit Log & Closed History", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel("Trace every privileged Admin event, authority complaint remark, and resolved/rejected ticket.", AppTheme.FontBody, AppTheme.TextMedium);

            var btnTabSys    = MakeCompactButton(AppTheme.PrimaryButton("Admin System Log"), 38, 150);
            var btnTabRem    = MakeCompactButton(AppTheme.GhostButton("Complaint Remarks"), 38, 160);
            var btnTabClosed = MakeCompactButton(AppTheme.GhostButton("Closed Complaints"), 38, 150);
            var btnExport    = MakeCompactButton(AppTheme.GhostButton("Export CSV"), 38, 115);

            var filterCard = new SurfaceCard { Padding = new Padding(16, 12, 16, 12) };
            var txtSearch  = new TextBox
            {
                Font            = AppTheme.FontBody,
                BackColor       = AppTheme.Background,
                ForeColor       = AppTheme.TextDark,
                BorderStyle     = BorderStyle.FixedSingle,
                PlaceholderText = "Search action, actor, target, complaint #, or remark…"
            };
            var lblCount = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.TextLight);
            filterCard.Controls.AddRange([txtSearch, lblCount]);

            var gridCard = new SurfaceCard();

            var sysGrid = CreateBaseGrid();
            sysGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cDate",   HeaderText = "Timestamp", FillWeight = 16 });
            sysGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cActor",  HeaderText = "Actor",     FillWeight = 16 });
            sysGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cAction", HeaderText = "Action",    FillWeight = 18 });
            sysGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cTarget", HeaderText = "Target",    FillWeight = 18 });
            sysGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cDetail", HeaderText = "Details",   FillWeight = 32 });

            var remGrid = CreateBaseGrid();
            remGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cDate",   HeaderText = "Timestamp",       FillWeight = 15 });
            remGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cComp",   HeaderText = "Complaint #",     FillWeight = 11 });
            remGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cAuthor", HeaderText = "Author",          FillWeight = 16 });
            remGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cRole",   HeaderText = "Role",            FillWeight = 13 });
            remGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cSnap",   HeaderText = "Status",          FillWeight = 11 });
            remGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cRemark", HeaderText = "Action / Remark", FillWeight = 34 });
            remGrid.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex < 0) return;
                string num = remGrid.Rows[e.RowIndex].Cells[1].Value?.ToString() ?? "";
                var comp = _allComplaints.FirstOrDefault(c => c.ComplaintNumber == num);
                if (comp != null) ShowComplaintDetailsDialog(comp);
            };
            remGrid.Visible = false;

            var closedGrid = BuildComplaintsGrid([], null, highlightEmergency: false);
            closedGrid.Visible = false;

            gridCard.Controls.AddRange([sysGrid, remGrid, closedGrid]);

            int mode = 0; // 0 = sys, 1 = remarks, 2 = closed

            void PopulateActive()
            {
                string q = txtSearch.Text.Trim().ToLowerInvariant();
                if (mode == 0)
                {
                    var rows = _auditLogs.Where(r =>
                        string.IsNullOrEmpty(q) ||
                        r.ActorName.ToLowerInvariant().Contains(q) ||
                        r.Action.ToLowerInvariant().Contains(q) ||
                        r.Target.ToLowerInvariant().Contains(q) ||
                        r.Details.ToLowerInvariant().Contains(q)).ToList();

                    sysGrid.Rows.Clear();
                    foreach (var r in rows)
                        sysGrid.Rows.Add(r.CreatedAt.ToLocalTime().ToString("dd MMM yyyy HH:mm"), r.ActorName, r.Action, r.Target, r.Details);
                    lblCount.Text = $"{rows.Count} admin log entry(ies)";
                }
                else if (mode == 1)
                {
                    var rows = _allRemarks.Where(r =>
                    {
                        string compNum = complaintMap.TryGetValue(r.ComplaintId, out var c) ? c.ComplaintNumber : "";
                        return string.IsNullOrEmpty(q) ||
                               compNum.ToLowerInvariant().Contains(q) ||
                               r.AuthorName.ToLowerInvariant().Contains(q) ||
                               r.AuthorRole.ToLowerInvariant().Contains(q) ||
                               r.Remark.ToLowerInvariant().Contains(q);
                    }).ToList();

                    remGrid.Rows.Clear();
                    foreach (var r in rows)
                    {
                        string compNum = complaintMap.TryGetValue(r.ComplaintId, out var c) ? c.ComplaintNumber : $"#{r.ComplaintId}";
                        string snap = r.StatusSnapshot.HasValue ? AppTheme.StatusLabel(r.StatusSnapshot.Value) : "—";
                        remGrid.Rows.Add(r.CreatedAt.ToLocalTime().ToString("dd MMM yyyy HH:mm"), compNum, r.AuthorName, r.AuthorRole, snap, r.Remark);
                    }
                    lblCount.Text = $"{rows.Count} remark entry(ies)";
                }
                else
                {
                    var closed = _allComplaints
                        .Where(c => c.Status == ComplaintStatus.Resolved || c.Status == ComplaintStatus.Rejected)
                        .Where(c => string.IsNullOrEmpty(q) ||
                                    c.ComplaintNumber.ToLowerInvariant().Contains(q) ||
                                    c.Title.ToLowerInvariant().Contains(q) ||
                                    c.StudentName.ToLowerInvariant().Contains(q) ||
                                    c.Category.ToLowerInvariant().Contains(q))
                        .OrderByDescending(c => c.UpdatedAt ?? c.CreatedAt)
                        .ToList();
                    PopulateComplaintsGrid(closedGrid, closed, null);
                    lblCount.Text = $"{closed.Count} closed complaint(s)";
                }
            }

            static void StyleTab(Button b, bool active)
            {
                b.BackColor = active ? AppTheme.Primary : Color.Transparent;
                b.ForeColor = active ? Color.White : AppTheme.Primary;
                b.FlatAppearance.BorderSize  = active ? 0 : 1;
                b.FlatAppearance.BorderColor = AppTheme.Primary;
            }

            void SetMode(int newMode)
            {
                mode = newMode;
                sysGrid.Visible    = mode == 0;
                remGrid.Visible    = mode == 1;
                closedGrid.Visible = mode == 2;
                StyleTab(btnTabSys, mode == 0);
                StyleTab(btnTabRem, mode == 1);
                StyleTab(btnTabClosed, mode == 2);
                PopulateActive();
            }

            btnTabSys.Click    += (_, _) => SetMode(0);
            btnTabRem.Click    += (_, _) => SetMode(1);
            btnTabClosed.Click += (_, _) => SetMode(2);

            btnExport.Click += (_, _) =>
            {
                if (mode == 2)
                {
                    var closed = _allComplaints.Where(c => c.Status == ComplaintStatus.Resolved || c.Status == ComplaintStatus.Rejected).ToList();
                    ExportComplaintsCsv(closed, "admin_closed_complaints.csv");
                }
                else
                {
                    using var sfd = new SaveFileDialog { Filter = "CSV files (*.csv)|*.csv", FileName = "admin_audit_log.csv", Title = "Export Audit Log" };
                    if (sfd.ShowDialog(this) != DialogResult.OK) return;
                    var sb = new StringBuilder();
                    sb.AppendLine("Timestamp,Actor,Role,Action,Target,Details");
                    foreach (var r in _auditLogs)
                        sb.AppendLine(string.Join(",", CsvEscape(r.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm")), CsvEscape(r.ActorName), CsvEscape(r.ActorRole), CsvEscape(r.Action), CsvEscape(r.Target), CsvEscape(r.Details)));
                    File.WriteAllText(sfd.FileName, sb.ToString(), Encoding.UTF8);
                    MessageBox.Show($"Exported {_auditLogs.Count} audit log entry(ies).", "Export Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };

            txtSearch.TextChanged += (_, _) => PopulateActive();

            page.Controls.AddRange([title, sub, btnTabSys, btnTabRem, btnTabClosed, btnExport, filterCard, gridCard]);

            void LayoutPage(object? s, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 120) return;

                title.Location  = new Point(0, 0);
                sub.MaximumSize = new Size(w, 0);
                sub.Location    = new Point(0, title.Bottom + 4);

                int y = sub.Bottom + 14;
                btnTabSys.Location    = new Point(0, y);
                btnTabRem.Location    = new Point(btnTabSys.Right + 8, y);
                btnTabClosed.Location = new Point(btnTabRem.Right + 8, y);
                btnExport.Location    = new Point(Math.Max(btnTabClosed.Right + 8, w - btnExport.Width), y);

                y += btnTabSys.Height + 12;
                int inputH = Math.Max(30, txtSearch.PreferredHeight);
                filterCard.SetBounds(0, y, w, inputH + filterCard.Padding.Vertical + 4);
                var fa = filterCard.DisplayRectangle;
                int countReserve = Math.Max(150, lblCount.PreferredSize.Width + 16);
                txtSearch.SetBounds(fa.Left, fa.Top + (fa.Height - inputH) / 2, Math.Clamp(fa.Width - countReserve - 16, 180, 460), inputH);
                lblCount.Location = new Point(Math.Max(txtSearch.Right + 12, fa.Right - lblCount.Width), fa.Top + (fa.Height - lblCount.Height) / 2);

                y += filterCard.Height + 12;
                int gridH = Math.Max(300, _contentArea.ClientSize.Height - y - 10);
                gridCard.SetBounds(0, y, w, gridH);
                var ga = gridCard.DisplayRectangle;
                sysGrid.SetBounds(ga.Left, ga.Top, ga.Width, Math.Max(80, ga.Height));
                remGrid.SetBounds(ga.Left, ga.Top, ga.Width, Math.Max(80, ga.Height));
                closedGrid.SetBounds(ga.Left, ga.Top, ga.Width, Math.Max(80, ga.Height));

                page.Height = gridCard.Bottom + 8;
            }

            AttachContentPage(page, LayoutPage);
            SetMode(0);
        }

        // =====================================================================
        // SECTION H: PROFILE SETTINGS
        // =====================================================================
        private void ShowProfile()
        {
            ResetContent();

            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };
            var title = AppTheme.TextLabel("Admin Profile & Security", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel("Update your display name, office location, or account password.", AppTheme.FontBody, AppTheme.TextMedium);

            var card = new SurfaceCard { Padding = new Padding(26, 22, 26, 22) };

            var lblInfo = AppTheme.TextLabel(
                $"Role: {RoleDisplayName}   ·   Admin ID: {_currentUser.StudentId}   ·   Email: {_currentUser.Email}",
                AppTheme.FontBodySmall, AppTheme.TextMedium);

            var lblName   = AppTheme.FieldLabel("Full Name *");
            var txtName   = new TextBox { Text = _currentUser.FullName, Font = AppTheme.FontBody, BackColor = AppTheme.Background, BorderStyle = BorderStyle.FixedSingle };
            var lblOffice = AppTheme.FieldLabel("Office / Desk *");
            var txtOffice = new TextBox { Text = _currentUser.RoomNumber, Font = AppTheme.FontBody, BackColor = AppTheme.Background, BorderStyle = BorderStyle.FixedSingle };

            var sep = new Panel { Height = 1, BackColor = AppTheme.Border };
            var lblPwdHeading = AppTheme.TextLabel("Change Password (optional)", AppTheme.FontHeading3, AppTheme.TextDark);

            var lblCurPwd = AppTheme.FieldLabel("Current Password");
            var txtCurPwd = new TextBox { Font = AppTheme.FontBody, BackColor = AppTheme.Background, BorderStyle = BorderStyle.FixedSingle, UseSystemPasswordChar = true };
            var lblNewPwd = AppTheme.FieldLabel("New Password (min 8 chars)");
            var txtNewPwd = new TextBox { Font = AppTheme.FontBody, BackColor = AppTheme.Background, BorderStyle = BorderStyle.FixedSingle, UseSystemPasswordChar = true };
            var lblCfmPwd = AppTheme.FieldLabel("Confirm New Password");
            var txtCfmPwd = new TextBox { Font = AppTheme.FontBody, BackColor = AppTheme.Background, BorderStyle = BorderStyle.FixedSingle, UseSystemPasswordChar = true };

            var lblMsg  = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.Danger);
            var btnSave = AppTheme.PrimaryButton("Save Profile Changes");
            btnSave.AutoSize = true;

            btnSave.Click += (_, _) =>
            {
                lblMsg.Text = "";
                string newName   = txtName.Text.Trim();
                string newOffice = txtOffice.Text.Trim();

                if (string.IsNullOrWhiteSpace(newName) || string.IsNullOrWhiteSpace(newOffice))
                {
                    lblMsg.ForeColor = AppTheme.Danger;
                    lblMsg.Text = "Full Name and Office / Desk are required.";
                    return;
                }

                string? newHash = null;
                bool wantsPwdChange = !string.IsNullOrEmpty(txtCurPwd.Text) ||
                                      !string.IsNullOrEmpty(txtNewPwd.Text) ||
                                      !string.IsNullOrEmpty(txtCfmPwd.Text);

                if (wantsPwdChange)
                {
                    if (!SecureHasher.Verify(txtCurPwd.Text, _currentUser.PasswordHash))
                    {
                        lblMsg.ForeColor = AppTheme.Danger;
                        lblMsg.Text = "Current password is incorrect.";
                        return;
                    }
                    if (txtNewPwd.Text.Length < 8)
                    {
                        lblMsg.ForeColor = AppTheme.Danger;
                        lblMsg.Text = "New password must be at least 8 characters.";
                        return;
                    }
                    if (txtNewPwd.Text != txtCfmPwd.Text)
                    {
                        lblMsg.ForeColor = AppTheme.Danger;
                        lblMsg.Text = "New passwords do not match.";
                        return;
                    }
                    newHash = SecureHasher.Hash(txtNewPwd.Text);
                }

                _db.UpdateUserProfile(_currentUser.Id, newName, newOffice, newHash);
                _currentUser.FullName   = newName;
                _currentUser.RoomNumber = newOffice;
                if (newHash != null) _currentUser.PasswordHash = newHash;

                LogAction("PROFILE_UPDATED", _currentUser.StudentId, wantsPwdChange ? "Updated profile and password." : "Updated profile details.");

                txtCurPwd.Text = "";
                txtNewPwd.Text = "";
                txtCfmPwd.Text = "";

                RefreshUserChrome();
                lblMsg.ForeColor = AppTheme.Success;
                lblMsg.Text = "Profile updated successfully.";
            };

            card.Controls.AddRange([
                lblInfo, lblName, txtName, lblOffice, txtOffice,
                sep, lblPwdHeading, lblCurPwd, txtCurPwd, lblNewPwd, txtNewPwd, lblCfmPwd, txtCfmPwd,
                lblMsg, btnSave
            ]);
            page.Controls.AddRange([title, sub, card]);

            void LayoutPage(object? s, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 120) return;

                title.Location = new Point(0, 0);
                sub.Location   = new Point(0, title.Bottom + 4);

                int cardW = Math.Min(680, w);
                card.SetBounds(0, sub.Bottom + 18, cardW, 470);
                var ca = card.DisplayRectangle;
                int fw = Math.Max(200, ca.Width);

                lblInfo.MaximumSize = new Size(fw, 0);
                lblInfo.Location    = new Point(ca.Left, ca.Top);

                int y = lblInfo.Bottom + 16;
                lblName.Location = new Point(ca.Left, y); y += 22;
                txtName.SetBounds(ca.Left, y, fw, 32); y += 44;

                lblOffice.Location = new Point(ca.Left, y); y += 22;
                txtOffice.SetBounds(ca.Left, y, fw, 32); y += 48;

                sep.SetBounds(ca.Left, y, fw, 1); y += 16;
                lblPwdHeading.Location = new Point(ca.Left, y); y += 30;

                lblCurPwd.Location = new Point(ca.Left, y); y += 22;
                txtCurPwd.SetBounds(ca.Left, y, fw, 32); y += 42;

                lblNewPwd.Location = new Point(ca.Left, y); y += 22;
                txtNewPwd.SetBounds(ca.Left, y, fw, 32); y += 42;

                lblCfmPwd.Location = new Point(ca.Left, y); y += 22;
                txtCfmPwd.SetBounds(ca.Left, y, fw, 32); y += 44;

                lblMsg.Location  = new Point(ca.Left, y);
                btnSave.Location = new Point(ca.Left, lblMsg.Bottom + 10);
                card.Height = btnSave.Bottom + card.Padding.Bottom;
                page.Height = card.Bottom + 12;
            }

            AttachContentPage(page, LayoutPage);
        }

        // =====================================================================
        // ADMIN ACTION CARD (DELEGATE, URGENCY, STATUS, REMARK, DELETE)
        // =====================================================================
        private sealed class ComplaintActionBundle
        {
            public SurfaceCard Card                  { get; init; } = null!;
            public Complaint?  SelectedComplaint     { get; set; }
            public Action<Complaint?> Bind           { get; init; } = null!;
            public Action             Layout         { get; init; } = null!;
            public Action             RefreshAssignees { get; init; } = null!;
        }

        private ComplaintActionBundle CreateAdminActionCard(Action onMutated)
        {
            var actionCard  = new SurfaceCard { Padding = new Padding(20, 12, 20, 12) };
            var lblSelected = AppTheme.TextLabel("Select a complaint row above to delegate, adjust urgency, update status, or delete.", AppTheme.FontHeading3, AppTheme.TextDark);
            var lblDetails  = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.TextMedium);

            var lblAssign = AppTheme.TextLabel("Delegate:", AppTheme.FontLabel, AppTheme.TextMedium);
            var cmbAssign = MakeFilterCombo([], 220);
            cmbAssign.Enabled = false;
            var btnAssign  = MakeCompactButton(AppTheme.GhostButton("Assign"), 36, 86);
            btnAssign.Enabled = false;

            var lblUrg = AppTheme.TextLabel("Urgency:", AppTheme.FontLabel, AppTheme.TextMedium);
            var cmbUrg = MakeFilterCombo(["Low", "Medium", "High", "Critical"], 108);
            cmbUrg.Enabled = false;
            var btnUrg     = MakeCompactButton(AppTheme.GhostButton("Set Urgency"), 36, 112);
            btnUrg.Enabled = false;

            var lblStatus = AppTheme.TextLabel("Status:", AppTheme.FontLabel, AppTheme.TextMedium);
            var cmbStatus = MakeFilterCombo(["Pending", "In Progress", "Resolved", "Rejected"], 125);
            cmbStatus.Enabled = false;

            var lblRemark = AppTheme.TextLabel("Directive / Remark:", AppTheme.FontLabel, AppTheme.TextMedium);
            var txtRemark = new TextBox
            {
                Font            = AppTheme.FontBody,
                BackColor       = AppTheme.Background,
                ForeColor       = AppTheme.TextDark,
                BorderStyle     = BorderStyle.FixedSingle,
                PlaceholderText = "Add admin directive, escalation reason, or status remark…",
                Enabled         = false
            };

            var btnSave    = MakeCompactButton(AppTheme.PrimaryButton("Save Status / Remark"), 38, 170);
            btnSave.Enabled = false;
            var btnDetails = MakeCompactButton(AppTheme.GhostButton("Full Details & Audit"), 38, 160);
            btnDetails.Enabled = false;
            var btnImg     = MakeCompactButton(AppTheme.GhostButton("🖼️ View Image"), 38, 128);
            btnImg.Enabled = false;
            var btnDelete  = MakeCompactButton(AppTheme.GhostButton("Delete Complaint"), 38, 148);
            btnDelete.Enabled = false;
            btnDelete.ForeColor = AppTheme.Danger;
            btnDelete.FlatAppearance.BorderColor = AppTheme.Danger;

            List<User> assigneeUsers = [];

            void RefreshAssignees()
            {
                assigneeUsers = _db.GetAllActiveAuthorities();
                cmbAssign.Items.Clear();
                foreach (var u in assigneeUsers)
                {
                    string tag  = u.Id == _currentUser.Id ? "You" : FormatRole(u.Role);
                    string area = string.IsNullOrWhiteSpace(u.RoomNumber) ? "" : $" — {u.RoomNumber}";
                    cmbAssign.Items.Add($"{u.FullName} ({tag}{area})");
                }
                if (cmbAssign.Items.Count > 0) cmbAssign.SelectedIndex = 0;
            }
            RefreshAssignees();

            actionCard.Controls.AddRange([
                lblSelected, lblDetails,
                lblAssign, cmbAssign, btnAssign,
                lblUrg, cmbUrg, btnUrg,
                lblStatus, cmbStatus,
                lblRemark, txtRemark,
                btnSave, btnDetails, btnImg, btnDelete
            ]);

            ComplaintActionBundle bundle = null!;

            void Bind(Complaint? comp)
            {
                bundle.SelectedComplaint = comp;
                if (comp is null)
                {
                    lblSelected.Text      = "Select a complaint row above to delegate, adjust urgency, update status, or delete.";
                    lblSelected.ForeColor = AppTheme.TextDark;
                    lblDetails.Text       = "";
                    cmbAssign.Enabled = btnAssign.Enabled = false;
                    cmbUrg.Enabled    = btnUrg.Enabled    = false;
                    cmbStatus.Enabled = txtRemark.Enabled = false;
                    txtRemark.Text    = "";
                    btnSave.Enabled   = btnDetails.Enabled = btnImg.Enabled = btnDelete.Enabled = false;
                    return;
                }

                string assigneeText = string.IsNullOrWhiteSpace(comp.AssignedToName) ? "Unassigned" : comp.AssignedToName;
                string emergTag     = comp.IsEmergency ? "  [EMERGENCY]" : (IsOverdue(comp) ? "  [OVERDUE]" : "");
                lblSelected.Text      = $"{comp.ComplaintNumber} — {comp.Title}{emergTag}";
                lblSelected.ForeColor = comp.IsEmergency ? AppTheme.Danger : (IsOverdue(comp) ? AppTheme.Warning : AppTheme.TextDark);
                lblDetails.Text =
                    $"Student: {comp.StudentName} ({FormatLocation(comp)})  ·  Category: {comp.Category}  ·  " +
                    $"Urgency: {comp.Urgency}  ·  Supporters: {comp.DuplicateCount}  ·  Assigned: {assigneeText}  ·  Age: {comp.HoursPending:F1}h";

                cmbUrg.SelectedIndex    = (int)comp.Urgency - 1;
                cmbStatus.SelectedIndex = (int)comp.Status;

                int idx = assigneeUsers.FindIndex(u => u.Id == comp.AssignedToId);
                if (idx >= 0) cmbAssign.SelectedIndex = idx;

                cmbAssign.Enabled = btnAssign.Enabled = assigneeUsers.Count > 0;
                cmbUrg.Enabled    = btnUrg.Enabled    = true;
                cmbStatus.Enabled = txtRemark.Enabled = true;
                btnSave.Enabled   = btnDetails.Enabled = btnDelete.Enabled = true;
                btnImg.Enabled    = comp.ImageData != null || !string.IsNullOrEmpty(comp.ImagePath);
            }

            btnAssign.Click += (_, _) =>
            {
                var comp = bundle.SelectedComplaint;
                if (comp is null || cmbAssign.SelectedIndex < 0 || cmbAssign.SelectedIndex >= assigneeUsers.Count) return;

                var target = assigneeUsers[cmbAssign.SelectedIndex];
                string note = txtRemark.Text.Trim();
                _db.AssignComplaintToUser(
                    comp.Id, target.Id, target.FullName, FormatRole(target.Role),
                    _currentUser.Id, _currentUser.FullName, RoleDisplayName,
                    string.IsNullOrWhiteSpace(note) ? null : note);
                LogAction("COMPLAINT_DELEGATED", comp.ComplaintNumber, $"Assigned to {target.FullName} ({FormatRole(target.Role)})");

                txtRemark.Text = "";
                onMutated();
                MessageBox.Show($"Complaint {comp.ComplaintNumber} assigned to {target.FullName}.", "Assigned", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            btnUrg.Click += (_, _) =>
            {
                var comp = bundle.SelectedComplaint;
                if (comp is null || cmbUrg.SelectedIndex < 0) return;

                var newUrg = (UrgencyLevel)(cmbUrg.SelectedIndex + 1);
                if (newUrg == comp.Urgency)
                {
                    MessageBox.Show("Select a different urgency level.", "No Change", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                _db.UpdateComplaintUrgency(comp.Id, newUrg, _currentUser.Id, _currentUser.FullName, RoleDisplayName,
                    string.IsNullOrWhiteSpace(txtRemark.Text) ? null : txtRemark.Text.Trim());
                LogAction("URGENCY_CHANGED", comp.ComplaintNumber, $"{comp.Urgency} → {newUrg}");

                txtRemark.Text = "";
                onMutated();
                MessageBox.Show($"Complaint {comp.ComplaintNumber} urgency updated to {newUrg}.", "Urgency Updated", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            btnSave.Click += (_, _) =>
            {
                var comp = bundle.SelectedComplaint;
                if (comp is null) return;

                var newStatus = (ComplaintStatus)cmbStatus.SelectedIndex;
                string remark = txtRemark.Text.Trim();

                if (newStatus == comp.Status && string.IsNullOrWhiteSpace(remark))
                {
                    MessageBox.Show("Change status or enter a directive/remark before saving.", "Nothing to Update", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                if (newStatus == comp.Status)
                    _db.AddComplaintRemark(comp.Id, _currentUser.Id, _currentUser.FullName, RoleDisplayName, remark, newStatus);
                else
                    _db.UpdateComplaintWithRemark(comp.Id, newStatus, _currentUser.Id, _currentUser.FullName, RoleDisplayName, remark, assignIfUnassigned: false);

                LogAction("COMPLAINT_UPDATED", comp.ComplaintNumber, $"Status: {AppTheme.StatusLabel(newStatus)}" + (string.IsNullOrWhiteSpace(remark) ? "" : $" | {remark}"));

                txtRemark.Text = "";
                onMutated();
                MessageBox.Show($"Complaint {comp.ComplaintNumber} updated.", "Saved", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            btnDetails.Click += (_, _) =>
            {
                if (bundle.SelectedComplaint != null)
                    ShowComplaintDetailsDialog(bundle.SelectedComplaint);
            };

            btnImg.Click += (_, _) =>
            {
                if (bundle.SelectedComplaint != null)
                    ShowImageViewer(bundle.SelectedComplaint);
            };

            btnDelete.Click += (_, _) =>
            {
                var comp = bundle.SelectedComplaint;
                if (comp is null) return;

                if (MessageBox.Show(
                    $"Permanently delete complaint {comp.ComplaintNumber} (\"{comp.Title}\") and all linked supporters/remarks?\n\nThis action cannot be undone.",
                    "Confirm Permanent Deletion",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;

                _db.DeleteComplaint(comp.Id);
                LogAction("COMPLAINT_DELETED", comp.ComplaintNumber, $"Deleted '{comp.Title}' (Student: {comp.StudentName}, Category: {comp.Category}).");
                bundle.SelectedComplaint = null;
                onMutated();
                MessageBox.Show($"Complaint {comp.ComplaintNumber} deleted permanently.", "Deleted", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            void Layout()
            {
                var p = actionCard.Padding;
                int innerW = Math.Max(200, actionCard.Width - p.Horizontal);

                lblSelected.MaximumSize = new Size(innerW, 0);
                lblDetails.MaximumSize  = new Size(innerW, 0);
                lblSelected.Location    = new Point(p.Left, p.Top);
                lblDetails.Location     = new Point(p.Left, lblSelected.Bottom + 4);

                int row1Y = lblDetails.Bottom + 10;
                int row1H = Math.Max(btnAssign.Height, cmbAssign.Height);
                lblAssign.Location = new Point(p.Left, row1Y + (row1H - lblAssign.Height) / 2);
                cmbAssign.Location = new Point(lblAssign.Right + 6, row1Y + (row1H - cmbAssign.Height) / 2);
                btnAssign.Location = new Point(cmbAssign.Right + 6, row1Y + (row1H - btnAssign.Height) / 2);

                int urgX = btnAssign.Right + 16;
                int urgY = row1Y;
                if (urgX + lblUrg.Width + 6 + cmbUrg.Width + 6 + btnUrg.Width > actionCard.Width - p.Right)
                {
                    urgX = p.Left;
                    urgY = row1Y + row1H + 8;
                }
                lblUrg.Location = new Point(urgX, urgY + (row1H - lblUrg.Height) / 2);
                cmbUrg.Location = new Point(lblUrg.Right + 6, urgY + (row1H - cmbUrg.Height) / 2);
                btnUrg.Location = new Point(cmbUrg.Right + 6, urgY + (row1H - btnUrg.Height) / 2);

                int row2Y = urgY + row1H + 10;
                int inputH = Math.Max(30, txtRemark.PreferredHeight);
                int row2H = Math.Max(inputH, cmbStatus.Height);
                lblStatus.Location = new Point(p.Left, row2Y + (row2H - lblStatus.Height) / 2);
                cmbStatus.Location = new Point(lblStatus.Right + 6, row2Y + (row2H - cmbStatus.Height) / 2);
                lblRemark.Location = new Point(cmbStatus.Right + 14, row2Y + (row2H - lblRemark.Height) / 2);
                int rw = Math.Max(140, actionCard.Width - p.Right - lblRemark.Right - 8);
                txtRemark.SetBounds(lblRemark.Right + 6, row2Y + (row2H - inputH) / 2, rw, inputH);

                int row3Y = row2Y + row2H + 12;
                int bx = p.Left;
                Button[] leftBtns = [btnSave, btnDetails, btnImg];
                foreach (var b in leftBtns)
                {
                    if (bx > p.Left && bx + b.Width > actionCard.Width - p.Right)
                    {
                        bx = p.Left;
                        row3Y += b.Height + 8;
                    }
                    b.Location = new Point(bx, row3Y);
                    bx += b.Width + 10;
                }
                if (bx + btnDelete.Width > actionCard.Width - p.Right)
                {
                    row3Y += btnSave.Height + 8;
                    btnDelete.Location = new Point(p.Left, row3Y);
                }
                else
                {
                    btnDelete.Location = new Point(Math.Max(bx, actionCard.Width - p.Right - btnDelete.Width), row3Y);
                }

                int neededH = Math.Max(btnSave.Bottom, btnDelete.Bottom) + p.Bottom + 4;
                if (actionCard.Height != neededH) actionCard.Height = neededH;
            }

            bundle = new ComplaintActionBundle
            {
                Card             = actionCard,
                Bind             = Bind,
                Layout           = Layout,
                RefreshAssignees = RefreshAssignees
            };
            return bundle;
        }

        // =====================================================================
        // CUSTOM GDI+ BAR CHART HELPERS
        // =====================================================================
        private sealed record BarItem(string Label, int Value, double Percent, Color Color, string RightText);

        private static BarItem MakeBar(string label, int value, int total, Color color)
        {
            double pct = total == 0 ? 0 : value * 100.0 / total;
            return new BarItem(label, value, pct, color, $"{value} ({pct:F0}%)");
        }

        private static SurfaceCard BuildBarChartCard(string titleText, string subtitleText, List<BarItem> items)
        {
            var card = new SurfaceCard { Padding = new Padding(18, 14, 18, 14) };
            var lblT = AppTheme.TextLabel(titleText, AppTheme.FontHeading3, AppTheme.TextDark);
            var lblS = AppTheme.TextLabel(subtitleText, AppTheme.FontBodySmall, AppTheme.TextLight);

            var canvas = new Panel { BackColor = Color.Transparent };
            canvas.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;

                if (items.Count == 0)
                {
                    TextRenderer.DrawText(g, "No data available yet.", AppTheme.FontBodySmall,
                        canvas.ClientRectangle, AppTheme.TextLight,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    return;
                }

                int maxLblMeasured = items.Max(it => TextRenderer.MeasureText(g, it.Label, AppTheme.FontBodySmall).Width);
                int maxValMeasured = items.Max(it => TextRenderer.MeasureText(g, it.RightText, AppTheme.FontCaption).Width);
                int lblW   = Math.Min(Math.Max(120, maxLblMeasured + 12), Math.Max(120, canvas.Width / 2));
                int valW   = Math.Min(Math.Max(78, maxValMeasured + 10), Math.Max(78, canvas.Width / 3));
                int rowH   = Math.Min(36, Math.Max(24, canvas.Height / Math.Max(1, items.Count)));
                int barX   = lblW + 10;
                int barMax = Math.Max(36, canvas.Width - barX - valW - 10);

                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    int y    = i * rowH + 2;

                    var lRect = new Rectangle(0, y, lblW, rowH - 4);
                    TextRenderer.DrawText(g, item.Label, AppTheme.FontBodySmall, lRect, AppTheme.TextDark,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

                    var bgRect = new Rectangle(barX, y + (rowH - 14) / 2, barMax, 12);
                    using (var bgBrush = new SolidBrush(ColorTranslator.FromHtml("#E6EFEC")))
                    using (var bgPath = AppTheme.RoundedRectangle(bgRect, 6))
                        g.FillPath(bgBrush, bgPath);

                    int fillW = item.Percent <= 0 ? 0 : Math.Max(8, (int)(barMax * Math.Min(100.0, item.Percent) / 100.0));
                    if (fillW > 0)
                    {
                        var fgRect = new Rectangle(barX, bgRect.Y, fillW, bgRect.Height);
                        using var fgBrush = new SolidBrush(item.Color);
                        using var fgPath = AppTheme.RoundedRectangle(fgRect, 6);
                        g.FillPath(fgBrush, fgPath);
                    }

                    var vRect = new Rectangle(barX + barMax + 8, y, valW, rowH - 4);
                    TextRenderer.DrawText(g, item.RightText, AppTheme.FontCaption, vRect, AppTheme.TextMedium,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                }
            };

            card.Controls.AddRange([lblT, lblS, canvas]);
            card.Resize += (_, _) =>
            {
                var a = card.DisplayRectangle;
                lblT.Location = new Point(a.Left, a.Top);
                lblS.Location = new Point(a.Left, lblT.Bottom + 2);
                int top = lblS.Bottom + 10;
                canvas.SetBounds(a.Left, top, a.Width, Math.Max(40, a.Bottom - top));
                canvas.Invalidate();
            };
            return card;
        }

        // =====================================================================
        // CSV EXPORT HELPERS
        // =====================================================================
        private static string CsvEscape(string? val)
        {
            if (string.IsNullOrEmpty(val)) return "";
            string clean = val.Replace("\r", " ").Replace("\n", " ");
            if (clean.Contains(',') || clean.Contains('"'))
                return $"\"{clean.Replace("\"", "\"\"")}\"";
            return clean;
        }

        private void ExportUsersCsv(List<User> rows)
        {
            using var sfd = new SaveFileDialog
            {
                Filter   = "CSV files (*.csv)|*.csv",
                FileName = $"resolvehub_users_{DateTime.Now:yyyyMMdd}.csv",
                Title    = "Export Users CSV"
            };
            if (sfd.ShowDialog(this) != DialogResult.OK) return;

            var sb = new StringBuilder();
            sb.AppendLine("Id,FullName,Role,StaffOrStudentID,Email,Hostel,FloorOrRoom,Active,CreatedAt");
            foreach (var u in rows)
            {
                sb.AppendLine(string.Join(",",
                    u.Id,
                    CsvEscape(u.FullName),
                    CsvEscape(FormatRole(u.Role)),
                    CsvEscape(u.StudentId),
                    CsvEscape(u.Email),
                    CsvEscape(u.HostelName),
                    CsvEscape(u.RoomNumber),
                    u.IsActive ? "Yes" : "No",
                    CsvEscape(u.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"))));
            }

            File.WriteAllText(sfd.FileName, sb.ToString(), Encoding.UTF8);
            LogAction("EXPORT_USERS", Path.GetFileName(sfd.FileName), $"Exported {rows.Count} user(s).");
            MessageBox.Show($"Exported {rows.Count} user(s) to:\n{sfd.FileName}", "Export Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ExportComplaintsCsv(List<Complaint> rows, string defaultFileName)
        {
            using var sfd = new SaveFileDialog
            {
                Filter   = "CSV files (*.csv)|*.csv",
                FileName = defaultFileName,
                Title    = "Export Complaints CSV"
            };
            if (sfd.ShowDialog(this) != DialogResult.OK) return;

            var sb = new StringBuilder();
            sb.AppendLine("ComplaintNumber,Title,Student,Floor,Room,Category,Urgency,PriorityScore,Supporters,AssignedTo,Status,CreatedAt,HoursPending");
            foreach (var c in rows)
            {
                sb.AppendLine(string.Join(",",
                    CsvEscape(c.ComplaintNumber),
                    CsvEscape(c.Title),
                    CsvEscape(c.StudentName),
                    CsvEscape(ResolveFloorBucket(c)),
                    CsvEscape(c.RoomNumber),
                    CsvEscape(c.Category),
                    CsvEscape(c.Urgency.ToString()),
                    c.Priority.ToString("F1"),
                    c.DuplicateCount,
                    CsvEscape(string.IsNullOrWhiteSpace(c.AssignedToName) ? "Unassigned" : c.AssignedToName),
                    CsvEscape(AppTheme.StatusLabel(c.Status)),
                    CsvEscape(c.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm")),
                    c.HoursPending.ToString("F1")));
            }

            File.WriteAllText(sfd.FileName, sb.ToString(), Encoding.UTF8);
            LogAction("EXPORT_COMPLAINTS", Path.GetFileName(sfd.FileName), $"Exported {rows.Count} complaint(s).");
            MessageBox.Show($"Exported {rows.Count} complaint(s) to:\n{sfd.FileName}", "Export Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ExportSystemReportCsv()
        {
            using var sfd = new SaveFileDialog
            {
                Filter   = "CSV files (*.csv)|*.csv",
                FileName = $"resolvehub_admin_report_{DateTime.Now:yyyyMMdd}.csv",
                Title    = "Export Full System Report"
            };
            if (sfd.ShowDialog(this) != DialogResult.OK) return;

            var ordered  = GetOrderedComplaints();
            int total    = ordered.Count;
            int resolved = ordered.Count(c => c.Status == ComplaintStatus.Resolved);

            var sb = new StringBuilder();
            sb.AppendLine("Resolve Hub Full System Report");
            sb.AppendLine($"Generated By,{CsvEscape(_currentUser.FullName)} ({RoleDisplayName})");
            sb.AppendLine($"Generated At,{DateTime.Now:yyyy-MM-dd HH:mm}");
            sb.AppendLine();
            sb.AppendLine("Metric,Value");
            sb.AppendLine($"Total Users,{_allUsers.Count}");
            sb.AppendLine($"Active Users,{_allUsers.Count(u => u.IsActive)}");
            sb.AppendLine($"Total Complaints,{total}");
            sb.AppendLine($"Open Complaints,{ordered.Count(IsOpen)}");
            sb.AppendLine($"Resolved Complaints,{resolved}");
            sb.AppendLine($"Active Emergencies,{ordered.Count(c => c.IsEmergency && IsOpen(c))}");
            sb.AppendLine($"Resolution Rate,{(total == 0 ? 0 : resolved * 100.0 / total):F1}%");
            sb.AppendLine($"Database Size,{FormatBytes(_dbStats.DatabaseSizeBytes)}");
            sb.AppendLine($"Uploads Storage,{_dbStats.UploadsFileCount} files ({FormatBytes(_dbStats.UploadsSizeBytes)})");
            sb.AppendLine();
            sb.AppendLine("Authority Performance");
            sb.AppendLine("Name,Role,StaffID,Assignment,Active,AssignedTotal,AssignedOpen,AssignedResolved,Remarks");
            foreach (var st in _authorities)
            {
                sb.AppendLine(string.Join(",",
                    CsvEscape(st.FullName),
                    CsvEscape(FormatRole(st.Role)),
                    CsvEscape(st.StaffId),
                    CsvEscape(st.Assignment),
                    st.IsActive ? "Yes" : "No",
                    st.AssignedTotal,
                    st.AssignedActive,
                    st.AssignedResolved,
                    st.RemarksCount));
            }
            sb.AppendLine();
            sb.AppendLine("Complaints Ledger");
            sb.AppendLine("ComplaintNumber,Title,Student,Floor,Room,Category,Urgency,PriorityScore,Supporters,AssignedTo,Status,CreatedAt,HoursPending");
            foreach (var c in ordered)
            {
                sb.AppendLine(string.Join(",",
                    CsvEscape(c.ComplaintNumber),
                    CsvEscape(c.Title),
                    CsvEscape(c.StudentName),
                    CsvEscape(ResolveFloorBucket(c)),
                    CsvEscape(c.RoomNumber),
                    CsvEscape(c.Category),
                    CsvEscape(c.Urgency.ToString()),
                    c.Priority.ToString("F1"),
                    c.DuplicateCount,
                    CsvEscape(string.IsNullOrWhiteSpace(c.AssignedToName) ? "Unassigned" : c.AssignedToName),
                    CsvEscape(AppTheme.StatusLabel(c.Status)),
                    CsvEscape(c.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm")),
                    c.HoursPending.ToString("F1")));
            }

            File.WriteAllText(sfd.FileName, sb.ToString(), Encoding.UTF8);
            LogAction("EXPORT_SYSTEM_REPORT", Path.GetFileName(sfd.FileName), "Generated full Admin system CSV report.");
            MessageBox.Show($"System report saved to:\n{sfd.FileName}", "Report Exported", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // =====================================================================
        // GRIDS, DETAILS DIALOG & IMAGE VIEWER
        // =====================================================================
        private DataGridView CreateBaseGrid()
        {
            var grid = new DataGridView
            {
                BackgroundColor           = AppTheme.Surface,
                BorderStyle               = BorderStyle.None,
                GridColor                 = AppTheme.Border,
                RowHeadersVisible         = false,
                AllowUserToAddRows        = false,
                AllowUserToDeleteRows     = false,
                AllowUserToResizeRows     = false,
                ReadOnly                  = true,
                MultiSelect               = false,
                SelectionMode             = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode       = DataGridViewAutoSizeColumnsMode.Fill,
                EnableHeadersVisualStyles = false,
                CellBorderStyle           = DataGridViewCellBorderStyle.SingleHorizontal,
                Font                      = AppTheme.FontBodySmall
            };
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = ColorTranslator.FromHtml("#EEF4F2"),
                ForeColor = AppTheme.TextDark,
                Font      = _boldFont,
                Padding   = new Padding(6, 0, 6, 0)
            };
            grid.ColumnHeadersHeight = 36;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.RowTemplate.Height = 36;
            grid.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor          = AppTheme.Surface,
                ForeColor          = AppTheme.TextDark,
                SelectionBackColor = ColorTranslator.FromHtml("#DDF0EC"),
                SelectionForeColor = AppTheme.TextDark,
                Padding            = new Padding(6, 0, 6, 0)
            };
            return grid;
        }

        private DataGridView BuildComplaintsGrid(List<Complaint> source, int? limit, bool highlightEmergency)
        {
            var grid = CreateBaseGrid();
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colNum",      HeaderText = "ID",        FillWeight = 9  });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colTitle",    HeaderText = "Title",     FillWeight = 20 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStudent",  HeaderText = "Student",   FillWeight = 13 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colLoc",      HeaderText = "Location",  FillWeight = 12 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colCat",      HeaderText = "Category",  FillWeight = 11 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colPriority", HeaderText = "Priority",  FillWeight = 10 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colDate",     HeaderText = "Submitted", FillWeight = 10 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colAssign",   HeaderText = "Assigned",  FillWeight = 11 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStatus",   HeaderText = "Status",    FillWeight = 9  });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colImg",      HeaderText = "Image",     FillWeight = 7  });

            grid.CellFormatting += (_, e) =>
            {
                if (e.RowIndex < 0 || e.CellStyle == null) return;
                string id = grid.Rows[e.RowIndex].Cells[0].Value?.ToString() ?? "";
                var comp = _allComplaints.FirstOrDefault(c => c.ComplaintNumber == id);

                if (highlightEmergency && comp != null && comp.IsEmergency && IsOpen(comp))
                    e.CellStyle.BackColor = ColorTranslator.FromHtml("#FFF1F1");

                if (e.ColumnIndex == 5 && comp != null && comp.IsEmergency)
                {
                    e.CellStyle.Font      = _boldFont;
                    e.CellStyle.ForeColor = AppTheme.Danger;
                }

                if (e.ColumnIndex == 8 && e.Value is string status)
                {
                    e.CellStyle.Font      = _boldFont;
                    e.CellStyle.ForeColor = status switch
                    {
                        "Pending"     => AppTheme.Pending,
                        "In Progress" => AppTheme.InProgress,
                        "Resolved"    => AppTheme.Resolved,
                        "Rejected"    => AppTheme.Danger,
                        _             => AppTheme.TextMedium
                    };
                }

                if (e.ColumnIndex == 9 && e.Value is string imgText)
                {
                    e.CellStyle.ForeColor = imgText.Contains("View") ? AppTheme.Primary : AppTheme.TextLight;
                    if (imgText.Contains("View")) e.CellStyle.Font = _boldFont;
                }
            };

            grid.CellClick += (_, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == 9)
                {
                    string id = grid.Rows[e.RowIndex].Cells[0].Value?.ToString() ?? "";
                    var comp = _allComplaints.FirstOrDefault(c => c.ComplaintNumber == id);
                    if (comp != null && (comp.ImageData != null || !string.IsNullOrEmpty(comp.ImagePath)))
                        ShowImageViewer(comp);
                }
            };

            grid.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex < 0) return;
                string id = grid.Rows[e.RowIndex].Cells[0].Value?.ToString() ?? "";
                var comp = _allComplaints.FirstOrDefault(c => c.ComplaintNumber == id);
                if (comp != null) ShowComplaintDetailsDialog(comp);
            };

            PopulateComplaintsGrid(grid, source, limit);
            return grid;
        }

        private static void PopulateComplaintsGrid(DataGridView grid, List<Complaint> source, int? limit)
        {
            grid.Rows.Clear();
            IEnumerable<Complaint> rows = limit is int max && source.Count > max
                ? source.GetRange(0, max)
                : source;

            foreach (var c in rows)
            {
                string prio   = c.IsEmergency ? $"Critical ({c.Priority:F0})" : $"{c.Urgency} ({c.Priority:F0})";
                string assign = string.IsNullOrWhiteSpace(c.AssignedToName) ? "Unassigned" : c.AssignedToName;
                string img    = (c.ImageData != null || !string.IsNullOrEmpty(c.ImagePath)) ? "🖼️ View" : "—";

                grid.Rows.Add(
                    c.ComplaintNumber,
                    c.Title,
                    c.StudentName,
                    FormatLocation(c),
                    c.Category,
                    prio,
                    c.CreatedAt.ToLocalTime().ToString("dd MMM yyyy"),
                    assign,
                    AppTheme.StatusLabel(c.Status),
                    img);
            }
        }

        private void ShowComplaintDetailsDialog(Complaint complaint)
        {
            var remarks = _db.GetComplaintRemarks(complaint.Id);

            using var dlg = new Form
            {
                Text            = $"{complaint.ComplaintNumber} — Full Details & Audit Trail",
                Size            = new Size(760, 650),
                MinimumSize     = new Size(600, 480),
                StartPosition   = FormStartPosition.CenterParent,
                BackColor       = AppTheme.Background,
                FormBorderStyle = FormBorderStyle.Sizable,
                ShowIcon        = false
            };

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20) };
            var stack  = new FlowLayoutPanel
            {
                Dock          = DockStyle.Top,
                FlowDirection = FlowDirection.TopDown,
                WrapContents  = false,
                AutoSize      = true,
                AutoSizeMode  = AutoSizeMode.GrowAndShrink
            };

            var infoCard = new SurfaceCard { Width = 690, Padding = new Padding(20), AutoSize = true, Margin = new Padding(0, 0, 0, 14) };
            var lblT = AppTheme.TextLabel($"{complaint.ComplaintNumber} — {complaint.Title}", AppTheme.FontHeading2, complaint.IsEmergency ? AppTheme.Danger : AppTheme.TextDark);
            lblT.Location = new Point(20, 16);
            lblT.MaximumSize = new Size(640, 0);

            string details =
                $"Status: {AppTheme.StatusLabel(complaint.Status)}   ·   Urgency: {complaint.Urgency}   ·   Priority Score: {complaint.Priority:F1}\n" +
                $"Category: {complaint.Category}   ·   Location: {FormatLocation(complaint)}   ·   Supporters: {complaint.DuplicateCount}\n" +
                $"Submitted By: {complaint.StudentName}   ·   Assigned To: {(string.IsNullOrWhiteSpace(complaint.AssignedToName) ? "Unassigned" : complaint.AssignedToName)}\n" +
                $"Created: {complaint.CreatedAt.ToLocalTime():dd MMM yyyy HH:mm}   ·   Age: {complaint.HoursPending:F1} hrs\n\n" +
                $"Description:\n{(string.IsNullOrWhiteSpace(complaint.Description) ? "No description provided." : complaint.Description)}";

            var lblBody = AppTheme.TextLabel(details, AppTheme.FontBody, AppTheme.TextDark);
            lblBody.MaximumSize = new Size(640, 0);
            lblBody.Location = new Point(20, lblT.Bottom + 10);

            infoCard.Controls.Add(lblT);
            infoCard.Controls.Add(lblBody);
            int infoBottom = lblBody.Bottom + 16;

            if (complaint.ImageData != null || !string.IsNullOrEmpty(complaint.ImagePath))
            {
                var btnImg = MakeCompactButton(AppTheme.GhostButton("🖼️ View Attached Evidence Image"), 38, 220);
                btnImg.Location = new Point(20, infoBottom);
                btnImg.Click += (_, _) => ShowImageViewer(complaint);
                infoCard.Controls.Add(btnImg);
                infoBottom = btnImg.Bottom + 16;
            }
            infoCard.Height = infoBottom;
            stack.Controls.Add(infoCard);

            var remHeader = AppTheme.TextLabel($"Audit Trail & Remarks ({remarks.Count})", AppTheme.FontHeading3, AppTheme.TextDark);
            remHeader.Margin = new Padding(4, 0, 0, 8);
            stack.Controls.Add(remHeader);

            if (remarks.Count == 0)
            {
                var empty = AppTheme.TextLabel("No remarks or delegation entries recorded yet.", AppTheme.FontBodySmall, AppTheme.TextLight);
                empty.Margin = new Padding(4, 0, 0, 8);
                stack.Controls.Add(empty);
            }
            else
            {
                foreach (var r in remarks)
                {
                    var rc = new SurfaceCard { Width = 690, Padding = new Padding(16, 12, 16, 12), Margin = new Padding(0, 0, 0, 8) };
                    var meta = AppTheme.TextLabel(
                        $"{r.AuthorName} ({r.AuthorRole})  ·  {r.CreatedAt.ToLocalTime():dd MMM yyyy HH:mm}" +
                        (r.StatusSnapshot.HasValue ? $"  ·  [{AppTheme.StatusLabel(r.StatusSnapshot.Value)}]" : ""),
                        AppTheme.FontCaption, AppTheme.Primary);
                    meta.Location = new Point(16, 10);
                    meta.MaximumSize = new Size(650, 0);

                    var text = AppTheme.TextLabel(r.Remark, AppTheme.FontBodySmall, AppTheme.TextDark);
                    text.Location = new Point(16, meta.Bottom + 4);
                    text.MaximumSize = new Size(650, 0);

                    rc.Controls.Add(meta);
                    rc.Controls.Add(text);
                    rc.Height = text.Bottom + 12;
                    stack.Controls.Add(rc);
                }
            }

            scroll.Controls.Add(stack);
            dlg.Controls.Add(scroll);
            dlg.ShowDialog(this);
        }

        private void ShowImageViewer(Complaint complaint)
        {
            Image? img = null;
            try
            {
                if (complaint.ImageData is { Length: > 0 })
                {
                    using var ms = new MemoryStream(complaint.ImageData);
                    img = Image.FromStream(ms);
                }
                else if (!string.IsNullOrEmpty(complaint.ImagePath) && File.Exists(complaint.ImagePath))
                {
                    img = Image.FromFile(complaint.ImagePath);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not load image: {ex.Message}", "Image Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (img is null)
            {
                MessageBox.Show("No image file found for this complaint.", "No Image", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (img)
            using (var viewer = new Form
            {
                Text            = $"{complaint.ComplaintNumber} — Attached Evidence",
                Size            = new Size(820, 620),
                StartPosition   = FormStartPosition.CenterParent,
                BackColor       = AppTheme.Secondary,
                FormBorderStyle = FormBorderStyle.Sizable,
                ShowIcon        = false
            })
            {
                var pic = new PictureBox
                {
                    Dock      = DockStyle.Fill,
                    Image     = img,
                    SizeMode  = PictureBoxSizeMode.Zoom,
                    BackColor = AppTheme.Secondary
                };
                viewer.Controls.Add(pic);
                viewer.ShowDialog(this);
            }
        }

        // =====================================================================
        // SMALL UI FACTORIES
        // =====================================================================
        private static SurfaceCard MakeStatCard(string caption, string glyph, Color accent, string value)
        {
            var card = new SurfaceCard { Accent = accent, Padding = new Padding(16, 14, 16, 12) };
            var icon = AppTheme.GlyphLabel(glyph, 14f, accent);
            var cap  = AppTheme.TextLabel(caption, AppTheme.FontBodySmall, AppTheme.TextMedium);
            var val  = AppTheme.TextLabel(value, AppTheme.FontStat, AppTheme.TextDark);
            val.Tag = "statValue";

            card.Controls.AddRange([icon, cap, val]);
            card.Resize += (_, _) =>
            {
                var a = card.DisplayRectangle;
                icon.Location   = new Point(Math.Max(a.Left, a.Right - icon.Width), a.Top + 2);
                cap.MaximumSize = new Size(Math.Max(60, icon.Left - a.Left - 8), 0);
                cap.Location    = new Point(a.Left, a.Top + 4);
                val.Location    = new Point(a.Left, Math.Max(cap.Bottom + 4, a.Bottom - val.Height - 2));
            };
            return card;
        }

        private static void UpdateStatCardValue(SurfaceCard card, string value)
        {
            var lbl = card.Controls.OfType<Label>().FirstOrDefault(l => l.Tag as string == "statValue");
            if (lbl != null) lbl.Text = value;
        }

        private static Button MakeCompactButton(Button btn, int height = 38, int minWidth = 96)
        {
            btn.AutoSize    = true;
            btn.Height      = height;
            btn.MinimumSize = new Size(minWidth, height);
            btn.Padding     = new Padding(12, 4, 12, 4);
            btn.UseMnemonic = false;
            return btn;
        }

        private static ComboBox MakeFilterCombo(string[] items, int width)
        {
            var cb = new ComboBox
            {
                Width         = width,
                Font          = AppTheme.FontBodySmall,
                BackColor     = AppTheme.Surface,
                ForeColor     = AppTheme.TextDark,
                FlatStyle     = FlatStyle.Flat,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            cb.Items.AddRange(items);
            if (cb.Items.Count > 0) cb.SelectedIndex = 0;
            return cb;
        }

        private static LinkLabel MakeLink(string text, Color color, Action onClick)
        {
            var ll = new LinkLabel
            {
                Text            = text,
                AutoSize        = true,
                Font            = AppTheme.FontBody,
                LinkColor       = color,
                ActiveLinkColor = AppTheme.PrimaryDark,
                LinkBehavior    = LinkBehavior.HoverUnderline,
                BackColor       = Color.Transparent
            };
            ll.LinkClicked += (_, _) => onClick();
            return ll;
        }

        private static Panel BuildEmptyState(string heading, string description)
        {
            var p = new Panel { BackColor = Color.Transparent };
            var h = AppTheme.TextLabel(heading, AppTheme.FontHeading3, AppTheme.TextDark);
            var d = AppTheme.TextLabel(description, AppTheme.FontBodySmall, AppTheme.TextLight);
            p.Controls.Add(h);
            p.Controls.Add(d);
            p.Resize += (_, _) =>
            {
                d.MaximumSize = new Size(Math.Max(160, p.Width - 40), 0);
                h.Location = new Point(Math.Max(0, (p.Width - h.Width) / 2), Math.Max(20, (p.Height - h.Height - d.Height) / 2));
                d.Location = new Point(Math.Max(0, (p.Width - d.Width) / 2), h.Bottom + 6);
            };
            return p;
        }
    }
}
