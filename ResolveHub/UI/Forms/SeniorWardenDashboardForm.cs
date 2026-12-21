using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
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
    public sealed class SeniorWardenDashboardForm : Form
    {
        private const string RoleDisplayName = "Senior Warden";

        public event EventHandler? LoggedOut;

        private readonly DatabaseService _db;
        private readonly User            _currentUser;
        private readonly LocalTcpServer  _server = new();
        private readonly Font            _boldFont;

        private ComplaintEngine       _engine        = new();
        private List<Complaint>       _allComplaints = [];
        private List<ComplaintRemark> _allRemarks    = [];
        private List<StudentSummary>  _students      = [];
        private List<StaffSummary>    _staffSummary  = [];
        private List<User>            _activeStaff   = [];
        private bool                  _isLoggingOut  = false;
        private bool                  _resourcesDisposed = false;

        private Panel _contentArea   = null!;
        private Panel _activeSideBtn = null!;
        private Panel _navDashboard  = null!;
        private Panel _navComplaints = null!;
        private Panel _navEscalation = null!;
        private Panel _navStaff      = null!;
        private Panel _navAnalytics  = null!;
        private Panel _navStudents   = null!;
        private Panel _navAudit      = null!;
        private Panel _navProfile    = null!;

        private Label _topWhoLabel       = null!;
        private Label _sidebarUserName   = null!;
        private Label _sidebarUserMeta   = null!;
        private Label _escalationNavText = null!;

        private string? _pendingAssigneeFilter;
        private string? _pendingSearchFilter;

        public SeniorWardenDashboardForm(DatabaseService db, User user)
        {
            _db          = db   ?? throw new ArgumentNullException(nameof(db));
            _currentUser = user ?? throw new ArgumentNullException(nameof(user));
            _boldFont    = new Font(AppTheme.FontBody, FontStyle.Bold);

            ReloadData();
            InitializeComponent();

            try
            {
                _server.Start();
            }
            catch
            {
            }
        }

        private void ReloadData()
        {
            _engine        = new ComplaintEngine();
            _allComplaints = _db.GetComplaintsForHostel(_currentUser.HostelName);
            foreach (var c in _allComplaints)
                _engine.Ingest(c);

            _allRemarks   = _db.GetAllComplaintRemarksForHostel(_currentUser.HostelName);
            _students     = _db.GetAllStudentsInHostel(_currentUser.HostelName);
            _staffSummary = _db.GetStaffWorkloadSummaries(_currentUser.HostelName);
            _activeStaff  = _db.GetAllStaffForHostel(_currentUser.HostelName, includeInactive: false);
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
            _                      => "Student"
        };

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
            Text            = $"Resolve Hub — Senior Warden Dashboard ({_currentUser.HostelName})";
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
            _navDashboard  = AddNavItem(nav, AppTheme.IconHome,     "Overview",          ShowDashboard, true);
            _navComplaints = AddNavItem(nav, AppTheme.IconList,     "All Complaints",    ShowAllComplaints);
            _navEscalation = AddNavItem(nav, AppTheme.IconBell,     "Emergencies & SLA", ShowEscalations);
            _navStaff      = AddNavItem(nav, AppTheme.IconContact,  "Staff Supervision", ShowStaffSupervision);
            _navAnalytics  = AddNavItem(nav, AppTheme.IconStack,    "Analytics",         ShowAnalytics);
            _navStudents   = AddNavItem(nav, AppTheme.IconEdit,     "Students",          ShowStudentDirectory);
            _navAudit      = AddNavItem(nav, AppTheme.IconCalendar, "Audit & History",   ShowAuditAndHistory);
            _navProfile    = AddNavItem(nav, AppTheme.IconWrench,   "Profile",           ShowProfile);

            _escalationNavText = _navEscalation.Controls.OfType<Label>().First(l => l.Tag as string == "text");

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
                Text      = "Resolve Hub",
                Font      = new Font("Segoe UI", 15f, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize  = false,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent
            };
            brand.Controls.Add(name);
            brand.Paint += (_, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                int size = 36;
                var rect = new Rectangle(20, (brand.Height - size) / 2, size, size);
                using var brush = new SolidBrush(AppTheme.Primary);
                e.Graphics.FillEllipse(brush, rect);
                using var markFont = new Font("Segoe UI", 14f, FontStyle.Bold);
                TextRenderer.DrawText(e.Graphics, "R", markFont, rect, Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            };
            brand.Resize += (_, _) =>
            {
                int row = Math.Max(name.Font.Height + 8, 36);
                name.SetBounds(64, (brand.Height - row) / 2, Math.Max(40, brand.Width - 76), row);
            };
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
                Text      = FormatTopBarWho(),
                Font      = AppTheme.FontBody,
                ForeColor = AppTheme.TextMedium,
                AutoSize  = false,
                Dock      = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };
            var version = new Label
            {
                Text      = $"Resolve Hub   |   Version {AppSettings.AppVersion}",
                Font      = AppTheme.FontBodySmall,
                ForeColor = AppTheme.TextLight,
                AutoSize  = false,
                Dock      = DockStyle.Right,
                Width     = 260,
                TextAlign = ContentAlignment.MiddleRight
            };
            bar.Controls.Add(_topWhoLabel);
            bar.Controls.Add(version);
            return bar;
        }

        private string FormatTopBarWho() =>
            $"{RoleDisplayName}: {_currentUser.FullName}   ·   {_currentUser.HostelName}" +
            (string.IsNullOrWhiteSpace(_currentUser.RoomNumber) ? "" : $" ({_currentUser.RoomNumber})");

        private void RefreshUserChrome()
        {
            if (_topWhoLabel != null)     _topWhoLabel.Text     = FormatTopBarWho();
            if (_sidebarUserName != null) _sidebarUserName.Text = _currentUser.FullName;
            if (_sidebarUserMeta != null) _sidebarUserMeta.Text = $"{RoleDisplayName} · {_currentUser.StudentId}";
        }

        private Panel AddNavItem(FlowLayoutPanel host, string icon, string label, Action onClick, bool active = false)
        {
            int itemW = AppTheme.SidebarWidth - AppTheme.SpaceSM * 2;
            int itemH = Math.Max(42, AppTheme.LineHeight(AppTheme.FontNav, 16));

            var item = new Panel
            {
                Size      = new Size(itemW, itemH),
                Margin    = new Padding(0, 0, 0, 3),
                Cursor    = Cursors.Hand,
                BackColor = active ? AppTheme.Primary : Color.Transparent
            };

            var iconLbl = new Label
            {
                Text      = icon,
                Font      = AppTheme.IconFont(12f),
                ForeColor = active ? Color.White : ColorTranslator.FromHtml("#9DC8BE"),
                AutoSize  = false,
                Size      = new Size(28, itemH),
                Location  = new Point(12, 0),
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.Transparent,
                Cursor    = Cursors.Hand,
                Tag       = "icon"
            };

            var textLbl = new Label
            {
                Text      = label,
                Font      = active ? AppTheme.FontNavActive : AppTheme.FontNav,
                ForeColor = active ? Color.White : ColorTranslator.FromHtml("#D8EEE9"),
                AutoSize  = false,
                Size      = new Size(itemW - 50, itemH),
                Location  = new Point(46, 0),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent,
                Cursor    = Cursors.Hand,
                Tag       = "text"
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
            if (_escalationNavText == null) return;
            int criticalOpen = _allComplaints.Count(c => c.IsEmergency && IsOpen(c));
            int overdueOpen  = _allComplaints.Count(IsOverdue);
            int totalFlags   = _allComplaints.Count(c => IsOpen(c) && (c.IsEmergency || IsOverdue(c)));

            _escalationNavText.Text = totalFlags > 0
                ? $"Emergencies ({totalFlags})"
                : "Emergencies & SLA";

            if (_activeSideBtn != _navEscalation)
            {
                _escalationNavText.ForeColor = criticalOpen > 0
                    ? ColorTranslator.FromHtml("#FF9B9B")
                    : (overdueOpen > 0 ? ColorTranslator.FromHtml("#F7CF79") : ColorTranslator.FromHtml("#D8EEE9"));
            }
        }

        private void ResetContent()
        {
            while (_contentArea.Controls.Count > 0)
            {
                var ctrl = _contentArea.Controls[0];
                _contentArea.Controls.RemoveAt(0);
                ctrl.Dispose();
            }
            _contentArea.AutoScrollPosition = Point.Empty;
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
        // SECTION A: EXECUTIVE OVERVIEW
        // =====================================================================
        private void ShowDashboard()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var ordered         = GetOrderedComplaints();
            int totalCount      = ordered.Count;
            int pendingCount    = ordered.Count(c => c.Status == ComplaintStatus.Pending);
            int inProgressCount = ordered.Count(c => c.Status == ComplaintStatus.InProgress);
            int resolvedCount   = ordered.Count(c => c.Status == ComplaintStatus.Resolved);
            int unassignedCount = ordered.Count(c => IsOpen(c) && c.AssignedToId is null);
            var openList        = ordered.Where(IsOpen).ToList();
            var emergencies     = openList.Where(c => c.IsEmergency).ToList();
            var overdueList     = openList.Where(IsOverdue).ToList();
            double resRate      = totalCount == 0 ? 0 : (resolvedCount * 100.0 / totalCount);
            double avgOpenHrs   = openList.Count == 0 ? 0 : openList.Average(c => c.HoursPending);
            int activeFiRt      = _staffSummary.Count(s => s.IsActive);
            int maxFiRt         = AppSettings.MaxFloorIncharges + AppSettings.MaxResidentTutors;

            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };

            var title = AppTheme.TextLabel("Senior Warden Overview", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel(
                $"{_currentUser.HostelName} executive command — full oversight of complaints, escalations, staff, and students.",
                AppTheme.FontBody, AppTheme.TextMedium);
            var date  = AppTheme.TextLabel(DateTime.Now.ToString("dddd, dd MMM yyyy"), AppTheme.FontBody, AppTheme.TextMedium);

            var btnManage = AppTheme.PrimaryButton("All Complaints");
            btnManage.AutoSize = true;
            btnManage.Click += (_, _) => Go(_navComplaints, ShowAllComplaints);

            var btnExport = AppTheme.GhostButton("Export Report");
            btnExport.AutoSize = true;
            btnExport.Click += (_, _) => ExportExecutiveReportCsv();

            int statH    = Math.Max(124, AppTheme.FontBodySmall.Height + AppTheme.FontStat.Height + 56);
            var cTotal   = MakeStatCard("Total Complaints", AppTheme.IconStack,  AppTheme.Secondary,  totalCount.ToString());
            var cPend    = MakeStatCard("Pending",          AppTheme.IconClock,  AppTheme.Pending,    pendingCount.ToString());
            var cProg    = MakeStatCard("In Progress",      AppTheme.IconWrench, AppTheme.InProgress, inProgressCount.ToString());
            var cDone    = MakeStatCard("Resolved",         AppTheme.IconCheck,  AppTheme.Resolved,   resolvedCount.ToString());
            var cEmerg   = MakeStatCard("Active Emergency", AppTheme.IconBell,   AppTheme.Danger,     emergencies.Count.ToString());
            SurfaceCard[] kpiCards = [cTotal, cPend, cProg, cDone, cEmerg];

            var metricsStrip = new SurfaceCard { Padding = new Padding(18, 12, 18, 12) };
            var stripLabels = new[]
            {
                ("Resolution Rate", $"{resRate:F0}%", AppTheme.Success),
                ("Avg. Open Age",   $"{avgOpenHrs:F1} hrs", avgOpenHrs > AppSettings.OverdueThresholdHours ? AppTheme.Danger : AppTheme.TextDark),
                ("Unassigned Open", unassignedCount.ToString(), unassignedCount > 0 ? AppTheme.Warning : AppTheme.Success),
                ($"Overdue (>{AppSettings.OverdueThresholdHours}h)", overdueList.Count.ToString(), overdueList.Count > 0 ? AppTheme.Danger : AppTheme.Success),
                ("Active Staff",    $"{activeFiRt} / {maxFiRt}", activeFiRt > 0 ? AppTheme.Primary : AppTheme.Warning)
            };
            var stripWidgets = stripLabels.Select(item =>
            {
                var p = new Panel { BackColor = Color.Transparent };
                var lblCap = AppTheme.TextLabel(item.Item1, AppTheme.FontCaption, AppTheme.TextLight);
                var lblVal = AppTheme.TextLabel(item.Item2, AppTheme.FontHeading3, item.Item3);
                p.Controls.Add(lblCap);
                p.Controls.Add(lblVal);
                p.Resize += (_, _) =>
                {
                    lblCap.Location = new Point(0, 0);
                    lblVal.Location = new Point(0, lblCap.Bottom + 2);
                };
                return p;
            }).ToArray();
            foreach (var w in stripWidgets) metricsStrip.Controls.Add(w);

            var alertCard = new SurfaceCard
            {
                Accent  = emergencies.Count > 0 ? AppTheme.Danger : (overdueList.Count > 0 || unassignedCount > 0 ? AppTheme.Warning : AppTheme.Success),
                Padding = new Padding(18, 14, 18, 14)
            };
            string alertTitleText;
            string alertMetaText;
            string alertActionText;
            Action alertAction;

            if (emergencies.Count > 0)
            {
                var top = emergencies[0];
                alertTitleText  = $"Critical Alert ({emergencies.Count} active): {top.ComplaintNumber} — {top.Title}";
                alertMetaText   = $"Location: {FormatLocation(top)}  ·  Student: {top.StudentName}  ·  Assignee: {(string.IsNullOrWhiteSpace(top.AssignedToName) ? "Unassigned" : top.AssignedToName)}  ·  Priority: {top.Priority:F1}";
                alertActionText = "Open Emergencies & SLA →";
                alertAction     = () => Go(_navEscalation, ShowEscalations);
            }
            else if (overdueList.Count > 0)
            {
                var oldest = overdueList.OrderByDescending(c => c.HoursPending).First();
                alertTitleText  = $"{overdueList.Count} overdue complaint(s) exceeding {AppSettings.OverdueThresholdHours} hours";
                alertMetaText   = $"Oldest open: {oldest.ComplaintNumber} ({oldest.Title}) — pending for {oldest.HoursPending:F1} hrs.";
                alertActionText = "Review SLA Queue →";
                alertAction     = () => Go(_navEscalation, ShowEscalations);
            }
            else if (unassignedCount > 0)
            {
                alertTitleText  = $"{unassignedCount} open complaint(s) awaiting assignment";
                alertMetaText   = "Delegate unassigned complaints to the Resident Tutor or the appropriate Floor Incharge.";
                alertActionText = "Delegate Now →";
                alertAction     = () => Go(_navComplaints, ShowAllComplaints);
            }
            else
            {
                alertTitleText  = "Hostel operations running smoothly — no critical alerts or overdue items";
                alertMetaText   = $"{_students.Count} active student(s) and {activeFiRt} active staff member(s) registered in {_currentUser.HostelName}.";
                alertActionText = "Open Analytics →";
                alertAction     = () => Go(_navAnalytics, ShowAnalytics);
            }

            var alertTitle = AppTheme.TextLabel(alertTitleText, AppTheme.FontHeading3, emergencies.Count > 0 ? AppTheme.Danger : AppTheme.TextDark);
            var alertMeta  = AppTheme.TextLabel(alertMetaText, AppTheme.FontBodySmall, AppTheme.TextMedium);
            var alertLink  = MakeLink(alertActionText, emergencies.Count > 0 ? AppTheme.Danger : AppTheme.Primary, alertAction);
            alertCard.Controls.AddRange([alertTitle, alertMeta, alertLink]);

            var floorBars = BuildBarChartCard(
                "Workload by Floor",
                "Open & resolved complaint distribution",
                BuildFloorBarItems(ordered));

            var catBars = BuildBarChartCard(
                "Top Categories",
                "Most reported grievance types",
                ordered.GroupBy(c => string.IsNullOrWhiteSpace(c.Category) ? "Other" : c.Category, StringComparer.OrdinalIgnoreCase)
                       .OrderByDescending(g => g.Count())
                       .Take(5)
                       .Select((g, idx) => new BarItem(
                           g.Key,
                           g.Count(),
                           totalCount == 0 ? 0 : g.Count() * 100.0 / totalCount,
                           idx == 0 ? AppTheme.Primary : AppTheme.InProgress,
                           $"{g.Count()} ({(totalCount == 0 ? 0 : g.Count() * 100.0 / totalCount):F0}%)"))
                       .ToList());

            var queueCard  = new SurfaceCard();
            var queueTitle = AppTheme.TextLabel("Top Priority Queue (Max-Heap)", AppTheme.FontHeading3, AppTheme.TextDark);
            var queueSub   = AppTheme.TextLabel("Highest-priority complaints calculated from urgency, pending age, and duplicate reports. Double-click any row for details & audit trail.", AppTheme.FontBodySmall, AppTheme.TextMedium);
            var viewAll    = MakeLink("Manage all →", AppTheme.Primary, () => Go(_navComplaints, ShowAllComplaints));

            Control grid = ordered.Count == 0
                ? BuildEmptyState("No complaints yet", $"When students in {_currentUser.HostelName} submit complaints, the executive priority queue will populate here.")
                : BuildComplaintsGrid(ordered, 8, highlightEmergency: true);

            queueCard.Controls.AddRange([queueTitle, queueSub, viewAll, grid]);

            page.Controls.AddRange([title, sub, date, btnManage, btnExport, metricsStrip, alertCard, floorBars, catBars, queueCard]);
            foreach (var c in kpiCards) page.Controls.Add(c);

            void LayoutPage(object? s, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 120) return;

                int rightBtnsW = btnManage.Width + btnExport.Width + 14;
                int textW      = Math.Max(180, w - rightBtnsW - 24);
                title.MaximumSize = new Size(textW, 0);
                sub.MaximumSize   = new Size(textW, 0);
                title.Location    = new Point(0, 0);
                sub.Location      = new Point(0, title.Bottom + 5);
                date.Location     = new Point(Math.Max(0, w - date.Width), 4);
                btnManage.Location = new Point(Math.Max(0, w - btnManage.Width), Math.Max(sub.Top, sub.Bottom - btnManage.Height));
                btnExport.Location = new Point(Math.Max(0, btnManage.Left - btnExport.Width - 10), btnManage.Top);

                int y   = Math.Max(sub.Bottom, btnManage.Bottom) + 18;
                int gap = 14;
                int cw  = Math.Max(110, (w - gap * (kpiCards.Length - 1)) / kpiCards.Length);
                for (int i = 0; i < kpiCards.Length; i++)
                    kpiCards[i].SetBounds(i * (cw + gap), y, cw, statH);

                y += statH + 14;
                int stripH = 66;
                metricsStrip.SetBounds(0, y, w, stripH);
                var sa = metricsStrip.DisplayRectangle;
                int sw = Math.Max(80, sa.Width / stripWidgets.Length);
                for (int i = 0; i < stripWidgets.Length; i++)
                    stripWidgets[i].SetBounds(sa.Left + i * sw, sa.Top, sw - 8, sa.Height);

                y += stripH + 14;
                var aa = alertCard.DisplayRectangle;
                alertLink.Location     = new Point(Math.Max(aa.Left, aa.Right - alertLink.Width), aa.Top + 2);
                int atw                = Math.Max(120, alertLink.Left - aa.Left - 14);
                alertTitle.MaximumSize = new Size(atw, 0);
                alertMeta.MaximumSize  = new Size(atw, 0);
                alertTitle.Location    = new Point(aa.Left, aa.Top);
                alertMeta.Location     = new Point(aa.Left, alertTitle.Bottom + 4);
                int ah = alertMeta.Bottom + alertCard.Padding.Bottom;
                alertCard.SetBounds(0, y, w, ah);

                y += ah + 14;
                int halfW  = (w - gap) / 2;
                int chartH = 215;
                floorBars.SetBounds(0, y, halfW, chartH);
                catBars.SetBounds(halfW + gap, y, w - halfW - gap, chartH);

                y += chartH + 14;
                int qh = Math.Max(310, _contentArea.ClientSize.Height - y - 8);
                queueCard.SetBounds(0, y, w, qh);
                page.Height = queueCard.Bottom + 8;

                var qa = queueCard.DisplayRectangle;
                queueTitle.Location  = new Point(qa.Left, qa.Top);
                viewAll.Location     = new Point(Math.Max(qa.Left, qa.Right - viewAll.Width), qa.Top + 2);
                queueSub.MaximumSize = new Size(Math.Max(100, viewAll.Left - qa.Left - 12), 0);
                queueSub.Location    = new Point(qa.Left, queueTitle.Bottom + 4);
                int gt = queueSub.Bottom + 12;
                grid.SetBounds(qa.Left, gt, qa.Width, Math.Max(100, qa.Bottom - gt));
            }

            page.Resize         += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
        }

        // =====================================================================
        // SECTION B: ALL COMPLAINTS (DELEGATION, ESCALATION, TRIE SEARCH, CSV)
        // =====================================================================
        private void ShowAllComplaints()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };

            var title = AppTheme.TextLabel("All Hostel Complaints", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel("Search with Trie auto-complete, filter across floors/assignees, delegate work, adjust urgency, and export CSV.", AppTheme.FontBody, AppTheme.TextMedium);

            var btnExport = AppTheme.GhostButton("Export CSV");
            btnExport.AutoSize    = true;
            btnExport.Height      = 38;
            btnExport.MinimumSize = new Size(110, 38);

            var btnRefresh = AppTheme.PrimaryButton("Refresh");
            btnRefresh.AutoSize    = true;
            btnRefresh.Height      = 38;
            btnRefresh.MinimumSize = new Size(96, 38);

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
            assigneeOptions.AddRange(_staffSummary.Select(s => s.FullName)
                .Append(_currentUser.FullName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n));
            var cmbAssignee = MakeFilterCombo([.. assigneeOptions], 155);
            var cmbSort     = MakeFilterCombo(["Sort: Priority (Heap)", "Sort: Newest", "Sort: Oldest", "Sort: Supporters"], 158);
            var lblCount    = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.TextLight);

            if (!string.IsNullOrWhiteSpace(_pendingAssigneeFilter))
            {
                int idx = assigneeOptions.FindIndex(a => a.Equals(_pendingAssigneeFilter, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) cmbAssignee.SelectedIndex = idx;
                _pendingAssigneeFilter = null;
            }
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
                string q        = txtSearch.Text.Trim().ToLowerInvariant();
                string statusF  = cmbStatus.SelectedItem?.ToString() ?? "All Status";
                string floorF   = cmbFloor.SelectedItem?.ToString() ?? "All Floors";
                string urgF     = cmbUrg.SelectedItem?.ToString() ?? "All Urgency";
                string assignF  = cmbAssignee.SelectedItem?.ToString() ?? "All Assignees";
                int    sortIdx  = cmbSort.SelectedIndex;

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
                Complaint? rebind = keepId is null
                    ? null
                    : currentFiltered.FirstOrDefault(c => c.ComplaintNumber == keepId);
                actionBundle?.Bind(rebind);
            }

            actionBundle = CreateWardenActionCard(() =>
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

            txtSearch.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Escape) lstSuggest.Visible = false;
            };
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
            btnExport.Click += (_, _) => ExportComplaintsCsv(currentFiltered, "complaints_export.csv");

            page.Controls.AddRange([title, sub, btnExport, btnRefresh, filterCard, gridCard, actionBundle.Card, lstSuggest]);

            void LayoutPage(object? s, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 120) return;

                title.Location = new Point(0, 0);
                sub.MaximumSize = new Size(Math.Max(180, w - 240), 0);
                sub.Location = new Point(0, title.Bottom + 4);
                btnRefresh.Location = new Point(Math.Max(0, w - btnRefresh.Width), 6);
                btnExport.Location  = new Point(Math.Max(0, btnRefresh.Left - btnExport.Width - 10), 6);

                int y = Math.Max(sub.Bottom, btnRefresh.Bottom) + 14;
                filterCard.SetBounds(0, y, w, 92);
                var fa = filterCard.DisplayRectangle;
                int searchW = Math.Max(180, fa.Width - 16);
                txtSearch.SetBounds(fa.Left, fa.Top, Math.Min(360, searchW), 28);
                lblCount.Location = new Point(Math.Max(txtSearch.Right + 12, fa.Right - lblCount.Width), fa.Top + 6);

                int row2Y = fa.Top + 36;
                int fx    = fa.Left;
                ComboBox[] combos = [cmbStatus, cmbFloor, cmbUrg, cmbAssignee, cmbSort];
                foreach (var cb in combos)
                {
                    cb.Location = new Point(fx, row2Y);
                    fx += cb.Width + 8;
                }

                lstSuggest.SetBounds(filterCard.Left + fa.Left, filterCard.Top + fa.Top + 30, txtSearch.Width, 118);

                y += filterCard.Height + 12;
                int actionH = 198;
                int gridH   = Math.Max(260, _contentArea.ClientSize.Height - y - actionH - 22);
                gridCard.SetBounds(0, y, w, gridH);
                var ga = gridCard.DisplayRectangle;
                grid.SetBounds(ga.Left, ga.Top, ga.Width, Math.Max(80, ga.Height));

                y += gridH + 12;
                actionBundle.Card.SetBounds(0, y, w, actionH);
                actionBundle.Layout();
                page.Height = actionBundle.Card.Bottom + 8;
            }

            page.Resize         += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
            ApplyFilters();
        }

        // =====================================================================
        // SECTION C: EMERGENCIES & SLA ESCALATIONS
        // =====================================================================
        private void ShowEscalations()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };

            var title = AppTheme.TextLabel("Emergencies & SLA Escalations", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel($"Monitor Critical emergencies and complaints remaining open longer than {AppSettings.OverdueThresholdHours} hours.", AppTheme.FontBody, AppTheme.TextMedium);

            var btnRefresh = AppTheme.PrimaryButton("Refresh Queue");
            btnRefresh.AutoSize    = true;
            btnRefresh.Height      = 38;
            btnRefresh.MinimumSize = new Size(120, 38);

            int statH   = Math.Max(110, AppTheme.FontBodySmall.Height + AppTheme.FontStat.Height + 46);
            var cCrit   = MakeStatCard("Critical Open",  AppTheme.IconBell,  AppTheme.Danger,  "0");
            var cOver   = MakeStatCard($"Overdue (>{AppSettings.OverdueThresholdHours}h)", AppTheme.IconClock, AppTheme.Warning, "0");
            var cUnass  = MakeStatCard("Unassigned Flagged", AppTheme.IconContact, AppTheme.Primary, "0");
            var cMaxHrs = MakeStatCard("Oldest Open (hrs)", AppTheme.IconCalendar, AppTheme.Secondary, "0.0");

            var filterBar = new SurfaceCard { Padding = new Padding(16, 10, 16, 10) };
            var cmbMode   = MakeFilterCombo(["All Escalations (Critical + Overdue)", "Critical Emergencies Only", $"Overdue Only (>{AppSettings.OverdueThresholdHours}h)"], 260);
            var lblHint   = AppTheme.TextLabel("Double-click any row for complete history & remarks.", AppTheme.FontBodySmall, AppTheme.TextLight);
            filterBar.Controls.AddRange([cmbMode, lblHint]);

            var gridCard = new SurfaceCard();
            var grid     = BuildComplaintsGrid([], null, highlightEmergency: true, includeAgeCol: true);
            gridCard.Controls.Add(grid);

            ComplaintActionBundle actionBundle = null!;

            void RefreshView()
            {
                var flagged = GetOrderedComplaints()
                    .Where(c => IsOpen(c) && (c.IsEmergency || IsOverdue(c)))
                    .ToList();

                int critCount  = flagged.Count(c => c.IsEmergency);
                int overCount  = flagged.Count(IsOverdue);
                int unassCount = flagged.Count(c => c.AssignedToId is null);
                double maxAge  = flagged.Count == 0 ? 0 : flagged.Max(c => c.HoursPending);

                UpdateStatCardValue(cCrit, critCount.ToString());
                UpdateStatCardValue(cOver, overCount.ToString());
                UpdateStatCardValue(cUnass, unassCount.ToString());
                UpdateStatCardValue(cMaxHrs, maxAge.ToString("F1"));

                var filtered = cmbMode.SelectedIndex switch
                {
                    1 => flagged.Where(c => c.IsEmergency).ToList(),
                    2 => flagged.Where(IsOverdue).ToList(),
                    _ => flagged
                };

                PopulateComplaintsGrid(grid, filtered, null, includeAgeCol: true);

                string? keepId = actionBundle?.SelectedComplaint?.ComplaintNumber;
                actionBundle?.Bind(keepId is null ? null : filtered.FirstOrDefault(c => c.ComplaintNumber == keepId));
            }

            actionBundle = CreateWardenActionCard(() =>
            {
                ReloadData();
                UpdateNavBadges();
                RefreshView();
            });

            grid.SelectionChanged += (_, _) =>
            {
                if (grid.SelectedRows.Count == 0) { actionBundle.Bind(null); return; }
                string num = grid.SelectedRows[0].Cells[0].Value?.ToString() ?? "";
                actionBundle.Bind(_allComplaints.FirstOrDefault(c => c.ComplaintNumber == num));
            };

            cmbMode.SelectedIndexChanged += (_, _) => RefreshView();
            btnRefresh.Click += (_, _) =>
            {
                ReloadData();
                UpdateNavBadges();
                actionBundle.RefreshAssignees();
                RefreshView();
            };

            page.Controls.AddRange([title, sub, btnRefresh, cCrit, cOver, cUnass, cMaxHrs, filterBar, gridCard, actionBundle.Card]);

            void LayoutPage(object? s, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 120) return;

                title.Location      = new Point(0, 0);
                sub.MaximumSize     = new Size(Math.Max(180, w - 180), 0);
                sub.Location        = new Point(0, title.Bottom + 4);
                btnRefresh.Location = new Point(Math.Max(0, w - btnRefresh.Width), 6);

                int y   = Math.Max(sub.Bottom, btnRefresh.Bottom) + 16;
                int gap = 14;
                int cw  = (w - gap * 3) / 4;
                cCrit.SetBounds(0, y, cw, statH);
                cOver.SetBounds(cw + gap, y, cw, statH);
                cUnass.SetBounds((cw + gap) * 2, y, cw, statH);
                cMaxHrs.SetBounds((cw + gap) * 3, y, w - (cw + gap) * 3, statH);

                y += statH + 12;
                filterBar.SetBounds(0, y, w, 50);
                var fa = filterBar.DisplayRectangle;
                cmbMode.Location = new Point(fa.Left, fa.Top + (fa.Height - cmbMode.Height) / 2);
                lblHint.Location = new Point(Math.Max(cmbMode.Right + 14, fa.Right - lblHint.Width), fa.Top + (fa.Height - lblHint.Height) / 2);

                y += filterBar.Height + 12;
                int actionH = 198;
                int gridH   = Math.Max(220, _contentArea.ClientSize.Height - y - actionH - 22);
                gridCard.SetBounds(0, y, w, gridH);
                var ga = gridCard.DisplayRectangle;
                grid.SetBounds(ga.Left, ga.Top, ga.Width, Math.Max(80, ga.Height));

                y += gridH + 12;
                actionBundle.Card.SetBounds(0, y, w, actionH);
                actionBundle.Layout();
                page.Height = actionBundle.Card.Bottom + 8;
            }

            page.Resize         += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
            RefreshView();
        }

        // =====================================================================
        // SECTION D: STAFF SUPERVISION
        // =====================================================================
        private void ShowStaffSupervision()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };

            var title = AppTheme.TextLabel("Staff Supervision & Workload", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel("Monitor Floor Incharges and Resident Tutor performance, inspect workloads, and manage account status.", AppTheme.FontBody, AppTheme.TextMedium);

            var btnRefresh = AppTheme.PrimaryButton("Refresh");
            btnRefresh.AutoSize    = true;
            btnRefresh.Height      = 38;
            btnRefresh.MinimumSize = new Size(96, 38);

            int activeRt = _staffSummary.Count(s => s.Role == UserRole.ResidentTutor && s.IsActive);
            int activeFi = _staffSummary.Count(s => s.Role == UserRole.FloorIncharge && s.IsActive);
            int unass    = _allComplaints.Count(c => IsOpen(c) && c.AssignedToId is null);
            int totalRem = _allRemarks.Count;

            int statH = Math.Max(112, AppTheme.FontBodySmall.Height + AppTheme.FontStat.Height + 48);
            var cRt   = MakeStatCard("Resident Tutor",    AppTheme.IconContact, AppTheme.Primary,    $"{activeRt} / {AppSettings.MaxResidentTutors}");
            var cFi   = MakeStatCard("Floor Incharges",   AppTheme.IconHome,    AppTheme.InProgress, $"{activeFi} / {AppSettings.MaxFloorIncharges}");
            var cUn   = MakeStatCard("Unassigned Open",   AppTheme.IconClock,   unass > 0 ? AppTheme.Warning : AppTheme.Success, unass.ToString());
            var cRm   = MakeStatCard("Total Audit Notes", AppTheme.IconList,    AppTheme.Secondary,  totalRem.ToString());

            var gridCard = new SurfaceCard();
            var grid     = CreateBaseGrid();
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colName",     HeaderText = "Staff Name",      FillWeight = 18 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colRole",     HeaderText = "Role",            FillWeight = 14 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colId",       HeaderText = "Staff ID",        FillWeight = 10 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colAssign",   HeaderText = "Floor / Office",  FillWeight = 12 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colEmail",    HeaderText = "Email",           FillWeight = 19 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStatus",   HeaderText = "Status",          FillWeight = 9  });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colTotal",    HeaderText = "Total",           FillWeight = 6  });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colActive",   HeaderText = "Active",          FillWeight = 6  });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colResolved", HeaderText = "Resolved",        FillWeight = 7  });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colRemarks",  HeaderText = "Remarks",         FillWeight = 7  });

            grid.CellFormatting += (_, e) =>
            {
                if (e.RowIndex < 0 || e.CellStyle is null) return;
                if (e.ColumnIndex == 5 && e.Value is string st)
                {
                    e.CellStyle.Font      = _boldFont;
                    e.CellStyle.ForeColor = st == "Active" ? AppTheme.Success : AppTheme.Danger;
                }
            };
            gridCard.Controls.Add(grid);

            var actionCard = new SurfaceCard { Padding = new Padding(20, 14, 20, 14) };
            var lblSel     = AppTheme.TextLabel("Select a staff account above to view assigned complaints or change status.", AppTheme.FontHeading3, AppTheme.TextDark);
            var lblMeta    = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.TextMedium);

            var btnViewWork = AppTheme.PrimaryButton("View Assigned Complaints");
            btnViewWork.AutoSize = true;
            btnViewWork.Height   = 38;
            btnViewWork.MinimumSize = new Size(175, 38);
            btnViewWork.Enabled  = false;

            var btnToggle = AppTheme.GhostButton("Deactivate Account");
            btnToggle.AutoSize = true;
            btnToggle.Height   = 38;
            btnToggle.MinimumSize = new Size(155, 38);
            btnToggle.Enabled  = false;

            actionCard.Controls.AddRange([lblSel, lblMeta, btnViewWork, btnToggle]);

            StaffSummary? selectedStaff = null;

            void PopulateStaff()
            {
                grid.Rows.Clear();
                foreach (var st in _staffSummary)
                {
                    grid.Rows.Add(
                        st.FullName,
                        FormatRole(st.Role),
                        st.StaffId,
                        st.Assignment,
                        st.Email,
                        st.IsActive ? "Active" : "Inactive",
                        st.AssignedTotal,
                        st.AssignedActive,
                        st.AssignedResolved,
                        st.RemarksCount);
                }

                UpdateStatCardValue(cRt, $"{_staffSummary.Count(s => s.Role == UserRole.ResidentTutor && s.IsActive)} / {AppSettings.MaxResidentTutors}");
                UpdateStatCardValue(cFi, $"{_staffSummary.Count(s => s.Role == UserRole.FloorIncharge && s.IsActive)} / {AppSettings.MaxFloorIncharges}");
                UpdateStatCardValue(cUn, _allComplaints.Count(c => IsOpen(c) && c.AssignedToId is null).ToString());
                UpdateStatCardValue(cRm, _allRemarks.Count.ToString());
            }

            void BindStaff(StaffSummary? st)
            {
                selectedStaff = st;
                if (st is null)
                {
                    lblSel.Text         = "Select a staff account above to view assigned complaints or change status.";
                    lblMeta.Text        = "";
                    btnViewWork.Enabled = false;
                    btnToggle.Enabled   = false;
                    btnToggle.Text      = "Deactivate Account";
                    return;
                }

                double rr = st.AssignedTotal == 0 ? 0 : st.AssignedResolved * 100.0 / st.AssignedTotal;
                lblSel.Text         = $"{st.FullName} — {FormatRole(st.Role)} ({st.StaffId})";
                lblMeta.Text        = $"Assignment: {st.Assignment}  ·  Status: {(st.IsActive ? "Active" : "Inactive")}  ·  Resolution Rate: {rr:F0}% ({st.AssignedResolved}/{st.AssignedTotal})  ·  Joined: {st.CreatedAt.ToLocalTime():dd MMM yyyy}";
                btnViewWork.Enabled = true;
                btnToggle.Enabled   = true;
                btnToggle.Text      = st.IsActive ? "Deactivate Account" : "Reactivate Account";
                btnToggle.ForeColor = st.IsActive ? AppTheme.Danger : AppTheme.Success;
                btnToggle.FlatAppearance.BorderColor = st.IsActive ? AppTheme.Danger : AppTheme.Success;
            }

            grid.SelectionChanged += (_, _) =>
            {
                if (grid.SelectedRows.Count == 0) { BindStaff(null); return; }
                string sid = grid.SelectedRows[0].Cells[2].Value?.ToString() ?? "";
                BindStaff(_staffSummary.FirstOrDefault(s => s.StaffId == sid));
            };

            btnViewWork.Click += (_, _) =>
            {
                if (selectedStaff is null) return;
                _pendingAssigneeFilter = selectedStaff.FullName;
                Go(_navComplaints, ShowAllComplaints);
            };

            btnToggle.Click += (_, _) =>
            {
                if (selectedStaff is null) return;
                bool targetActive = !selectedStaff.IsActive;
                string verb = targetActive ? "reactivate" : "deactivate";

                var confirm = MessageBox.Show(
                    $"Are you sure you want to {verb} {selectedStaff.FullName} ({FormatRole(selectedStaff.Role)})?",
                    "Confirm Account Change",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (confirm != DialogResult.Yes) return;

                try
                {
                    _db.SetUserActiveStatus(selectedStaff.Id, targetActive);
                    ReloadData();
                    PopulateStaff();
                    BindStaff(_staffSummary.FirstOrDefault(s => s.Id == selectedStaff.Id));
                    MessageBox.Show($"Account for {selectedStaff.FullName} is now {(targetActive ? "Active" : "Inactive")}.",
                        "Staff Updated", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "Action Blocked", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };

            btnRefresh.Click += (_, _) =>
            {
                ReloadData();
                PopulateStaff();
                BindStaff(selectedStaff is null ? null : _staffSummary.FirstOrDefault(s => s.Id == selectedStaff.Id));
            };

            page.Controls.AddRange([title, sub, btnRefresh, cRt, cFi, cUn, cRm, gridCard, actionCard]);

            void LayoutPage(object? s, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 120) return;

                title.Location      = new Point(0, 0);
                sub.MaximumSize     = new Size(Math.Max(180, w - 160), 0);
                sub.Location        = new Point(0, title.Bottom + 4);
                btnRefresh.Location = new Point(Math.Max(0, w - btnRefresh.Width), 6);

                int y   = Math.Max(sub.Bottom, btnRefresh.Bottom) + 16;
                int gap = 14;
                int cw  = (w - gap * 3) / 4;
                cRt.SetBounds(0, y, cw, statH);
                cFi.SetBounds(cw + gap, y, cw, statH);
                cUn.SetBounds((cw + gap) * 2, y, cw, statH);
                cRm.SetBounds((cw + gap) * 3, y, w - (cw + gap) * 3, statH);

                y += statH + 14;
                int actH  = 118;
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
                int by = Math.Max(lblMeta.Bottom + 10, aa.Bottom - 40);
                btnViewWork.Location = new Point(aa.Left, by);
                btnToggle.Location   = new Point(btnViewWork.Right + 10, by);

                page.Height = actionCard.Bottom + 8;
            }

            page.Resize         += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
            PopulateStaff();
        }

        // =====================================================================
        // SECTION E: ANALYTICS & REPORTS
        // =====================================================================
        private void ShowAnalytics()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var ordered = GetOrderedComplaints();
            int total   = ordered.Count;

            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };

            var title = AppTheme.TextLabel("Hostel Analytics & Reports", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel($"Live operational metrics for {_currentUser.HostelName} — status, floor load, category trends, and staff performance.", AppTheme.FontBody, AppTheme.TextMedium);

            var btnExport = AppTheme.PrimaryButton("Export Executive Report (CSV)");
            btnExport.AutoSize = true;
            btnExport.Click += (_, _) => ExportExecutiveReportCsv();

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

            var floorItems = BuildFloorBarItems(ordered);

            var catItems = ordered
                .GroupBy(c => string.IsNullOrWhiteSpace(c.Category) ? "Other" : c.Category, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .Take(8)
                .Select((g, i) => MakeBar(g.Key, g.Count(), total, i % 2 == 0 ? AppTheme.Primary : AppTheme.Secondary))
                .ToList();

            var cardStatus  = BuildBarChartCard("Status Distribution",   "Breakdown of all hostel complaints", statusItems);
            var cardUrgency = BuildBarChartCard("Urgency Distribution",  "Severity classification across grievances", urgencyItems);
            var cardFloor   = BuildBarChartCard("Floor Workload",        "Open vs resolved share by floor", floorItems);
            var cardCat     = BuildBarChartCard("Category Frequency",    "Top reported grievance categories", catItems);

            var perfCard  = new SurfaceCard { Padding = new Padding(20, 16, 20, 16) };
            var perfTitle = AppTheme.TextLabel("Staff Resolution Performance", AppTheme.FontHeading3, AppTheme.TextDark);
            var perfSub   = AppTheme.TextLabel("Comparison of assigned vs resolved complaints and remark activity per staff member.", AppTheme.FontBodySmall, AppTheme.TextMedium);
            var perfGrid  = CreateBaseGrid();
            perfGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cName",   HeaderText = "Staff Member",    FillWeight = 24 });
            perfGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cRole",   HeaderText = "Role",            FillWeight = 18 });
            perfGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cArea",   HeaderText = "Floor / Office",  FillWeight = 14 });
            perfGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cTot",    HeaderText = "Assigned",        FillWeight = 11 });
            perfGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cOpen",   HeaderText = "Open",            FillWeight = 10 });
            perfGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cDone",   HeaderText = "Resolved",        FillWeight = 11 });
            perfGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cRate",   HeaderText = "Resolution Rate", FillWeight = 12 });

            foreach (var st in _staffSummary.OrderByDescending(s => s.AssignedResolved).ThenBy(s => s.FullName))
            {
                double rate = st.AssignedTotal == 0 ? 0 : st.AssignedResolved * 100.0 / st.AssignedTotal;
                perfGrid.Rows.Add(
                    st.FullName + (st.IsActive ? "" : " (Inactive)"),
                    FormatRole(st.Role),
                    st.Assignment,
                    st.AssignedTotal,
                    st.AssignedActive,
                    st.AssignedResolved,
                    $"{rate:F0}%");
            }
            perfCard.Controls.AddRange([perfTitle, perfSub, perfGrid]);

            page.Controls.AddRange([title, sub, btnExport, cardStatus, cardUrgency, cardFloor, cardCat, perfCard]);

            void LayoutPage(object? s, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 120) return;

                title.Location     = new Point(0, 0);
                sub.MaximumSize    = new Size(Math.Max(180, w - 280), 0);
                sub.Location       = new Point(0, title.Bottom + 4);
                btnExport.Location = new Point(Math.Max(0, w - btnExport.Width), 6);

                int y     = Math.Max(sub.Bottom, btnExport.Bottom) + 18;
                int gap   = 14;
                int halfW = (w - gap) / 2;

                int row1H = 220;
                cardStatus.SetBounds(0, y, halfW, row1H);
                cardUrgency.SetBounds(halfW + gap, y, w - halfW - gap, row1H);

                y += row1H + gap;
                int row2H = 270;
                cardFloor.SetBounds(0, y, halfW, row2H);
                cardCat.SetBounds(halfW + gap, y, w - halfW - gap, row2H);

                y += row2H + gap;
                int perfH = Math.Max(220, Math.Min(340, 120 + _staffSummary.Count * 38));
                perfCard.SetBounds(0, y, w, perfH);
                var pa = perfCard.DisplayRectangle;
                perfTitle.Location = new Point(pa.Left, pa.Top);
                perfSub.Location   = new Point(pa.Left, perfTitle.Bottom + 4);
                int gt = perfSub.Bottom + 12;
                perfGrid.SetBounds(pa.Left, gt, pa.Width, Math.Max(80, pa.Bottom - gt));

                page.Height = perfCard.Bottom + 12;
            }

            page.Resize         += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
        }

        // =====================================================================
        // SECTION F: STUDENT DIRECTORY (FULL HOSTEL)
        // =====================================================================
        private void ShowStudentDirectory()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };

            var title = AppTheme.TextLabel("Hostel Student Directory", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel($"All active registered students in {_currentUser.HostelName} with grievance history summary.", AppTheme.FontBody, AppTheme.TextMedium);

            var filterCard = new SurfaceCard { Padding = new Padding(16, 12, 16, 12) };
            var txtSearch  = new TextBox
            {
                Font            = AppTheme.FontBody,
                BackColor       = AppTheme.Background,
                ForeColor       = AppTheme.TextDark,
                BorderStyle     = BorderStyle.FixedSingle,
                PlaceholderText = "Search by name, registration no., email, or room…"
            };
            var cmbFilter = MakeFilterCombo(["All Students", "With Active Complaints", "With Emergencies", "No Complaints"], 190);
            var lblCount  = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.TextLight);
            filterCard.Controls.AddRange([txtSearch, cmbFilter, lblCount]);

            var gridCard = new SurfaceCard();
            var grid     = CreateBaseGrid();
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colName",   HeaderText = "Student Name",     FillWeight = 22 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colReg",    HeaderText = "Registration No.", FillWeight = 16 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colRoom",   HeaderText = "Room",             FillWeight = 10 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colEmail",  HeaderText = "Email",            FillWeight = 24 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colTotal",  HeaderText = "Total",            FillWeight = 8  });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colActive", HeaderText = "Active",           FillWeight = 9  });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colEmerg",  HeaderText = "Emergency",        FillWeight = 11 });

            grid.CellFormatting += (_, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == 6 && e.CellStyle != null &&
                    int.TryParse(e.Value?.ToString(), out int em) && em > 0)
                {
                    e.CellStyle.Font      = _boldFont;
                    e.CellStyle.ForeColor = AppTheme.Danger;
                }
            };
            gridCard.Controls.Add(grid);

            var detailCard = new SurfaceCard { Padding = new Padding(20, 14, 20, 14) };
            var lblSel     = AppTheme.TextLabel("Select a student row to inspect complaints.", AppTheme.FontHeading3, AppTheme.TextDark);
            var lblMeta    = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.TextMedium);
            var btnJump    = AppTheme.PrimaryButton("View Student Complaints");
            btnJump.AutoSize    = true;
            btnJump.Height      = 38;
            btnJump.MinimumSize = new Size(175, 38);
            btnJump.Enabled     = false;
            detailCard.Controls.AddRange([lblSel, lblMeta, btnJump]);

            StudentSummary? selected = null;

            void ApplyFilter()
            {
                string q = txtSearch.Text.Trim().ToLowerInvariant();
                IEnumerable<StudentSummary> query = _students;

                if (!string.IsNullOrEmpty(q))
                {
                    query = query.Where(st =>
                        st.FullName.ToLowerInvariant().Contains(q) ||
                        st.RegistrationNumber.ToLowerInvariant().Contains(q) ||
                        st.Email.ToLowerInvariant().Contains(q) ||
                        st.RoomNumber.ToLowerInvariant().Contains(q));
                }

                query = cmbFilter.SelectedIndex switch
                {
                    1 => query.Where(st => st.ActiveComplaints > 0),
                    2 => query.Where(st => st.EmergencyComplaints > 0),
                    3 => query.Where(st => st.TotalComplaints == 0),
                    _ => query
                };

                var list = query.ToList();
                grid.Rows.Clear();
                foreach (var st in list)
                {
                    grid.Rows.Add(
                        st.FullName,
                        st.RegistrationNumber,
                        st.RoomNumber,
                        st.Email,
                        st.TotalComplaints,
                        st.ActiveComplaints,
                        st.EmergencyComplaints);
                }
                lblCount.Text = $"{list.Count} of {_students.Count} student(s)";
            }

            grid.SelectionChanged += (_, _) =>
            {
                if (grid.SelectedRows.Count == 0)
                {
                    selected = null;
                    lblSel.Text = "Select a student row to inspect complaints.";
                    lblMeta.Text = "";
                    btnJump.Enabled = false;
                    return;
                }
                string reg = grid.SelectedRows[0].Cells[1].Value?.ToString() ?? "";
                selected = _students.FirstOrDefault(s => s.RegistrationNumber == reg);
                if (selected != null)
                {
                    lblSel.Text = $"{selected.FullName} ({selected.RegistrationNumber})";
                    lblMeta.Text = $"Room {selected.RoomNumber}  ·  {selected.Email}  ·  Registered: {selected.CreatedAt.ToLocalTime():dd MMM yyyy}  ·  Total: {selected.TotalComplaints}, Active: {selected.ActiveComplaints}, Emergency: {selected.EmergencyComplaints}";
                    btnJump.Enabled = selected.TotalComplaints > 0;
                }
            };

            btnJump.Click += (_, _) =>
            {
                if (selected is null) return;
                _pendingSearchFilter = selected.FullName;
                Go(_navComplaints, ShowAllComplaints);
            };

            txtSearch.TextChanged          += (_, _) => ApplyFilter();
            cmbFilter.SelectedIndexChanged += (_, _) => ApplyFilter();

            page.Controls.AddRange([title, sub, filterCard, gridCard, detailCard]);

            void LayoutPage(object? s, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 120) return;

                title.Location  = new Point(0, 0);
                sub.MaximumSize = new Size(w, 0);
                sub.Location    = new Point(0, title.Bottom + 4);

                int y = sub.Bottom + 14;
                filterCard.SetBounds(0, y, w, 54);
                var fa = filterCard.DisplayRectangle;
                txtSearch.SetBounds(fa.Left, fa.Top + 1, Math.Min(340, Math.Max(160, fa.Width - 360)), 28);
                cmbFilter.Location = new Point(txtSearch.Right + 10, fa.Top + 1);
                lblCount.Location  = new Point(Math.Max(cmbFilter.Right + 10, fa.Right - lblCount.Width), fa.Top + 7);

                y += filterCard.Height + 12;
                int detH  = 112;
                int gridH = Math.Max(220, _contentArea.ClientSize.Height - y - detH - 22);
                gridCard.SetBounds(0, y, w, gridH);
                var ga = gridCard.DisplayRectangle;
                grid.SetBounds(ga.Left, ga.Top, ga.Width, Math.Max(80, ga.Height));

                y += gridH + 12;
                detailCard.SetBounds(0, y, w, detH);
                var da = detailCard.DisplayRectangle;
                lblSel.Location  = new Point(da.Left, da.Top);
                lblMeta.MaximumSize = new Size(da.Width, 0);
                lblMeta.Location = new Point(da.Left, lblSel.Bottom + 4);
                btnJump.Location = new Point(da.Left, Math.Max(lblMeta.Bottom + 8, da.Bottom - 40));

                page.Height = detailCard.Bottom + 8;
            }

            page.Resize         += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
            ApplyFilter();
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
            var sub   = AppTheme.TextLabel("Full traceability of assignments, escalations, status updates, and resolved/rejected complaints.", AppTheme.FontBody, AppTheme.TextMedium);

            var btnTabAudit  = AppTheme.PrimaryButton("Audit Trail");
            var btnTabClosed = AppTheme.GhostButton("Closed Complaints");
            var btnExport    = AppTheme.GhostButton("Export Closed CSV");
            btnTabAudit.AutoSize  = true; btnTabAudit.Height  = 38; btnTabAudit.MinimumSize  = new Size(115, 38);
            btnTabClosed.AutoSize = true; btnTabClosed.Height = 38; btnTabClosed.MinimumSize = new Size(145, 38);
            btnExport.AutoSize    = true; btnExport.Height    = 38; btnExport.MinimumSize    = new Size(145, 38);

            var filterCard = new SurfaceCard { Padding = new Padding(16, 12, 16, 12) };
            var txtSearch  = new TextBox
            {
                Font            = AppTheme.FontBody,
                BackColor       = AppTheme.Background,
                ForeColor       = AppTheme.TextDark,
                BorderStyle     = BorderStyle.FixedSingle,
                PlaceholderText = "Filter by complaint #, author, or remark…"
            };
            var cmbRole  = MakeFilterCombo(["All Roles", "Senior Warden", "Resident Tutor", "Floor Incharge"], 145);
            var lblCount = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.TextLight);
            filterCard.Controls.AddRange([txtSearch, cmbRole, lblCount]);

            var gridCard = new SurfaceCard();
            var auditGrid = CreateBaseGrid();
            auditGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cDate",   HeaderText = "Timestamp",   FillWeight = 15 });
            auditGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cComp",   HeaderText = "Complaint #", FillWeight = 11 });
            auditGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cAuthor", HeaderText = "Author",      FillWeight = 16 });
            auditGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cRole",   HeaderText = "Role",        FillWeight = 13 });
            auditGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cSnap",   HeaderText = "Status",      FillWeight = 11 });
            auditGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cRemark", HeaderText = "Action / Remark", FillWeight = 34 });

            auditGrid.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex < 0) return;
                string num = auditGrid.Rows[e.RowIndex].Cells[1].Value?.ToString() ?? "";
                var comp = _allComplaints.FirstOrDefault(c => c.ComplaintNumber == num);
                if (comp != null) ShowComplaintDetailsDialog(comp);
            };

            var closedGrid = BuildComplaintsGrid([], null, highlightEmergency: false);
            closedGrid.Visible = false;

            gridCard.Controls.Add(auditGrid);
            gridCard.Controls.Add(closedGrid);

            bool showingAudit = true;

            void PopulateActive()
            {
                string q = txtSearch.Text.Trim().ToLowerInvariant();
                if (showingAudit)
                {
                    cmbRole.Visible = true;
                    string roleF = cmbRole.SelectedItem?.ToString() ?? "All Roles";
                    var rows = _allRemarks.Where(r =>
                    {
                        string compNum = complaintMap.TryGetValue(r.ComplaintId, out var c) ? c.ComplaintNumber : "";
                        bool roleOk = roleF == "All Roles" || r.AuthorRole.Equals(roleF, StringComparison.OrdinalIgnoreCase);
                        bool qOk = string.IsNullOrEmpty(q) ||
                                   compNum.ToLowerInvariant().Contains(q) ||
                                   r.AuthorName.ToLowerInvariant().Contains(q) ||
                                   r.Remark.ToLowerInvariant().Contains(q);
                        return roleOk && qOk;
                    }).ToList();

                    auditGrid.Rows.Clear();
                    foreach (var r in rows)
                    {
                        string compNum = complaintMap.TryGetValue(r.ComplaintId, out var c) ? c.ComplaintNumber : $"#{r.ComplaintId}";
                        string snap = r.StatusSnapshot.HasValue ? AppTheme.StatusLabel(r.StatusSnapshot.Value) : "—";
                        auditGrid.Rows.Add(
                            r.CreatedAt.ToLocalTime().ToString("dd MMM yyyy HH:mm"),
                            compNum,
                            r.AuthorName,
                            r.AuthorRole,
                            snap,
                            r.Remark);
                    }
                    lblCount.Text = $"{rows.Count} audit entry(ies)";
                }
                else
                {
                    cmbRole.Visible = false;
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

            void SetMode(bool audit)
            {
                showingAudit       = audit;
                auditGrid.Visible  = audit;
                closedGrid.Visible = !audit;

                btnTabAudit.BackColor  = audit ? AppTheme.Primary : Color.Transparent;
                btnTabAudit.ForeColor  = audit ? Color.White : AppTheme.Primary;
                btnTabAudit.FlatAppearance.BorderSize  = audit ? 0 : 1;
                btnTabAudit.FlatAppearance.BorderColor = AppTheme.Primary;

                btnTabClosed.BackColor = !audit ? AppTheme.Primary : Color.Transparent;
                btnTabClosed.ForeColor = !audit ? Color.White : AppTheme.Primary;
                btnTabClosed.FlatAppearance.BorderSize  = !audit ? 0 : 1;
                btnTabClosed.FlatAppearance.BorderColor = AppTheme.Primary;

                PopulateActive();
            }

            btnTabAudit.Click  += (_, _) => SetMode(true);
            btnTabClosed.Click += (_, _) => SetMode(false);
            btnExport.Click    += (_, _) =>
            {
                var closed = _allComplaints
                    .Where(c => c.Status == ComplaintStatus.Resolved || c.Status == ComplaintStatus.Rejected)
                    .OrderByDescending(c => c.UpdatedAt ?? c.CreatedAt)
                    .ToList();
                ExportComplaintsCsv(closed, "closed_complaints_archive.csv");
            };

            txtSearch.TextChanged        += (_, _) => PopulateActive();
            cmbRole.SelectedIndexChanged += (_, _) => PopulateActive();

            page.Controls.AddRange([title, sub, btnTabAudit, btnTabClosed, btnExport, filterCard, gridCard]);

            void LayoutPage(object? s, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 120) return;

                title.Location  = new Point(0, 0);
                sub.MaximumSize = new Size(w, 0);
                sub.Location    = new Point(0, title.Bottom + 4);

                int y = sub.Bottom + 14;
                btnTabAudit.Location  = new Point(0, y);
                btnTabClosed.Location = new Point(btnTabAudit.Right + 10, y);
                btnExport.Location    = new Point(Math.Max(btnTabClosed.Right + 10, w - btnExport.Width), y);

                y += btnTabAudit.Height + 12;
                filterCard.SetBounds(0, y, w, 54);
                var fa = filterCard.DisplayRectangle;
                txtSearch.SetBounds(fa.Left, fa.Top + 1, Math.Min(360, Math.Max(160, fa.Width - 330)), 28);
                cmbRole.Location  = new Point(txtSearch.Right + 10, fa.Top + 1);
                lblCount.Location = new Point(Math.Max(cmbRole.Right + 10, fa.Right - lblCount.Width), fa.Top + 7);

                y += filterCard.Height + 12;
                int gridH = Math.Max(300, _contentArea.ClientSize.Height - y - 10);
                gridCard.SetBounds(0, y, w, gridH);
                var ga = gridCard.DisplayRectangle;
                auditGrid.SetBounds(ga.Left, ga.Top, ga.Width, Math.Max(80, ga.Height));
                closedGrid.SetBounds(ga.Left, ga.Top, ga.Width, Math.Max(80, ga.Height));

                page.Height = gridCard.Bottom + 8;
            }

            page.Resize         += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
            SetMode(true);
        }

        // =====================================================================
        // SECTION H: PROFILE SETTINGS
        // =====================================================================
        private void ShowProfile()
        {
            ResetContent();

            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };
            var title = AppTheme.TextLabel("Profile & Account Settings", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel("Update your display name, office location, or account password.", AppTheme.FontBody, AppTheme.TextMedium);

            var card = new SurfaceCard { Padding = new Padding(26, 22, 26, 22) };

            var lblInfo = AppTheme.TextLabel(
                $"Role: {RoleDisplayName}   ·   Staff ID: {_currentUser.StudentId}   ·   Hostel: {_currentUser.HostelName}   ·   Email: {_currentUser.Email}",
                AppTheme.FontBodySmall, AppTheme.TextMedium);

            var lblName   = AppTheme.FieldLabel("Full Name *");
            var txtName   = new TextBox { Text = _currentUser.FullName, Font = AppTheme.FontBody, BackColor = AppTheme.Background, BorderStyle = BorderStyle.FixedSingle };
            var lblOffice = AppTheme.FieldLabel("Office / Quarter *");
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
                    lblMsg.Text = "Full Name and Office / Quarter are required.";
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

            page.Resize         += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
        }

        // =====================================================================
        // WARDEN ACTION CARD (ASSIGN/DELEGATE, ESCALATE URGENCY, STATUS, REMARK)
        // =====================================================================
        private sealed class ComplaintActionBundle
        {
            public SurfaceCard Card              { get; init; } = null!;
            public Complaint?  SelectedComplaint { get; set; }
            public Action<Complaint?> Bind       { get; init; } = null!;
            public Action             Layout     { get; init; } = null!;
            public Action             RefreshAssignees { get; init; } = null!;
        }

        private ComplaintActionBundle CreateWardenActionCard(Action onMutated)
        {
            var actionCard  = new SurfaceCard { Padding = new Padding(20, 12, 20, 12) };
            var lblSelected = AppTheme.TextLabel("Select a complaint row above to delegate, escalate urgency, or update status.", AppTheme.FontHeading3, AppTheme.TextDark);
            var lblDetails  = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.TextMedium);

            var lblAssign = AppTheme.TextLabel("Delegate:", AppTheme.FontLabel, AppTheme.TextMedium);
            var cmbAssign = MakeFilterCombo([], 215);
            cmbAssign.Enabled = false;
            var btnAssign = AppTheme.GhostButton("Assign");
            btnAssign.AutoSize = true; btnAssign.Height = 34; btnAssign.MinimumSize = new Size(80, 34); btnAssign.Enabled = false;

            var lblUrg = AppTheme.TextLabel("Urgency:", AppTheme.FontLabel, AppTheme.TextMedium);
            var cmbUrg = MakeFilterCombo(["Low", "Medium", "High", "Critical"], 108);
            cmbUrg.Enabled = false;
            var btnUrg = AppTheme.GhostButton("Set Urgency");
            btnUrg.AutoSize = true; btnUrg.Height = 34; btnUrg.MinimumSize = new Size(106, 34); btnUrg.Enabled = false;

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
                PlaceholderText = "Add directive, escalation reason, or status remark…",
                Enabled         = false
            };

            var btnSave = AppTheme.PrimaryButton("Save Status / Remark");
            btnSave.AutoSize = true; btnSave.Height = 36; btnSave.MinimumSize = new Size(160, 36); btnSave.Enabled = false;

            var btnDetails = AppTheme.GhostButton("Full Details & Audit");
            btnDetails.AutoSize = true; btnDetails.Height = 36; btnDetails.MinimumSize = new Size(148, 36); btnDetails.Enabled = false;

            var btnImg = AppTheme.GhostButton("🖼️ View Image");
            btnImg.AutoSize = true; btnImg.Height = 36; btnImg.MinimumSize = new Size(118, 36); btnImg.Enabled = false;

            List<User> assigneeUsers = [];

            void RefreshAssignees()
            {
                assigneeUsers = _db.GetAllStaffForHostel(_currentUser.HostelName, includeInactive: false);
                cmbAssign.Items.Clear();
                foreach (var u in assigneeUsers)
                {
                    string tag = u.Id == _currentUser.Id ? "You" : FormatRole(u.Role);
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
                btnSave, btnDetails, btnImg
            ]);

            ComplaintActionBundle bundle = null!;

            void Bind(Complaint? comp)
            {
                bundle.SelectedComplaint = comp;
                if (comp is null)
                {
                    lblSelected.Text      = "Select a complaint row above to delegate, escalate urgency, or update status.";
                    lblSelected.ForeColor = AppTheme.TextDark;
                    lblDetails.Text       = "";
                    cmbAssign.Enabled = btnAssign.Enabled = false;
                    cmbUrg.Enabled    = btnUrg.Enabled    = false;
                    cmbStatus.Enabled = txtRemark.Enabled = false;
                    txtRemark.Text    = "";
                    btnSave.Enabled   = btnDetails.Enabled = btnImg.Enabled = false;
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
                btnSave.Enabled   = btnDetails.Enabled = true;
                btnImg.Enabled    = comp.ImageData != null || !string.IsNullOrEmpty(comp.ImagePath);
            }

            btnAssign.Click += (_, _) =>
            {
                var comp = bundle.SelectedComplaint;
                if (comp is null || cmbAssign.SelectedIndex < 0 || cmbAssign.SelectedIndex >= assigneeUsers.Count) return;

                var target = assigneeUsers[cmbAssign.SelectedIndex];
                string note = txtRemark.Text.Trim();
                _db.AssignComplaintToUser(
                    comp.Id,
                    target.Id,
                    target.FullName,
                    FormatRole(target.Role),
                    _currentUser.Id,
                    _currentUser.FullName,
                    RoleDisplayName,
                    string.IsNullOrWhiteSpace(note) ? null : note);

                txtRemark.Text = "";
                onMutated();
                MessageBox.Show($"Complaint {comp.ComplaintNumber} delegated to {target.FullName} ({FormatRole(target.Role)}).",
                    "Complaint Delegated", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            btnUrg.Click += (_, _) =>
            {
                var comp = bundle.SelectedComplaint;
                if (comp is null || cmbUrg.SelectedIndex < 0) return;

                var newUrg = (UrgencyLevel)(cmbUrg.SelectedIndex + 1);
                if (newUrg == comp.Urgency)
                {
                    MessageBox.Show("Select a different urgency level to escalate or adjust.", "No Change", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                _db.UpdateComplaintUrgency(
                    comp.Id,
                    newUrg,
                    _currentUser.Id,
                    _currentUser.FullName,
                    RoleDisplayName,
                    string.IsNullOrWhiteSpace(txtRemark.Text) ? null : txtRemark.Text.Trim());

                txtRemark.Text = "";
                onMutated();
                MessageBox.Show($"Complaint {comp.ComplaintNumber} urgency updated to {newUrg}. Priority queue rebuilt.",
                    "Urgency Updated", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            btnSave.Click += (_, _) =>
            {
                var comp = bundle.SelectedComplaint;
                if (comp is null) return;

                var newStatus = (ComplaintStatus)cmbStatus.SelectedIndex;
                string remark = txtRemark.Text.Trim();

                if (newStatus == comp.Status && string.IsNullOrWhiteSpace(remark))
                {
                    MessageBox.Show("Change the status or enter a directive/remark before saving.", "Nothing to Update", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                if (newStatus == comp.Status)
                {
                    _db.AddComplaintRemark(comp.Id, _currentUser.Id, _currentUser.FullName, RoleDisplayName, remark, newStatus);
                }
                else
                {
                    _db.UpdateComplaintWithRemark(comp.Id, newStatus, _currentUser.Id, _currentUser.FullName, RoleDisplayName, remark, assignIfUnassigned: false);
                }

                txtRemark.Text = "";
                onMutated();
                MessageBox.Show($"Complaint {comp.ComplaintNumber} updated successfully.", "Update Saved", MessageBoxButtons.OK, MessageBoxIcon.Information);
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

            void Layout()
            {
                var aa = actionCard.DisplayRectangle;
                if (aa.Width < 160) return;

                lblSelected.MaximumSize = new Size(aa.Width, 0);
                lblDetails.MaximumSize  = new Size(aa.Width, 0);
                lblSelected.Location    = new Point(aa.Left, aa.Top);
                lblDetails.Location     = new Point(aa.Left, lblSelected.Bottom + 3);

                int row1Y = lblDetails.Bottom + 10;
                lblAssign.Location = new Point(aa.Left, row1Y + 7);
                cmbAssign.Location = new Point(lblAssign.Right + 6, row1Y + 3);
                btnAssign.Location = new Point(cmbAssign.Right + 6, row1Y);

                lblUrg.Location = new Point(btnAssign.Right + 16, row1Y + 7);
                cmbUrg.Location = new Point(lblUrg.Right + 6, row1Y + 3);
                btnUrg.Location = new Point(cmbUrg.Right + 6, row1Y);

                int row2Y = row1Y + 42;
                lblStatus.Location = new Point(aa.Left, row2Y + 7);
                cmbStatus.Location = new Point(lblStatus.Right + 6, row2Y + 3);
                lblRemark.Location = new Point(cmbStatus.Right + 14, row2Y + 7);
                int rw = Math.Max(140, aa.Right - lblRemark.Right - 8);
                txtRemark.SetBounds(lblRemark.Right + 6, row2Y + 3, rw, 29);

                int row3Y = row2Y + 40;
                btnSave.Location    = new Point(aa.Left, row3Y);
                btnDetails.Location = new Point(btnSave.Right + 10, row3Y);
                btnImg.Location     = new Point(btnDetails.Right + 10, row3Y);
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

        private static List<BarItem> BuildFloorBarItems(List<Complaint> complaints)
        {
            int total = complaints.Count;
            var buckets = new[] { "Floor 1", "Floor 2", "Floor 3", "Other" };
            var items = new List<BarItem>();
            foreach (var b in buckets)
            {
                var group = complaints.Where(c => ResolveFloorBucket(c).Equals(b, StringComparison.OrdinalIgnoreCase)).ToList();
                if (b == "Other" && group.Count == 0) continue;
                int open = group.Count(IsOpen);
                int done = group.Count(c => c.Status == ComplaintStatus.Resolved);
                double pct = total == 0 ? 0 : group.Count * 100.0 / total;
                Color col = open > done ? AppTheme.Warning : (group.Count > 0 ? AppTheme.Primary : AppTheme.Border);
                items.Add(new BarItem(b, group.Count, pct, col, $"{group.Count} ({open} open · {done} done)"));
            }
            return items;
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

                int rowH   = Math.Min(34, Math.Max(22, canvas.Height / Math.Max(1, items.Count)));
                int lblW   = 112;
                int valW   = 128;
                int barX   = lblW + 8;
                int barMax = Math.Max(40, canvas.Width - barX - valW - 8);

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
            MessageBox.Show($"Exported {rows.Count} complaint(s) to:\n{sfd.FileName}", "Export Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ExportExecutiveReportCsv()
        {
            using var sfd = new SaveFileDialog
            {
                Filter   = "CSV files (*.csv)|*.csv",
                FileName = $"senior_warden_report_{DateTime.Now:yyyyMMdd}.csv",
                Title    = "Export Executive Report"
            };
            if (sfd.ShowDialog(this) != DialogResult.OK) return;

            var ordered  = GetOrderedComplaints();
            int total    = ordered.Count;
            int pending  = ordered.Count(c => c.Status == ComplaintStatus.Pending);
            int inProg   = ordered.Count(c => c.Status == ComplaintStatus.InProgress);
            int resolved = ordered.Count(c => c.Status == ComplaintStatus.Resolved);
            int rejected = ordered.Count(c => c.Status == ComplaintStatus.Rejected);
            int critOpen = ordered.Count(c => c.IsEmergency && IsOpen(c));
            int overdue  = ordered.Count(IsOverdue);

            var sb = new StringBuilder();
            sb.AppendLine($"Resolve Hub Executive Report,{CsvEscape(_currentUser.HostelName)}");
            sb.AppendLine($"Generated By,{CsvEscape(_currentUser.FullName)} ({RoleDisplayName})");
            sb.AppendLine($"Generated At,{DateTime.Now:yyyy-MM-dd HH:mm}");
            sb.AppendLine();
            sb.AppendLine("KPI,Value");
            sb.AppendLine($"Total Complaints,{total}");
            sb.AppendLine($"Pending,{pending}");
            sb.AppendLine($"In Progress,{inProg}");
            sb.AppendLine($"Resolved,{resolved}");
            sb.AppendLine($"Rejected,{rejected}");
            sb.AppendLine($"Active Emergencies,{critOpen}");
            sb.AppendLine($"Overdue Open (>{AppSettings.OverdueThresholdHours}h),{overdue}");
            sb.AppendLine($"Active Students,{_students.Count}");
            sb.AppendLine($"Resolution Rate,{(total == 0 ? 0 : resolved * 100.0 / total):F1}%");
            sb.AppendLine();
            sb.AppendLine("Staff Performance");
            sb.AppendLine("Name,Role,StaffID,Assignment,Active,AssignedTotal,AssignedOpen,AssignedResolved,Remarks");
            foreach (var st in _staffSummary)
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
            MessageBox.Show($"Executive report saved to:\n{sfd.FileName}", "Report Exported", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // =====================================================================
        // GRIDS, DETAILS DIALOG & IMAGE VIEWER
        // =====================================================================
        private DataGridView CreateBaseGrid()
        {
            var grid = new DataGridView
            {
                BackgroundColor          = AppTheme.Surface,
                BorderStyle              = BorderStyle.None,
                GridColor                = AppTheme.Border,
                RowHeadersVisible        = false,
                AllowUserToAddRows       = false,
                AllowUserToDeleteRows    = false,
                AllowUserToResizeRows    = false,
                ReadOnly                 = true,
                MultiSelect              = false,
                SelectionMode            = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode      = DataGridViewAutoSizeColumnsMode.Fill,
                EnableHeadersVisualStyles = false,
                CellBorderStyle          = DataGridViewCellBorderStyle.SingleHorizontal,
                Font                     = AppTheme.FontBodySmall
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

        private DataGridView BuildComplaintsGrid(List<Complaint> source, int? limit, bool highlightEmergency, bool includeAgeCol = false)
        {
            var grid = CreateBaseGrid();
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colNum",      HeaderText = "ID",       FillWeight = 9  });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colTitle",    HeaderText = "Title",    FillWeight = 20 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStudent",  HeaderText = "Student",  FillWeight = 13 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colLoc",      HeaderText = "Location", FillWeight = 12 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colCat",      HeaderText = "Category", FillWeight = 11 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colPriority", HeaderText = "Priority", FillWeight = 10 });
            if (includeAgeCol)
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colAge", HeaderText = "Age (h)", FillWeight = 8 });
            else
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colDate", HeaderText = "Submitted", FillWeight = 10 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colAssign",   HeaderText = "Assigned", FillWeight = 11 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStatus",   HeaderText = "Status",   FillWeight = 9  });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colImg",      HeaderText = "Image",    FillWeight = 7  });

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

                if (includeAgeCol && e.ColumnIndex == 6 && comp != null && IsOverdue(comp))
                {
                    e.CellStyle.Font      = _boldFont;
                    e.CellStyle.ForeColor = AppTheme.Warning;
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
                    if (imgText.Contains("View"))
                    {
                        e.CellStyle.ForeColor = AppTheme.Primary;
                        e.CellStyle.Font      = _boldFont;
                    }
                    else
                    {
                        e.CellStyle.ForeColor = AppTheme.TextLight;
                    }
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

            PopulateComplaintsGrid(grid, source, limit, includeAgeCol);
            return grid;
        }

        private static void PopulateComplaintsGrid(DataGridView grid, List<Complaint> source, int? limit, bool includeAgeCol = false)
        {
            grid.Rows.Clear();
            IEnumerable<Complaint> rows = limit is int max && source.Count > max
                ? source.GetRange(0, max)
                : source;

            foreach (var c in rows)
            {
                string prio   = c.IsEmergency ? $"Critical ({c.Priority:F0})" : $"{c.Urgency} ({c.Priority:F0})";
                string midCol = includeAgeCol ? $"{c.HoursPending:F1}h" : c.CreatedAt.ToLocalTime().ToString("dd MMM yyyy");
                string assign = string.IsNullOrWhiteSpace(c.AssignedToName) ? "Unassigned" : c.AssignedToName;
                string img    = (c.ImageData != null || !string.IsNullOrEmpty(c.ImagePath)) ? "🖼️ View" : "—";

                grid.Rows.Add(
                    c.ComplaintNumber,
                    c.Title,
                    c.StudentName,
                    FormatLocation(c),
                    c.Category,
                    prio,
                    midCol,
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
                var btnImg = AppTheme.GhostButton("🖼️ View Attached Evidence Image");
                btnImg.AutoSize = true;
                btnImg.Height = 36;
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
