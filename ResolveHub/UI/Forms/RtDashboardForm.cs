using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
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
    public sealed class RtDashboardForm : Form
    {
        private const string RoleDisplayName = "Resident Tutor";

        public event EventHandler? LoggedOut;

        private readonly DatabaseService _db;
        private readonly User            _currentUser;
        private readonly LocalTcpServer  _server = new();
        private readonly Font            _boldFont;

        private ComplaintEngine       _engine        = new();
        private List<Complaint>       _allComplaints = [];
        private List<ComplaintRemark> _allRemarks    = [];
        private List<StudentSummary>  _students      = [];
        private bool                  _isLoggingOut  = false;

        private Panel _contentArea   = null!;
        private Panel _activeSideBtn = null!;
        private Panel _navDashboard  = null!;
        private Panel _navManage     = null!;
        private Panel _navEmergency  = null!;
        private Panel _navStudents   = null!;
        private Panel _navHistory    = null!;
        private Panel _navProfile    = null!;

        private Label _topWhoLabel      = null!;
        private Label _sidebarUserName  = null!;
        private Label _sidebarUserMeta  = null!;
        private Label _emergencyNavText = null!;

        private Label _statAssigned   = null!;
        private Label _statPending    = null!;
        private Label _statInProgress = null!;
        private Label _statResolved   = null!;
        private Label _statEmergency  = null!;

        public RtDashboardForm(DatabaseService db, User user)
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

            _allRemarks = _db.GetAllComplaintRemarksForHostel(_currentUser.HostelName);
            _students   = _db.GetStudentsForHostelComplaints(_currentUser.HostelName);
        }

        private List<Complaint> GetOrderedComplaints() => _engine.GetAllByPriority().ToList();

        private void InitializeComponent()
        {
            Text            = $"Resolve Hub — Resident Tutor Dashboard ({_currentUser.HostelName})";
            Size            = new Size(1280, 820);
            MinimumSize     = new Size(1100, 720);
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
                Padding    = new Padding(28, 24, 28, 24)
            };
            mainCol.Controls.Add(_contentArea, 0, 1);

            UpdateNavBadges();
            ShowDashboard();
        }

        private Panel BuildSidebar()
        {
            var sidebar = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Secondary };

            int brandH  = Math.Max(100, AppTheme.LineHeight(AppTheme.FontHeading3, 52));
            int logoutH = 46;
            int userH   = AppTheme.LineHeight(AppTheme.FontNavActive, 6)
                        + AppTheme.LineHeight(AppTheme.FontCaption, 6) + 34;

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
                AutoScroll    = false,
                Padding       = new Padding(AppTheme.SpaceSM, 0, AppTheme.SpaceSM, 0),
                BackColor     = Color.Transparent
            };
            _navDashboard = AddNavItem(nav, AppTheme.IconHome,     "Dashboard",         ShowDashboard, true);
            _navManage    = AddNavItem(nav, AppTheme.IconList,     "Manage Complaints", ShowManageComplaints);
            _navEmergency = AddNavItem(nav, AppTheme.IconBell,     "Emergency",         ShowEmergencyComplaints);
            _navStudents  = AddNavItem(nav, AppTheme.IconContact,  "Student Info",      ShowStudentInformation);
            _navHistory   = AddNavItem(nav, AppTheme.IconCalendar, "Complaint History", ShowComplaintHistory);
            _navProfile   = AddNavItem(nav, AppTheme.IconWrench,   "Profile",           ShowProfile);

            _emergencyNavText = _navEmergency.Controls.OfType<Label>().First(l => l.Tag as string == "text");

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
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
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
                Width     = 280,
                TextAlign = ContentAlignment.MiddleRight
            };
            bar.Controls.Add(_topWhoLabel);
            bar.Controls.Add(version);
            return bar;
        }

        private string FormatTopBarWho() =>
            $"{RoleDisplayName} (RT): {_currentUser.FullName}   ·   {_currentUser.HostelName}" +
            (string.IsNullOrWhiteSpace(_currentUser.RoomNumber) ? "" : $" ({_currentUser.RoomNumber})");

        private void RefreshUserChrome()
        {
            if (_topWhoLabel != null)     _topWhoLabel.Text     = FormatTopBarWho();
            if (_sidebarUserName != null) _sidebarUserName.Text = _currentUser.FullName;
            if (_sidebarUserMeta != null) _sidebarUserMeta.Text = $"{RoleDisplayName} · {_currentUser.StudentId}";
        }

        private void UpdateNavBadges()
        {
            if (_emergencyNavText == null) return;
            int activeEmergencies = _allComplaints.Count(c =>
                c.IsEmergency && (c.Status == ComplaintStatus.Pending || c.Status == ComplaintStatus.InProgress));
            _emergencyNavText.Text = activeEmergencies > 0
                ? $"Emergency ({activeEmergencies})"
                : "Emergency";
        }

        private Panel AddNavItem(FlowLayoutPanel parent, string glyph, string caption, Action onClick, bool isActive = false)
        {
            int iconBox = AppTheme.IconFont(13f).Height + 8;
            int navH    = Math.Max(46, Math.Max(iconBox, AppTheme.FontNav.Height) + 16);

            var btn = new Panel
            {
                Width     = AppTheme.SidebarWidth,
                Height    = navH,
                BackColor = isActive ? AppTheme.Primary : Color.Transparent,
                Cursor    = Cursors.Hand,
                Margin    = new Padding(0, 2, 0, 2)
            };
            var icon = new Label
            {
                Text      = glyph,
                Font      = AppTheme.IconFont(13f),
                ForeColor = isActive ? Color.White : ColorTranslator.FromHtml("#B7D9D1"),
                TextAlign = ContentAlignment.MiddleCenter,
                AutoSize  = false,
                Size      = new Size(iconBox, iconBox),
                BackColor = Color.Transparent,
                Tag       = "icon"
            };
            var text = new Label
            {
                Text      = caption,
                Font      = isActive ? AppTheme.FontNavActive : AppTheme.FontNav,
                ForeColor = isActive ? Color.White : ColorTranslator.FromHtml("#B7D9D1"),
                AutoSize  = false,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent,
                Tag       = "text"
            };
            btn.Controls.Add(icon);
            btn.Controls.Add(text);

            void LayoutNavItem()
            {
                icon.Location = new Point(12, (btn.Height - icon.Height) / 2);
                int left = icon.Right + 8;
                int row  = Math.Max(text.Font.Height + 6, btn.Height - 8);
                text.SetBounds(left, (btn.Height - row) / 2, Math.Max(20, btn.Width - left - 8), row);
            }
            LayoutNavItem();
            btn.Resize += (_, _) => LayoutNavItem();

            void Hover(bool over)
            {
                if (btn == _activeSideBtn) return;
                btn.BackColor = over ? ColorTranslator.FromHtml("#163E38") : Color.Transparent;
            }
            btn.MouseEnter  += (_, _) => Hover(true);
            btn.MouseLeave  += (_, _) => Hover(false);
            icon.MouseEnter += (_, _) => Hover(true);
            icon.MouseLeave += (_, _) => Hover(false);
            text.MouseEnter += (_, _) => Hover(true);
            text.MouseLeave += (_, _) => Hover(false);

            void Activate(object? s, EventArgs e) { ActivateNav(btn); onClick(); }
            btn.Click  += Activate;
            icon.Click += Activate;
            text.Click += Activate;
            parent.Controls.Add(btn);
            if (isActive) _activeSideBtn = btn;
            return btn;
        }

        private void ActivateNav(Panel btn)
        {
            if (_activeSideBtn != null && _activeSideBtn != btn) StyleNav(_activeSideBtn, false);
            StyleNav(btn, true);
            _activeSideBtn = btn;
        }

        private static void StyleNav(Panel btn, bool active)
        {
            btn.BackColor = active ? AppTheme.Primary : Color.Transparent;
            foreach (Control c in btn.Controls)
            {
                if (c is not Label label) continue;
                label.ForeColor = active ? Color.White : ColorTranslator.FromHtml("#B7D9D1");
                if (label.Tag as string == "text")
                    label.Font = active ? AppTheme.FontNavActive : AppTheme.FontNav;
            }
        }

        private void Go(Panel nav, Action show) { ActivateNav(nav); show(); }

        private void ResetContent()
        {
            AcceptButton = null;
            _contentArea.AutoScrollPosition = new Point(0, 0);
            _contentArea.Controls.Clear();
        }

        private void PerformLogout()
        {
            _isLoggingOut = true;
            _server.Stop();
            _server.Dispose();
            _boldFont.Dispose();
            LoggedOut?.Invoke(this, EventArgs.Empty);
            Close();
        }

        // =====================================================================
        // SECTION A: DASHBOARD OVERVIEW
        // =====================================================================
        private void ShowDashboard()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var ordered           = GetOrderedComplaints();
            int assignedCount     = ordered.Count(c => c.AssignedToId == _currentUser.Id);
            int pendingCount      = ordered.Count(c => c.Status == ComplaintStatus.Pending);
            int inProgressCount   = ordered.Count(c => c.Status == ComplaintStatus.InProgress);
            int resolvedCount     = ordered.Count(c => c.Status == ComplaintStatus.Resolved);
            var activeEmergencies = ordered
                .Where(c => c.IsEmergency && (c.Status == ComplaintStatus.Pending || c.Status == ComplaintStatus.InProgress))
                .ToList();
            int unassignedCount   = ordered.Count(c => c.AssignedToId is null && (c.Status == ComplaintStatus.Pending || c.Status == ComplaintStatus.InProgress));

            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };

            var title = AppTheme.TextLabel("Resident Tutor Dashboard", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel(
                $"{_currentUser.HostelName} overview — {assignedCount} assigned to you · {ordered.Count} total in hostel.",
                AppTheme.FontBody, AppTheme.TextMedium);
            var date  = AppTheme.TextLabel(DateTime.Now.ToString("dddd, dd MMM yyyy"), AppTheme.FontBody, AppTheme.TextMedium);

            var btnManage = AppTheme.PrimaryButton("Manage complaints");
            btnManage.AutoSize = true;
            btnManage.Click += (_, _) => Go(_navManage, ShowManageComplaints);

            int statH     = Math.Max(130, AppTheme.FontBodySmall.Height + AppTheme.FontStat.Height + 62);
            var cardAssgn = MakeStatCard("Assigned to RT", AppTheme.IconContact, AppTheme.Primary,    out _statAssigned);
            var cardPend  = MakeStatCard("Pending",        AppTheme.IconClock,   AppTheme.Pending,    out _statPending);
            var cardProg  = MakeStatCard("In Progress",    AppTheme.IconWrench,  AppTheme.InProgress, out _statInProgress);
            var cardDone  = MakeStatCard("Resolved",       AppTheme.IconCheck,   AppTheme.Resolved,   out _statResolved);
            var cardEmerg = MakeStatCard("Emergency",      AppTheme.IconBell,    AppTheme.Danger,     out _statEmergency);
            SurfaceCard[] cards = [cardAssgn, cardPend, cardProg, cardDone, cardEmerg];

            var alertCard = new SurfaceCard
            {
                Accent  = activeEmergencies.Count > 0 ? AppTheme.Danger : (unassignedCount > 0 ? AppTheme.Warning : AppTheme.Success),
                Padding = new Padding(18, 16, 18, 14)
            };

            string alertTitleText;
            string alertMetaText;
            string alertActionText;
            Action alertAction;

            if (activeEmergencies.Count > 0)
            {
                var top = activeEmergencies[0];
                alertTitleText  = $"Emergency Alert ({activeEmergencies.Count} active): {top.ComplaintNumber} — {top.Title}";
                alertMetaText   = $"Room {FormatLocation(top)}  ·  Category: {top.Category}  ·  Student: {top.StudentName}  ·  Priority: {top.Priority:F1}";
                alertActionText = "Open Emergency Queue →";
                alertAction     = () => Go(_navEmergency, ShowEmergencyComplaints);
            }
            else if (unassignedCount > 0)
            {
                alertTitleText  = $"{unassignedCount} unassigned complaint(s) awaiting Resident Tutor action";
                alertMetaText   = $"Review incoming {_currentUser.HostelName} complaints, claim ownership, and update progress.";
                alertActionText = "Review Complaints →";
                alertAction     = () => Go(_navManage, ShowManageComplaints);
            }
            else
            {
                alertTitleText  = "All caught up — no active emergencies or unassigned complaints";
                alertMetaText   = $"New student complaints and urgent escalations in {_currentUser.HostelName} will appear here automatically.";
                alertActionText = "View History →";
                alertAction     = () => Go(_navHistory, ShowComplaintHistory);
            }

            var alertTitle = AppTheme.TextLabel(alertTitleText, AppTheme.FontHeading3, activeEmergencies.Count > 0 ? AppTheme.Danger : AppTheme.TextDark);
            var alertMeta  = AppTheme.TextLabel(alertMetaText, AppTheme.FontBodySmall, AppTheme.TextMedium);
            var alertLink  = new LinkLabel
            {
                Text            = alertActionText,
                AutoSize        = true,
                Font            = AppTheme.FontBody,
                LinkColor       = activeEmergencies.Count > 0 ? AppTheme.Danger : AppTheme.Primary,
                ActiveLinkColor = AppTheme.PrimaryDark,
                LinkBehavior    = LinkBehavior.HoverUnderline,
                BackColor       = Color.Transparent
            };
            alertLink.LinkClicked += (_, _) => alertAction();
            alertCard.Controls.Add(alertTitle);
            alertCard.Controls.Add(alertMeta);
            alertCard.Controls.Add(alertLink);

            var recentActivity = ordered
                .OrderByDescending(c => c.UpdatedAt ?? c.CreatedAt)
                .ToList();

            var activityCard  = new SurfaceCard();
            var activityTitle = AppTheme.TextLabel("Recent Complaint Activity", AppTheme.FontHeading3, AppTheme.TextDark);
            var activitySub   = AppTheme.TextLabel("Latest submissions and updates across your hostel, double-click any row for details.", AppTheme.FontBodySmall, AppTheme.TextMedium);
            var viewAll       = new LinkLabel
            {
                Text            = "Manage all →",
                AutoSize        = true,
                Font            = AppTheme.FontBody,
                LinkColor       = AppTheme.Primary,
                ActiveLinkColor = AppTheme.PrimaryDark,
                LinkBehavior    = LinkBehavior.HoverUnderline,
                BackColor       = Color.Transparent
            };
            viewAll.LinkClicked += (_, _) => Go(_navManage, ShowManageComplaints);

            Control grid = recentActivity.Count == 0
                ? BuildEmptyState("No complaints yet", $"When students in {_currentUser.HostelName} submit complaints, recent activity will appear here.")
                : BuildComplaintsGrid(recentActivity, 10, highlightEmergency: true);

            page.Controls.Add(title);
            page.Controls.Add(sub);
            page.Controls.Add(date);
            page.Controls.Add(btnManage);
            foreach (var card in cards) page.Controls.Add(card);
            page.Controls.Add(alertCard);
            activityCard.Controls.Add(activityTitle);
            activityCard.Controls.Add(activitySub);
            activityCard.Controls.Add(viewAll);
            activityCard.Controls.Add(grid);
            page.Controls.Add(activityCard);

            void LayoutPage(object? sender, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 80) return;

                int textW = Math.Max(180, w - 250);
                title.MaximumSize  = new Size(textW, 0);
                sub.MaximumSize    = new Size(textW, 0);
                title.Location     = new Point(0, 0);
                sub.Location       = new Point(0, title.Bottom + 6);
                date.Location      = new Point(Math.Max(0, w - date.Width), 4);
                btnManage.Location = new Point(Math.Max(0, w - btnManage.Width), Math.Max(sub.Top, sub.Bottom - btnManage.Height));

                int y     = Math.Max(sub.Bottom, btnManage.Bottom) + 20;
                int gap   = 14;
                int cardW = Math.Max(110, (w - gap * (cards.Length - 1)) / cards.Length);
                for (int i = 0; i < cards.Length; i++)
                    cards[i].SetBounds(i * (cardW + gap), y, cardW, statH);

                y += statH + 16;
                var alArea = alertCard.DisplayRectangle;
                alertLink.Location     = new Point(Math.Max(alArea.Left, alArea.Right - alertLink.Width), alArea.Top + 2);
                int alTextW            = Math.Max(120, alertLink.Left - alArea.Left - 14);
                alertTitle.MaximumSize = new Size(alTextW, 0);
                alertMeta.MaximumSize  = new Size(alTextW, 0);
                alertTitle.Location    = new Point(alArea.Left, alArea.Top);
                alertMeta.Location     = new Point(alArea.Left, alertTitle.Bottom + 4);
                int alertH = alertMeta.Bottom + alertCard.Padding.Bottom;
                alertCard.SetBounds(0, y, w, alertH);

                y += alertH + 16;
                int actH = Math.Max(320, _contentArea.ClientSize.Height - y - 8);
                activityCard.SetBounds(0, y, w, actH);
                page.Height = activityCard.Bottom + 4;

                var area = activityCard.DisplayRectangle;
                activityTitle.Location  = new Point(area.Left, area.Top);
                viewAll.Location        = new Point(Math.Max(area.Left, area.Right - viewAll.Width), area.Top + 2);
                activitySub.MaximumSize = new Size(Math.Max(80, viewAll.Left - area.Left - 12), 0);
                activitySub.Location    = new Point(area.Left, activityTitle.Bottom + 4);
                int listTop = activitySub.Bottom + 14;
                grid.SetBounds(area.Left, listTop, area.Width, Math.Max(80, area.Bottom - listTop));
            }

            page.Resize         += LayoutPage;
            activityCard.Resize += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);

            _statAssigned.Text   = assignedCount.ToString();
            _statPending.Text    = pendingCount.ToString();
            _statInProgress.Text = inProgressCount.ToString();
            _statResolved.Text   = resolvedCount.ToString();
            _statEmergency.Text  = activeEmergencies.Count.ToString();
        }

        // =====================================================================
        // SECTION B: COMPLAINT MANAGEMENT
        // =====================================================================
        private void ShowManageComplaints()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var page  = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };
            var title = AppTheme.TextLabel("Manage Complaints", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel(
                $"Review {_currentUser.HostelName} complaints, claim assignments, update status, and record remarks.",
                AppTheme.FontBody, AppTheme.TextMedium);

            var filterCard = new SurfaceCard { Padding = new Padding(16, 12, 16, 12) };
            var lblScope   = AppTheme.TextLabel("Scope:", AppTheme.FontLabel, AppTheme.TextMedium);
            var cmbScope   = MakeFilterCombo(["All Hostel", "Assigned to Me", "Unassigned"], 135);

            var lblStatus = AppTheme.TextLabel("Status:", AppTheme.FontLabel, AppTheme.TextMedium);
            var cmbStatus = MakeFilterCombo(["All", "Pending", "In Progress", "Resolved", "Rejected"], 125);

            var lblUrgency = AppTheme.TextLabel("Priority:", AppTheme.FontLabel, AppTheme.TextMedium);
            var cmbUrgency = MakeFilterCombo(["All", "Critical", "High", "Medium", "Low"], 105);

            var lblSearch = AppTheme.TextLabel("Search (Trie):", AppTheme.FontLabel, AppTheme.TextMedium);
            var txtSearch = new TextBox
            {
                Font            = AppTheme.FontBody,
                BackColor       = AppTheme.Background,
                ForeColor       = AppTheme.TextDark,
                BorderStyle     = BorderStyle.FixedSingle,
                PlaceholderText = "ID, title, student, room…",
                Width           = 185
            };
            var lblSuggest = AppTheme.TextLabel("", AppTheme.FontCaption, AppTheme.Primary);

            filterCard.Controls.AddRange([lblScope, cmbScope, lblStatus, cmbStatus, lblUrgency, cmbUrgency, lblSearch, txtSearch, lblSuggest]);

            var listCard = new SurfaceCard();
            List<Complaint> currentRows = GetOrderedComplaints();
            var grid = BuildComplaintsGrid(currentRows, null, highlightEmergency: true);
            listCard.Controls.Add(grid);

            ComplaintActionBundle actionBundle = null!;
            actionBundle = CreateComplaintActionCard(
                actionButtonLabel: "Save Update",
                claimIfUnassigned: true,
                onMutated: () => ApplyFilter());

            void ApplyFilter()
            {
                int scopeIdx    = cmbScope.SelectedIndex;
                string status   = cmbStatus.SelectedItem?.ToString() ?? "All";
                string urgency  = cmbUrgency.SelectedItem?.ToString() ?? "All";
                string query    = txtSearch.Text.Trim();

                if (!string.IsNullOrEmpty(query))
                {
                    var suggestions = _engine.Suggest(query.ToLowerInvariant(), 4);
                    lblSuggest.Text = suggestions.Count > 0
                        ? $"Suggestions: {string.Join(", ", suggestions)}"
                        : "";
                }
                else
                {
                    lblSuggest.Text = "";
                }

                currentRows = GetOrderedComplaints().Where(c =>
                {
                    if (scopeIdx == 1 && c.AssignedToId != _currentUser.Id) return false;
                    if (scopeIdx == 2 && c.AssignedToId is not null)         return false;
                    if (status != "All" && AppTheme.StatusLabel(c.Status) != status) return false;
                    if (urgency != "All" && c.Urgency.ToString() != urgency) return false;

                    if (!string.IsNullOrEmpty(query))
                    {
                        bool match = c.ComplaintNumber.Contains(query, StringComparison.OrdinalIgnoreCase)
                                  || c.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
                                  || c.Category.Contains(query, StringComparison.OrdinalIgnoreCase)
                                  || c.StudentName.Contains(query, StringComparison.OrdinalIgnoreCase)
                                  || c.RoomNumber.Contains(query, StringComparison.OrdinalIgnoreCase)
                                  || c.FloorName.Contains(query, StringComparison.OrdinalIgnoreCase);
                        if (!match) return false;
                    }
                    return true;
                }).ToList();

                PopulateComplaintsGrid(grid, currentRows, null);
                var stillSelected = actionBundle.SelectedComplaint is null
                    ? null
                    : currentRows.FirstOrDefault(c => c.Id == actionBundle.SelectedComplaint.Id);
                actionBundle.Bind(stillSelected);
            }

            cmbScope.SelectedIndexChanged   += (_, _) => ApplyFilter();
            cmbStatus.SelectedIndexChanged  += (_, _) => ApplyFilter();
            cmbUrgency.SelectedIndexChanged += (_, _) => ApplyFilter();
            txtSearch.TextChanged           += (_, _) => ApplyFilter();

            grid.SelectionChanged += (_, _) =>
            {
                if (grid.SelectedRows.Count == 0)
                {
                    actionBundle.Bind(null);
                    return;
                }
                string id = grid.SelectedRows[0].Cells[0].Value?.ToString() ?? "";
                actionBundle.Bind(currentRows.FirstOrDefault(c => c.ComplaintNumber == id));
            };

            page.Controls.Add(title);
            page.Controls.Add(sub);
            page.Controls.Add(filterCard);
            page.Controls.Add(listCard);
            page.Controls.Add(actionBundle.Card);

            void LayoutPage(object? sender, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 80) return;

                title.MaximumSize = new Size(w, 0);
                sub.MaximumSize   = new Size(w, 0);
                title.Location    = new Point(0, 0);
                sub.Location      = new Point(0, title.Bottom + 6);

                int y = sub.Bottom + 14;
                int filterH = string.IsNullOrEmpty(lblSuggest.Text) ? 62 : 76;
                filterCard.SetBounds(0, y, w, filterH);
                var fa = filterCard.DisplayRectangle;
                lblScope.Location   = new Point(fa.Left, fa.Top + 8);
                cmbScope.Location   = new Point(lblScope.Right + 6, fa.Top + 4);
                lblStatus.Location  = new Point(cmbScope.Right + 14, fa.Top + 8);
                cmbStatus.Location  = new Point(lblStatus.Right + 6, fa.Top + 4);
                lblUrgency.Location = new Point(cmbStatus.Right + 14, fa.Top + 8);
                cmbUrgency.Location = new Point(lblUrgency.Right + 6, fa.Top + 4);
                lblSearch.Location  = new Point(cmbUrgency.Right + 14, fa.Top + 8);
                int searchW = Math.Max(120, fa.Right - lblSearch.Right - 8);
                txtSearch.SetBounds(lblSearch.Right + 6, fa.Top + 4, Math.Min(220, searchW), txtSearch.Height);
                lblSuggest.Location    = new Point(lblScope.Left, cmbScope.Bottom + 4);
                lblSuggest.MaximumSize = new Size(fa.Width, 0);

                y = filterCard.Bottom + 12;
                int actionH = 220;
                int gridH   = Math.Max(230, _contentArea.ClientSize.Height - y - actionH - 26);
                listCard.SetBounds(0, y, w, gridH);
                var la = listCard.DisplayRectangle;
                grid.SetBounds(la.Left, la.Top, la.Width, la.Height);

                y = listCard.Bottom + 12;
                actionBundle.Card.SetBounds(0, y, w, actionH);
                actionBundle.Layout();
                page.Height = actionBundle.Card.Bottom + 8;
            }

            txtSearch.TextChanged += (_, _) => LayoutPage(page, EventArgs.Empty);
            page.Resize           += LayoutPage;
            _contentArea.Resize   += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
        }

        // =====================================================================
        // SECTION C: EMERGENCY COMPLAINTS
        // =====================================================================
        private void ShowEmergencyComplaints()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var allEmergencies = GetOrderedComplaints()
                .Where(c => c.IsEmergency)
                .OrderByDescending(c => c.Status == ComplaintStatus.Pending || c.Status == ComplaintStatus.InProgress)
                .ThenByDescending(c => c.Priority)
                .ToList();

            int activeCount   = allEmergencies.Count(c => c.Status == ComplaintStatus.Pending || c.Status == ComplaintStatus.InProgress);
            int resolvedCount = allEmergencies.Count(c => c.Status == ComplaintStatus.Resolved);

            var page  = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };
            var title = AppTheme.TextLabel("Emergency Complaints", AppTheme.FontHeading1, AppTheme.Danger);
            var sub   = AppTheme.TextLabel(
                "Critical-priority complaints requiring urgent Resident Tutor response.",
                AppTheme.FontBody, AppTheme.TextMedium);

            var bannerCard = new SurfaceCard
            {
                Accent  = AppTheme.Danger,
                Padding = new Padding(18, 14, 18, 14)
            };
            var bannerTitle = AppTheme.TextLabel(
                activeCount > 0
                    ? $"URGENT: {activeCount} Active Emergency Complaint(s)  ·  {resolvedCount} Resolved"
                    : $"No Active Emergencies  ·  {resolvedCount} Resolved Emergency Complaint(s)",
                AppTheme.FontHeading3,
                activeCount > 0 ? AppTheme.Danger : AppTheme.Success);
            var bannerSub = AppTheme.TextLabel(
                "Emergency complaints are ranked by priority score = (Urgency × 10) + (Hours Pending × 1.5) + (Duplicates × 5).",
                AppTheme.FontBodySmall, AppTheme.TextMedium);

            var lblShow = AppTheme.TextLabel("Show:", AppTheme.FontLabel, AppTheme.TextMedium);
            var cmbShow = MakeFilterCombo(["Active Emergencies", "All Emergencies"], 170);
            bannerCard.Controls.AddRange([bannerTitle, bannerSub, lblShow, cmbShow]);

            var listCard = new SurfaceCard { Accent = AppTheme.Danger };
            List<Complaint> currentRows = allEmergencies
                .Where(c => c.Status == ComplaintStatus.Pending || c.Status == ComplaintStatus.InProgress)
                .ToList();

            Control listControl = BuildComplaintsGrid(currentRows, null, highlightEmergency: true);
            var emptyPanel = BuildEmptyState(
                "No emergency complaints in this view",
                "Critical complaints submitted by students will be highlighted here with top priority.");
            emptyPanel.Visible = currentRows.Count == 0;
            listControl.Visible = currentRows.Count > 0;

            listCard.Controls.Add(listControl);
            listCard.Controls.Add(emptyPanel);

            var grid = (DataGridView)listControl;
            ComplaintActionBundle actionBundle = null!;
            actionBundle = CreateComplaintActionCard(
                actionButtonLabel: "Take Action & Update",
                claimIfUnassigned: true,
                onMutated: () => ShowEmergencyComplaints());

            void ApplyFilter()
            {
                var freshEmergencies = GetOrderedComplaints()
                    .Where(c => c.IsEmergency)
                    .OrderByDescending(c => c.Status == ComplaintStatus.Pending || c.Status == ComplaintStatus.InProgress)
                    .ThenByDescending(c => c.Priority)
                    .ToList();

                currentRows = cmbShow.SelectedIndex == 0
                    ? freshEmergencies.Where(c => c.Status == ComplaintStatus.Pending || c.Status == ComplaintStatus.InProgress).ToList()
                    : freshEmergencies;

                PopulateComplaintsGrid(grid, currentRows, null);
                emptyPanel.Visible = currentRows.Count == 0;
                grid.Visible       = currentRows.Count > 0;
                var still = actionBundle.SelectedComplaint is null
                    ? null
                    : currentRows.FirstOrDefault(c => c.Id == actionBundle.SelectedComplaint.Id);
                actionBundle.Bind(still);
            }

            cmbShow.SelectedIndexChanged += (_, _) => ApplyFilter();

            grid.SelectionChanged += (_, _) =>
            {
                if (grid.SelectedRows.Count == 0)
                {
                    actionBundle.Bind(null);
                    return;
                }
                string id = grid.SelectedRows[0].Cells[0].Value?.ToString() ?? "";
                actionBundle.Bind(currentRows.FirstOrDefault(c => c.ComplaintNumber == id));
            };

            page.Controls.Add(title);
            page.Controls.Add(sub);
            page.Controls.Add(bannerCard);
            page.Controls.Add(listCard);
            page.Controls.Add(actionBundle.Card);

            void LayoutPage(object? sender, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 80) return;

                title.MaximumSize = new Size(w, 0);
                sub.MaximumSize   = new Size(w, 0);
                title.Location    = new Point(0, 0);
                sub.Location      = new Point(0, title.Bottom + 6);

                int y = sub.Bottom + 14;
                bannerCard.SetBounds(0, y, w, 74);
                var ba = bannerCard.DisplayRectangle;
                cmbShow.Location     = new Point(Math.Max(ba.Left, ba.Right - cmbShow.Width), ba.Top + 8);
                lblShow.Location     = new Point(Math.Max(ba.Left, cmbShow.Left - lblShow.Width - 8), ba.Top + 12);
                int bTextW           = Math.Max(120, lblShow.Left - ba.Left - 12);
                bannerTitle.MaximumSize = new Size(bTextW, 0);
                bannerSub.MaximumSize   = new Size(bTextW, 0);
                bannerTitle.Location = new Point(ba.Left, ba.Top);
                bannerSub.Location   = new Point(ba.Left, bannerTitle.Bottom + 4);

                y = bannerCard.Bottom + 12;
                int actionH = 220;
                int gridH   = Math.Max(220, _contentArea.ClientSize.Height - y - actionH - 26);
                listCard.SetBounds(0, y, w, gridH);
                var la = listCard.DisplayRectangle;
                grid.SetBounds(la.Left, la.Top, la.Width, la.Height);
                emptyPanel.SetBounds(la.Left, la.Top, la.Width, la.Height);

                y = listCard.Bottom + 12;
                actionBundle.Card.SetBounds(0, y, w, actionH);
                actionBundle.Layout();
                page.Height = actionBundle.Card.Bottom + 8;
            }

            page.Resize         += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
        }

        // =====================================================================
        // SECTION D: STUDENT INFORMATION
        // =====================================================================
        private void ShowStudentInformation()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var page  = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };
            var title = AppTheme.TextLabel("Student Information", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel(
                $"Students linked to complaints in {_currentUser.HostelName}. Select a student to inspect contact details and complaints.",
                AppTheme.FontBody, AppTheme.TextMedium);

            var filterCard = new SurfaceCard { Padding = new Padding(16, 12, 16, 12) };
            var lblSearch  = AppTheme.TextLabel("Search Student:", AppTheme.FontLabel, AppTheme.TextMedium);
            var txtSearch  = new TextBox
            {
                Font            = AppTheme.FontBody,
                BackColor       = AppTheme.Background,
                ForeColor       = AppTheme.TextDark,
                BorderStyle     = BorderStyle.FixedSingle,
                PlaceholderText = "Name, registration no., room, or email…",
                Width           = 320
            };
            var lblCount = AppTheme.TextLabel($"{_students.Count} student(s)", AppTheme.FontBodySmall, AppTheme.TextMedium);
            filterCard.Controls.AddRange([lblSearch, txtSearch, lblCount]);

            var listCard = new SurfaceCard();
            var grid     = BuildStudentsGrid();
            var emptyStudents = BuildEmptyState(
                "No student records available yet",
                $"Student details appear here once students in {_currentUser.HostelName} submit or support complaints.");
            listCard.Controls.Add(grid);
            listCard.Controls.Add(emptyStudents);

            var detailCard = new SurfaceCard { Padding = new Padding(20, 16, 20, 16) };
            var lblStuHead = AppTheme.TextLabel("Select a student row above to view full details.", AppTheme.FontHeading3, AppTheme.TextDark);
            var lblStuMeta = AppTheme.TextLabel("", AppTheme.FontBody, AppTheme.TextMedium);
            var lblStuComp = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.TextLight);
            detailCard.Controls.AddRange([lblStuHead, lblStuMeta, lblStuComp]);

            List<StudentSummary> filtered = [.. _students];

            void BindStudent(StudentSummary? stu)
            {
                if (stu is null)
                {
                    lblStuHead.Text = "Select a student row above to view full details.";
                    lblStuMeta.Text = "";
                    lblStuComp.Text = "";
                    return;
                }

                var supported = _db.GetSupportedComplaintIds(stu.Id);
                var stuComplaints = _allComplaints
                    .Where(c => c.StudentId == stu.Id || supported.Contains(c.Id))
                    .OrderByDescending(c => c.CreatedAt)
                    .ToList();

                lblStuHead.Text = $"{stu.FullName}   ·   Reg No: {stu.RegistrationNumber}";
                lblStuMeta.Text =
                    $"Room: {stu.RoomNumber} ({stu.HostelName})   ·   Email: {stu.Email}   ·   Registered: {stu.CreatedAt.ToLocalTime():dd MMM yyyy}";

                if (stuComplaints.Count == 0)
                {
                    lblStuComp.Text = "No complaints found.";
                }
                else
                {
                    var preview = stuComplaints.Take(4)
                        .Select(c => $"{c.ComplaintNumber}: {c.Title} [{AppTheme.StatusLabel(c.Status)}, {c.Urgency}]");
                    lblStuComp.Text = $"Recent Complaints ({stuComplaints.Count}):\n" + string.Join("\n", preview);
                }
            }

            void ApplyFilter()
            {
                string q = txtSearch.Text.Trim();
                filtered = string.IsNullOrEmpty(q)
                    ? [.. _students]
                    : _students.Where(s =>
                        s.FullName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        s.RegistrationNumber.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        s.RoomNumber.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        s.Email.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

                PopulateStudentsGrid(grid, filtered);
                lblCount.Text         = $"{filtered.Count} student(s)";
                emptyStudents.Visible = filtered.Count == 0;
                grid.Visible          = filtered.Count > 0;
                BindStudent(filtered.FirstOrDefault());
            }

            txtSearch.TextChanged += (_, _) => ApplyFilter();
            grid.SelectionChanged += (_, _) =>
            {
                if (grid.SelectedRows.Count == 0)
                {
                    BindStudent(null);
                    return;
                }
                string reg = grid.SelectedRows[0].Cells[1].Value?.ToString() ?? "";
                BindStudent(filtered.FirstOrDefault(s => s.RegistrationNumber == reg));
            };

            ApplyFilter();

            page.Controls.AddRange([title, sub, filterCard, listCard, detailCard]);

            void LayoutPage(object? sender, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 80) return;

                title.MaximumSize = new Size(w, 0);
                sub.MaximumSize   = new Size(w, 0);
                title.Location    = new Point(0, 0);
                sub.Location      = new Point(0, title.Bottom + 6);

                int y = sub.Bottom + 14;
                filterCard.SetBounds(0, y, w, 60);
                var fa = filterCard.DisplayRectangle;
                lblSearch.Location = new Point(fa.Left, fa.Top + 7);
                txtSearch.SetBounds(lblSearch.Right + 10, fa.Top + 3, Math.Min(360, Math.Max(140, fa.Width - lblSearch.Width - 140)), txtSearch.Height);
                lblCount.Location  = new Point(Math.Max(txtSearch.Right + 12, fa.Right - lblCount.Width), fa.Top + 8);

                y = filterCard.Bottom + 12;
                int detailH = 175;
                int gridH   = Math.Max(230, _contentArea.ClientSize.Height - y - detailH - 26);
                listCard.SetBounds(0, y, w, gridH);
                var la = listCard.DisplayRectangle;
                grid.SetBounds(la.Left, la.Top, la.Width, la.Height);
                emptyStudents.SetBounds(la.Left, la.Top, la.Width, la.Height);

                y = listCard.Bottom + 12;
                detailCard.SetBounds(0, y, w, detailH);
                var da = detailCard.DisplayRectangle;
                lblStuHead.MaximumSize = new Size(da.Width, 0);
                lblStuMeta.MaximumSize = new Size(da.Width, 0);
                lblStuComp.MaximumSize = new Size(da.Width, 0);
                lblStuHead.Location    = new Point(da.Left, da.Top);
                lblStuMeta.Location    = new Point(da.Left, lblStuHead.Bottom + 6);
                lblStuComp.Location    = new Point(da.Left, lblStuMeta.Bottom + 8);

                page.Height = detailCard.Bottom + 8;
            }

            page.Resize         += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
        }

        // =====================================================================
        // SECTION E: COMPLAINT HISTORY
        // =====================================================================
        private void ShowComplaintHistory()
        {
            ReloadData();
            UpdateNavBadges();
            ResetContent();

            var remarksByComplaint = _allRemarks
                .GroupBy(r => r.ComplaintId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.CreatedAt).ToList());

            var page  = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };
            var title = AppTheme.TextLabel("Complaint History", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel(
                "Previously handled complaints, final statuses, and complete remarks timeline.",
                AppTheme.FontBody, AppTheme.TextMedium);

            var filterCard = new SurfaceCard { Padding = new Padding(16, 12, 16, 12) };
            var lblFilter  = AppTheme.TextLabel("History Filter:", AppTheme.FontLabel, AppTheme.TextMedium);
            var cmbFilter  = MakeFilterCombo(["Handled (Resolved / Rejected / Updated)", "Resolved Only", "Rejected Only", "With Remarks Only"], 255);
            var lblSearch  = AppTheme.TextLabel("Search:", AppTheme.FontLabel, AppTheme.TextMedium);
            var txtSearch  = new TextBox
            {
                Font            = AppTheme.FontBody,
                BackColor       = AppTheme.Background,
                ForeColor       = AppTheme.TextDark,
                BorderStyle     = BorderStyle.FixedSingle,
                PlaceholderText = "ID, title, student, or remark…",
                Width           = 230
            };
            filterCard.Controls.AddRange([lblFilter, cmbFilter, lblSearch, txtSearch]);

            var listCard = new SurfaceCard();
            var grid     = BuildHistoryGrid();
            var emptyHistory = BuildEmptyState(
                "No handled complaints yet",
                "Once complaints are resolved, rejected, or annotated with remarks, their history will appear here.");
            listCard.Controls.Add(grid);
            listCard.Controls.Add(emptyHistory);

            var timelineCard = new SurfaceCard { Padding = new Padding(20, 16, 20, 16) };
            var lblHistTitle = AppTheme.TextLabel("Select a complaint above to view previous remarks and updates.", AppTheme.FontHeading3, AppTheme.TextDark);
            var txtTimeline  = new TextBox
            {
                Multiline   = true,
                ReadOnly    = true,
                ScrollBars  = ScrollBars.Vertical,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor   = AppTheme.Background,
                ForeColor   = AppTheme.TextDark,
                Font        = AppTheme.FontBodySmall
            };
            var btnDetails = AppTheme.GhostButton("Full Details");
            btnDetails.AutoSize    = true;
            btnDetails.Height      = 36;
            btnDetails.MinimumSize = new Size(110, 36);
            btnDetails.Enabled     = false;

            var btnImg = AppTheme.GhostButton("🖼️ View Image");
            btnImg.AutoSize    = true;
            btnImg.Height      = 36;
            btnImg.MinimumSize = new Size(115, 36);
            btnImg.Enabled     = false;

            timelineCard.Controls.AddRange([lblHistTitle, txtTimeline, btnDetails, btnImg]);

            List<Complaint> filtered = [];
            Complaint? selectedComplaint = null;

            void BindHistoryItem(Complaint? comp)
            {
                selectedComplaint = comp;
                if (comp is null)
                {
                    lblHistTitle.Text  = "Select a complaint above to view previous remarks and updates.";
                    txtTimeline.Text   = "";
                    btnDetails.Enabled = false;
                    btnImg.Enabled     = false;
                    return;
                }

                lblHistTitle.Text  = $"{comp.ComplaintNumber} — {comp.Title}  ({AppTheme.StatusLabel(comp.Status)})";
                btnDetails.Enabled = true;
                btnImg.Enabled     = comp.ImageData != null || !string.IsNullOrEmpty(comp.ImagePath);

                remarksByComplaint.TryGetValue(comp.Id, out var remList);
                if (remList is null || remList.Count == 0)
                {
                    txtTimeline.Text =
                        $"Submitted: {comp.CreatedAt.ToLocalTime():dd MMM yyyy HH:mm} by {comp.StudentName} (Room {FormatLocation(comp)})\r\n" +
                        $"Current Status: {AppTheme.StatusLabel(comp.Status)}" +
                        (comp.UpdatedAt.HasValue ? $" (Updated {comp.UpdatedAt.Value.ToLocalTime():dd MMM yyyy HH:mm})" : "") +
                        "\r\nNo remarks recorded for this complaint.";
                }
                else
                {
                    var lines = remList.Select(r =>
                    {
                        string snap = r.StatusSnapshot.HasValue ? $" [{AppTheme.StatusLabel(r.StatusSnapshot.Value)}]" : "";
                        return $"{r.CreatedAt.ToLocalTime():dd MMM yyyy HH:mm}  ·  {r.AuthorName} ({r.AuthorRole}){snap}\r\n   {r.Remark}";
                    });
                    txtTimeline.Text = string.Join("\r\n\r\n", lines);
                }
            }

            void ApplyFilter()
            {
                int mode = cmbFilter.SelectedIndex;
                string q = txtSearch.Text.Trim();

                filtered = _allComplaints
                    .Where(c =>
                    {
                        bool hasRemarks = remarksByComplaint.ContainsKey(c.Id);
                        bool isClosed   = c.Status == ComplaintStatus.Resolved || c.Status == ComplaintStatus.Rejected;

                        if (mode == 0 && !isClosed && !hasRemarks) return false;
                        if (mode == 1 && c.Status != ComplaintStatus.Resolved) return false;
                        if (mode == 2 && c.Status != ComplaintStatus.Rejected) return false;
                        if (mode == 3 && !hasRemarks) return false;

                        if (!string.IsNullOrEmpty(q))
                        {
                            bool remarkMatch = remarksByComplaint.TryGetValue(c.Id, out var rl) &&
                                               rl.Any(r => r.Remark.Contains(q, StringComparison.OrdinalIgnoreCase));
                            bool match = c.ComplaintNumber.Contains(q, StringComparison.OrdinalIgnoreCase)
                                      || c.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                                      || c.StudentName.Contains(q, StringComparison.OrdinalIgnoreCase)
                                      || c.Category.Contains(q, StringComparison.OrdinalIgnoreCase)
                                      || remarkMatch;
                            if (!match) return false;
                        }
                        return true;
                    })
                    .OrderByDescending(c => c.UpdatedAt ?? c.CreatedAt)
                    .ToList();

                PopulateHistoryGrid(grid, filtered, remarksByComplaint);
                emptyHistory.Visible = filtered.Count == 0;
                grid.Visible         = filtered.Count > 0;
                BindHistoryItem(filtered.FirstOrDefault());
            }

            cmbFilter.SelectedIndexChanged += (_, _) => ApplyFilter();
            txtSearch.TextChanged          += (_, _) => ApplyFilter();

            grid.SelectionChanged += (_, _) =>
            {
                if (grid.SelectedRows.Count == 0)
                {
                    BindHistoryItem(null);
                    return;
                }
                string id = grid.SelectedRows[0].Cells[0].Value?.ToString() ?? "";
                BindHistoryItem(filtered.FirstOrDefault(c => c.ComplaintNumber == id));
            };

            btnDetails.Click += (_, _) =>
            {
                if (selectedComplaint != null) ShowComplaintDetailsDialog(selectedComplaint);
            };
            btnImg.Click += (_, _) =>
            {
                if (selectedComplaint != null) ShowImageViewer(selectedComplaint);
            };

            ApplyFilter();

            page.Controls.AddRange([title, sub, filterCard, listCard, timelineCard]);

            void LayoutPage(object? sender, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 80) return;

                title.MaximumSize = new Size(w, 0);
                sub.MaximumSize   = new Size(w, 0);
                title.Location    = new Point(0, 0);
                sub.Location      = new Point(0, title.Bottom + 6);

                int y = sub.Bottom + 14;
                filterCard.SetBounds(0, y, w, 60);
                var fa = filterCard.DisplayRectangle;
                lblFilter.Location = new Point(fa.Left, fa.Top + 8);
                cmbFilter.Location = new Point(lblFilter.Right + 6, fa.Top + 4);
                lblSearch.Location = new Point(cmbFilter.Right + 16, fa.Top + 8);
                txtSearch.SetBounds(lblSearch.Right + 6, fa.Top + 4, Math.Max(140, Math.Min(280, fa.Right - lblSearch.Right - 10)), txtSearch.Height);

                y = filterCard.Bottom + 12;
                int tlH   = 210;
                int gridH = Math.Max(220, _contentArea.ClientSize.Height - y - tlH - 26);
                listCard.SetBounds(0, y, w, gridH);
                var la = listCard.DisplayRectangle;
                grid.SetBounds(la.Left, la.Top, la.Width, la.Height);
                emptyHistory.SetBounds(la.Left, la.Top, la.Width, la.Height);

                y = listCard.Bottom + 12;
                timelineCard.SetBounds(0, y, w, tlH);
                var ta = timelineCard.DisplayRectangle;
                btnImg.Location        = new Point(Math.Max(ta.Left, ta.Right - btnImg.Width), ta.Top);
                btnDetails.Location    = new Point(Math.Max(ta.Left, btnImg.Left - btnDetails.Width - 10), ta.Top);
                lblHistTitle.MaximumSize = new Size(Math.Max(120, btnDetails.Left - ta.Left - 12), 0);
                lblHistTitle.Location    = new Point(ta.Left, ta.Top + 4);
                int boxTop = Math.Max(lblHistTitle.Bottom, btnImg.Bottom) + 10;
                txtTimeline.SetBounds(ta.Left, boxTop, ta.Width, Math.Max(80, ta.Bottom - boxTop));

                page.Height = timelineCard.Bottom + 8;
            }

            page.Resize         += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
        }

        // =====================================================================
        // SECTION F: PROFILE
        // =====================================================================
        private void ShowProfile()
        {
            UpdateNavBadges();
            ResetContent();

            var page  = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };
            var title = AppTheme.TextLabel("Resident Tutor Profile", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel(
                "View your Resident Tutor account details and update your name, office/quarter, or password.",
                AppTheme.FontBody, AppTheme.TextMedium);

            var card = new SurfaceCard { Padding = new Padding(28, 24, 28, 24) };

            var lblId      = AppTheme.FieldLabel("Staff / RT ID");
            var txtId      = ReadOnlyInput(_currentUser.StudentId);
            var lblEmail   = AppTheme.FieldLabel("Institutional Email");
            var txtEmail   = ReadOnlyInput(_currentUser.Email);
            var lblRole    = AppTheme.FieldLabel("Role & Assigned Hostel");
            var txtRole    = ReadOnlyInput($"{RoleDisplayName} (RT)  ·  {_currentUser.HostelName}");

            var lblName    = AppTheme.FieldLabel("Full Name *");
            var txtName    = AppTheme.TextInput();
            txtName.Text   = _currentUser.FullName;
            txtName.BackColor = AppTheme.Background;

            var lblOffice  = AppTheme.FieldLabel("Office / Quarter *");
            var txtOffice  = AppTheme.TextInput();
            txtOffice.Text = _currentUser.RoomNumber;
            txtOffice.BackColor = AppTheme.Background;

            var lblPwdSec  = AppTheme.TextLabel("Change Password (optional — leave blank to keep current)", AppTheme.FontHeading3, AppTheme.TextDark);
            var lblCurPwd  = AppTheme.FieldLabel("Current Password");
            var txtCurPwd  = AppTheme.TextInput();
            txtCurPwd.BackColor = AppTheme.Background;
            txtCurPwd.UseSystemPasswordChar = true;

            var lblNewPwd  = AppTheme.FieldLabel("New Password (min 8 chars)");
            var txtNewPwd  = AppTheme.TextInput();
            txtNewPwd.BackColor = AppTheme.Background;
            txtNewPwd.UseSystemPasswordChar = true;

            var lblConfPwd = AppTheme.FieldLabel("Confirm New Password");
            var txtConfPwd = AppTheme.TextInput();
            txtConfPwd.BackColor = AppTheme.Background;
            txtConfPwd.UseSystemPasswordChar = true;

            var lblStatus  = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.Danger);
            var btnSave    = AppTheme.PrimaryButton("Save Profile Changes");

            btnSave.Click += async (_, _) =>
            {
                lblStatus.Text      = "";
                lblStatus.ForeColor = AppTheme.Danger;

                string newName   = txtName.Text.Trim();
                string newOffice = txtOffice.Text.Trim();
                string curPwd    = txtCurPwd.Text;
                string newPwd    = txtNewPwd.Text;
                string confPwd   = txtConfPwd.Text;

                if (string.IsNullOrWhiteSpace(newName) || string.IsNullOrWhiteSpace(newOffice))
                {
                    lblStatus.Text = "Full Name and Office / Quarter cannot be empty.";
                    return;
                }

                bool wantsPwdChange = !string.IsNullOrEmpty(curPwd) || !string.IsNullOrEmpty(newPwd) || !string.IsNullOrEmpty(confPwd);
                string? newHash = null;

                if (wantsPwdChange)
                {
                    if (!SecureHasher.Verify(curPwd, _currentUser.PasswordHash))
                    {
                        lblStatus.Text = "Current password is incorrect.";
                        return;
                    }
                    if (newPwd.Length < 8)
                    {
                        lblStatus.Text = "New password must be at least 8 characters.";
                        return;
                    }
                    if (newPwd != confPwd)
                    {
                        lblStatus.Text = "New password and confirmation do not match.";
                        return;
                    }
                    newHash = await Task.Run(() => SecureHasher.Hash(newPwd));
                }

                btnSave.Enabled = false;
                btnSave.Text    = "Saving…";

                try
                {
                    await Task.Run(() => _db.UpdateUserProfile(_currentUser.Id, newName, newOffice, newHash));
                    _currentUser.FullName   = newName;
                    _currentUser.RoomNumber = newOffice;
                    if (newHash != null) _currentUser.PasswordHash = newHash;

                    txtCurPwd.Text  = "";
                    txtNewPwd.Text  = "";
                    txtConfPwd.Text = "";

                    RefreshUserChrome();
                    lblStatus.ForeColor = AppTheme.Success;
                    lblStatus.Text      = "Profile updated successfully.";
                }
                catch (Exception ex)
                {
                    lblStatus.ForeColor = AppTheme.Danger;
                    lblStatus.Text      = $"Could not update profile: {ex.Message}";
                }
                finally
                {
                    btnSave.Enabled = true;
                    btnSave.Text    = "Save Profile Changes";
                }
            };

            card.Controls.AddRange([
                lblId, txtId, lblEmail, txtEmail, lblRole, txtRole,
                lblName, txtName, lblOffice, txtOffice,
                lblPwdSec, lblCurPwd, txtCurPwd, lblNewPwd, txtNewPwd, lblConfPwd, txtConfPwd,
                lblStatus, btnSave
            ]);

            page.Controls.AddRange([title, sub, card]);

            int inputH = Math.Max(40, AppTheme.FontBody.Height + 16);

            void LayoutPage(object? sender, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 80) return;

                title.MaximumSize = new Size(w, 0);
                sub.MaximumSize   = new Size(w, 0);
                title.Location    = new Point(0, 0);
                sub.Location      = new Point(0, title.Bottom + 6);

                int cardW = Math.Min(720, w);
                card.SetBounds(0, sub.Bottom + 18, cardW, card.Height);
                var area  = card.DisplayRectangle;
                int x     = area.Left;
                int y     = area.Top;
                int inner = area.Width;

                void PlaceField(Label lbl, Control box, int gapBefore)
                {
                    y += gapBefore;
                    lbl.MaximumSize = new Size(inner, 0);
                    lbl.Location    = new Point(x, y);
                    y = lbl.Bottom + 5;
                    box.SetBounds(x, y, inner, inputH);
                    y += inputH;
                }

                PlaceField(lblId,     txtId,     0);
                PlaceField(lblEmail,  txtEmail,  12);
                PlaceField(lblRole,   txtRole,   12);
                PlaceField(lblName,   txtName,   14);
                PlaceField(lblOffice, txtOffice, 12);

                y += 22;
                lblPwdSec.MaximumSize = new Size(inner, 0);
                lblPwdSec.Location    = new Point(x, y);
                y = lblPwdSec.Bottom + 4;

                PlaceField(lblCurPwd,  txtCurPwd,  8);
                PlaceField(lblNewPwd,  txtNewPwd,  10);
                PlaceField(lblConfPwd, txtConfPwd, 10);

                y += 14;
                lblStatus.MaximumSize = new Size(inner, 0);
                lblStatus.Location    = new Point(x, y);
                y = Math.Max(lblStatus.Bottom + 12, y + 24);

                btnSave.SetBounds(x, y, inner, AppTheme.ComfortableButtonHeight);
                y = btnSave.Bottom;

                int needed = y + card.Padding.Bottom + 10;
                if (card.Height != needed) card.Height = needed;
                card.Width  = cardW;
                page.Height = card.Bottom + 12;
            }

            page.Resize         += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
        }

        // =====================================================================
        // SHARED ACTION PANEL & DIALOGS
        // =====================================================================
        private sealed class ComplaintActionBundle
        {
            public SurfaceCard Card              { get; init; } = null!;
            public Complaint?  SelectedComplaint { get; set; }
            public Action<Complaint?> Bind       { get; init; } = null!;
            public Action             Layout     { get; init; } = null!;
        }

        private ComplaintActionBundle CreateComplaintActionCard(
            string actionButtonLabel,
            bool claimIfUnassigned,
            Action onMutated)
        {
            var actionCard  = new SurfaceCard { Padding = new Padding(20, 14, 20, 14) };
            var lblSelected = AppTheme.TextLabel("Select a complaint row above to manage or inspect it.", AppTheme.FontHeading3, AppTheme.TextDark);
            var lblDetails  = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.TextMedium);

            var lblStatus = AppTheme.TextLabel("Status:", AppTheme.FontLabel, AppTheme.TextMedium);
            var cmbStatus = MakeFilterCombo(["Pending", "In Progress", "Resolved", "Rejected"], 145);
            cmbStatus.Enabled = false;

            var lblRemark = AppTheme.TextLabel("Remark:", AppTheme.FontLabel, AppTheme.TextMedium);
            var txtRemark = new TextBox
            {
                Font            = AppTheme.FontBody,
                BackColor       = AppTheme.Background,
                ForeColor       = AppTheme.TextDark,
                BorderStyle     = BorderStyle.FixedSingle,
                PlaceholderText = "Add remark or action note…",
                Enabled         = false
            };

            var btnSave = AppTheme.PrimaryButton(actionButtonLabel);
            btnSave.AutoSize    = true;
            btnSave.Height      = 38;
            btnSave.MinimumSize = new Size(120, 38);
            btnSave.Enabled     = false;

            var btnClaim = AppTheme.GhostButton("Assign to Me");
            btnClaim.AutoSize    = true;
            btnClaim.Height      = 38;
            btnClaim.MinimumSize = new Size(115, 38);
            btnClaim.Enabled     = false;

            var btnDetails = AppTheme.GhostButton("Full Details");
            btnDetails.AutoSize    = true;
            btnDetails.Height      = 38;
            btnDetails.MinimumSize = new Size(105, 38);
            btnDetails.Enabled     = false;

            var btnImg = AppTheme.GhostButton("🖼️ Image");
            btnImg.AutoSize    = true;
            btnImg.Height      = 38;
            btnImg.MinimumSize = new Size(92, 38);
            btnImg.Enabled     = false;

            actionCard.Controls.AddRange([
                lblSelected, lblDetails,
                lblStatus, cmbStatus,
                lblRemark, txtRemark,
                btnSave, btnClaim, btnDetails, btnImg
            ]);

            ComplaintActionBundle bundle = null!;

            void Bind(Complaint? comp)
            {
                bundle.SelectedComplaint = comp;
                if (comp is null)
                {
                    lblSelected.Text      = "Select a complaint row above to manage or inspect it.";
                    lblSelected.ForeColor = AppTheme.TextDark;
                    lblDetails.Text       = "";
                    cmbStatus.Enabled     = false;
                    txtRemark.Enabled     = false;
                    txtRemark.Text        = "";
                    btnSave.Enabled       = false;
                    btnClaim.Enabled      = false;
                    btnDetails.Enabled    = false;
                    btnImg.Enabled        = false;
                    return;
                }

                string assigneeText = string.IsNullOrWhiteSpace(comp.AssignedToName) ? "Unassigned" : comp.AssignedToName;
                string emergTag     = comp.IsEmergency ? "  [EMERGENCY]" : "";
                lblSelected.Text      = $"{comp.ComplaintNumber} — {comp.Title}{emergTag}";
                lblSelected.ForeColor = comp.IsEmergency ? AppTheme.Danger : AppTheme.TextDark;
                lblDetails.Text =
                    $"Student: {comp.StudentName} ({FormatLocation(comp)})  ·  Category: {comp.Category}  ·  " +
                    $"Urgency: {comp.Urgency}  ·  Assigned: {assigneeText}  ·  Submitted: {comp.CreatedAt.ToLocalTime():dd MMM yyyy}\n" +
                    $"Description: {(string.IsNullOrWhiteSpace(comp.Description) ? "No description provided." : comp.Description)}";

                cmbStatus.SelectedIndex = (int)comp.Status;
                cmbStatus.Enabled       = true;
                txtRemark.Enabled       = true;
                btnSave.Enabled         = true;
                btnClaim.Enabled        = comp.AssignedToId != _currentUser.Id;
                btnDetails.Enabled      = true;
                btnImg.Enabled          = comp.ImageData != null || !string.IsNullOrEmpty(comp.ImagePath);
            }

            btnClaim.Click += (_, _) =>
            {
                var comp = bundle.SelectedComplaint;
                if (comp is null) return;

                _db.AssignComplaintToUser(comp.Id, _currentUser.Id, _currentUser.FullName, RoleDisplayName);
                ReloadData();
                UpdateNavBadges();
                onMutated();
                MessageBox.Show($"Complaint {comp.ComplaintNumber} is now assigned to you.",
                    "Complaint Assigned", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            btnSave.Click += (_, _) =>
            {
                var comp = bundle.SelectedComplaint;
                if (comp is null) return;

                var newStatus = (ComplaintStatus)cmbStatus.SelectedIndex;
                string remark = txtRemark.Text.Trim();

                if (newStatus == comp.Status && string.IsNullOrWhiteSpace(remark))
                {
                    MessageBox.Show("Change the status or enter a remark before saving.",
                        "Nothing to Update", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                if (newStatus == comp.Status)
                {
                    _db.AddComplaintRemark(comp.Id, _currentUser.Id, _currentUser.FullName, RoleDisplayName, remark, newStatus);
                }
                else
                {
                    _db.UpdateComplaintWithRemark(
                        comp.Id, newStatus, _currentUser.Id, _currentUser.FullName, RoleDisplayName, remark, claimIfUnassigned);
                }

                txtRemark.Text = "";
                ReloadData();
                UpdateNavBadges();
                onMutated();
                MessageBox.Show($"Complaint {comp.ComplaintNumber} updated successfully.",
                    "Update Saved", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
                if (aa.Width < 120) return;

                lblSelected.MaximumSize = new Size(aa.Width, 0);
                lblDetails.MaximumSize  = new Size(aa.Width, 0);
                lblSelected.Location    = new Point(aa.Left, aa.Top);
                lblDetails.Location     = new Point(aa.Left, lblSelected.Bottom + 4);

                int row1Y = Math.Max(lblDetails.Bottom + 12, aa.Bottom - 88);
                lblStatus.Location = new Point(aa.Left, row1Y + 7);
                cmbStatus.Location = new Point(lblStatus.Right + 6, row1Y + 3);
                lblRemark.Location = new Point(cmbStatus.Right + 14, row1Y + 7);
                int remarkW = Math.Max(140, aa.Right - lblRemark.Right - 8);
                txtRemark.SetBounds(lblRemark.Right + 6, row1Y + 3, remarkW, 32);

                int row2Y = row1Y + 42;
                btnSave.Location    = new Point(aa.Left, row2Y);
                btnClaim.Location   = new Point(btnSave.Right + 10, row2Y);
                btnDetails.Location = new Point(btnClaim.Right + 10, row2Y);
                btnImg.Location     = new Point(btnDetails.Right + 10, row2Y);
            }

            bundle = new ComplaintActionBundle
            {
                Card   = actionCard,
                Bind   = Bind,
                Layout = Layout
            };
            return bundle;
        }

        private void ShowComplaintDetailsDialog(Complaint complaint)
        {
            var remarks = _db.GetComplaintRemarks(complaint.Id);

            using var dlg = new Form
            {
                Text            = $"{complaint.ComplaintNumber} — Complaint Details",
                Size            = new Size(760, 640),
                MinimumSize     = new Size(600, 480),
                StartPosition   = FormStartPosition.CenterParent,
                BackColor       = AppTheme.Background,
                FormBorderStyle = FormBorderStyle.Sizable,
                ShowIcon        = false
            };

            var content = new Panel
            {
                Dock       = DockStyle.Fill,
                AutoScroll = true,
                Padding    = new Padding(20)
            };

            var card = new SurfaceCard
            {
                Dock    = DockStyle.Top,
                Padding = new Padding(20),
                Accent  = complaint.IsEmergency ? AppTheme.Danger : AppTheme.Primary
            };

            string assignee = string.IsNullOrWhiteSpace(complaint.AssignedToName) ? "Unassigned" : complaint.AssignedToName;
            var lblTitle = AppTheme.TextLabel($"{complaint.ComplaintNumber} — {complaint.Title}", AppTheme.FontHeading2,
                complaint.IsEmergency ? AppTheme.Danger : AppTheme.TextDark);
            var lblMeta = AppTheme.TextLabel(
                $"Status: {AppTheme.StatusLabel(complaint.Status)}   ·   Urgency: {complaint.Urgency}   ·   Priority Score: {complaint.Priority:F1}\n" +
                $"Student: {complaint.StudentName}   ·   Location: {complaint.HostelName}, {FormatLocation(complaint)}\n" +
                $"Category: {complaint.Category}   ·   Reports: {1 + complaint.DuplicateCount}   ·   Assigned To: {assignee}\n" +
                $"Submitted: {complaint.CreatedAt.ToLocalTime():dd MMM yyyy HH:mm}" +
                (complaint.UpdatedAt.HasValue ? $"   ·   Updated: {complaint.UpdatedAt.Value.ToLocalTime():dd MMM yyyy HH:mm}" : ""),
                AppTheme.FontBodySmall, AppTheme.TextMedium);

            var lblDescCap = AppTheme.FieldLabel("Description");
            var txtDesc    = new TextBox
            {
                Multiline   = true,
                ReadOnly    = true,
                ScrollBars  = ScrollBars.Vertical,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor   = AppTheme.Background,
                ForeColor   = AppTheme.TextDark,
                Font        = AppTheme.FontBody,
                Text        = string.IsNullOrWhiteSpace(complaint.Description) ? "No description provided." : complaint.Description
            };

            var lblRemCap = AppTheme.FieldLabel($"Remarks & Progress Timeline ({remarks.Count})");
            var txtRem    = new TextBox
            {
                Multiline   = true,
                ReadOnly    = true,
                ScrollBars  = ScrollBars.Vertical,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor   = AppTheme.Background,
                ForeColor   = AppTheme.TextDark,
                Font        = AppTheme.FontBodySmall,
                Text        = remarks.Count == 0
                    ? "No remarks or updates recorded yet."
                    : string.Join("\r\n\r\n", remarks.Select(r =>
                    {
                        string snap = r.StatusSnapshot.HasValue ? $" [{AppTheme.StatusLabel(r.StatusSnapshot.Value)}]" : "";
                        return $"{r.CreatedAt.ToLocalTime():dd MMM yyyy HH:mm} · {r.AuthorName} ({r.AuthorRole}){snap}\r\n   {r.Remark}";
                    }))
            };

            card.Controls.AddRange([lblTitle, lblMeta, lblDescCap, txtDesc, lblRemCap, txtRem]);

            void LayoutCard(object? s, EventArgs e)
            {
                int inner = Math.Max(200, card.DisplayRectangle.Width);
                var area  = card.DisplayRectangle;
                lblTitle.MaximumSize = new Size(inner, 0);
                lblMeta.MaximumSize  = new Size(inner, 0);
                lblTitle.Location    = new Point(area.Left, area.Top);
                lblMeta.Location     = new Point(area.Left, lblTitle.Bottom + 8);
                lblDescCap.Location  = new Point(area.Left, lblMeta.Bottom + 14);
                txtDesc.SetBounds(area.Left, lblDescCap.Bottom + 4, inner, 110);
                lblRemCap.Location   = new Point(area.Left, txtDesc.Bottom + 14);
                txtRem.SetBounds(area.Left, lblRemCap.Bottom + 4, inner, 180);
                card.Height = txtRem.Bottom + card.Padding.Bottom + 8;
            }
            card.Resize += LayoutCard;

            var bottom = new Panel
            {
                Dock      = DockStyle.Bottom,
                Height    = 54,
                BackColor = AppTheme.Surface,
                Padding   = new Padding(20, 8, 20, 8)
            };
            var btnViewImg = AppTheme.GhostButton("🖼️ View Attachment");
            btnViewImg.AutoSize = true;
            btnViewImg.Dock     = DockStyle.Left;
            btnViewImg.Visible  = complaint.ImageData != null || !string.IsNullOrEmpty(complaint.ImagePath);
            btnViewImg.Click += (_, _) => ShowImageViewer(complaint);

            var btnClose = AppTheme.PrimaryButton("Close");
            btnClose.Dock  = DockStyle.Right;
            btnClose.Width = 100;
            btnClose.Click += (_, _) => dlg.Close();

            bottom.Controls.Add(btnViewImg);
            bottom.Controls.Add(btnClose);

            content.Controls.Add(card);
            dlg.Controls.Add(content);
            dlg.Controls.Add(bottom);
            LayoutCard(card, EventArgs.Empty);
            dlg.ShowDialog(this);
        }

        // =====================================================================
        // GRIDS & HELPERS
        // =====================================================================
        private DataGridView BuildComplaintsGrid(List<Complaint> source, int? limit, bool highlightEmergency)
        {
            var grid = CreateBaseGrid();

            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colId",       HeaderText = "ID",         FillWeight = 11 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colTitle",    HeaderText = "Title",      FillWeight = 20 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStudent",  HeaderText = "Student",    FillWeight = 13 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colRoom",     HeaderText = "Room/Floor", FillWeight = 11 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colCat",      HeaderText = "Category",   FillWeight = 12 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colUrgency",  HeaderText = "Priority",   FillWeight = 10 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colDate",     HeaderText = "Submitted",  FillWeight = 10 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colAssigned", HeaderText = "Assigned",   FillWeight = 11 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStatus",   HeaderText = "Status",     FillWeight = 10 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colImg",      HeaderText = "Image",      FillWeight = 8  });

            grid.CellFormatting += (_, e) =>
            {
                if (e.RowIndex < 0 || e.CellStyle is null) return;

                string urgencyVal = grid.Rows[e.RowIndex].Cells[5].Value?.ToString() ?? "";
                bool isCritical   = urgencyVal.StartsWith("Critical", StringComparison.OrdinalIgnoreCase);

                if (highlightEmergency && isCritical)
                {
                    e.CellStyle.BackColor = ColorTranslator.FromHtml("#FFF3F3");
                }

                if (e.ColumnIndex == 5)
                {
                    if (isCritical)
                    {
                        e.CellStyle.Font      = _boldFont;
                        e.CellStyle.ForeColor = AppTheme.Danger;
                    }
                    else if (urgencyVal.StartsWith("High", StringComparison.OrdinalIgnoreCase))
                    {
                        e.CellStyle.Font      = _boldFont;
                        e.CellStyle.ForeColor = AppTheme.Warning;
                    }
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
                string priorityCell = c.IsEmergency ? $"Critical ({c.Priority:F0})" : $"{c.Urgency} ({c.Priority:F0})";
                string assignedCell = string.IsNullOrWhiteSpace(c.AssignedToName) ? "Unassigned" : c.AssignedToName;
                string imgCell      = (c.ImageData != null || !string.IsNullOrEmpty(c.ImagePath)) ? "🖼️ View" : "—";

                grid.Rows.Add(
                    c.ComplaintNumber,
                    c.Title,
                    c.StudentName,
                    FormatLocation(c),
                    c.Category,
                    priorityCell,
                    c.CreatedAt.ToLocalTime().ToString("dd MMM yyyy"),
                    assignedCell,
                    AppTheme.StatusLabel(c.Status),
                    imgCell);
            }
        }

        private DataGridView BuildStudentsGrid()
        {
            var grid = CreateBaseGrid();
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colName",   HeaderText = "Student Name",     FillWeight = 22 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colReg",    HeaderText = "Registration No.", FillWeight = 16 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colRoom",   HeaderText = "Room",             FillWeight = 10 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colEmail",  HeaderText = "Contact Email",    FillWeight = 24 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colTotal",  HeaderText = "Total",            FillWeight = 9  });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colActive", HeaderText = "Active",           FillWeight = 9  });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colEmerg",  HeaderText = "Emergency",        FillWeight = 10 });

            grid.CellFormatting += (_, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == 6 && e.CellStyle is not null &&
                    int.TryParse(e.Value?.ToString(), out int emerg) && emerg > 0)
                {
                    e.CellStyle.Font      = _boldFont;
                    e.CellStyle.ForeColor = AppTheme.Danger;
                }
            };
            return grid;
        }

        private static void PopulateStudentsGrid(DataGridView grid, List<StudentSummary> students)
        {
            grid.Rows.Clear();
            foreach (var s in students)
            {
                grid.Rows.Add(
                    s.FullName,
                    s.RegistrationNumber,
                    s.RoomNumber,
                    s.Email,
                    s.TotalComplaints.ToString(),
                    s.ActiveComplaints.ToString(),
                    s.EmergencyComplaints.ToString());
            }
        }

        private DataGridView BuildHistoryGrid()
        {
            var grid = CreateBaseGrid();
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colId",      HeaderText = "ID",           FillWeight = 11 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colTitle",   HeaderText = "Title",        FillWeight = 22 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStudent", HeaderText = "Student",      FillWeight = 15 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colCat",     HeaderText = "Category",     FillWeight = 13 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colUrg",     HeaderText = "Priority",     FillWeight = 10 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStatus",  HeaderText = "Final Status", FillWeight = 11 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colUpdated", HeaderText = "Last Updated", FillWeight = 11 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colRemarks", HeaderText = "Remarks",      FillWeight = 7  });

            grid.CellFormatting += (_, e) =>
            {
                if (e.RowIndex < 0 || e.CellStyle is null) return;
                if (e.ColumnIndex == 4 && e.Value?.ToString() == "Critical")
                {
                    e.CellStyle.Font      = _boldFont;
                    e.CellStyle.ForeColor = AppTheme.Danger;
                }
                if (e.ColumnIndex == 5 && e.Value is string status)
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
            };

            grid.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex < 0) return;
                string id = grid.Rows[e.RowIndex].Cells[0].Value?.ToString() ?? "";
                var comp = _allComplaints.FirstOrDefault(c => c.ComplaintNumber == id);
                if (comp != null) ShowComplaintDetailsDialog(comp);
            };

            return grid;
        }

        private static void PopulateHistoryGrid(
            DataGridView grid,
            List<Complaint> items,
            Dictionary<int, List<ComplaintRemark>> remarksByComplaint)
        {
            grid.Rows.Clear();
            foreach (var c in items)
            {
                int count = remarksByComplaint.TryGetValue(c.Id, out var rl) ? rl.Count : 0;
                DateTime lastDt = (c.UpdatedAt ?? c.CreatedAt).ToLocalTime();

                grid.Rows.Add(
                    c.ComplaintNumber,
                    c.Title,
                    c.StudentName,
                    c.Category,
                    c.Urgency.ToString(),
                    AppTheme.StatusLabel(c.Status),
                    lastDt.ToString("dd MMM yyyy"),
                    count.ToString());
            }
        }

        private static DataGridView CreateBaseGrid()
        {
            var grid = new DataGridView
            {
                ReadOnly                  = true,
                AllowUserToAddRows        = false,
                AllowUserToDeleteRows     = false,
                AllowUserToResizeRows     = false,
                MultiSelect               = false,
                BorderStyle               = BorderStyle.None,
                BackgroundColor           = AppTheme.Surface,
                GridColor                 = AppTheme.Border,
                Font                      = AppTheme.FontBody,
                RowHeadersVisible         = false,
                AutoSizeColumnsMode       = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode             = DataGridViewSelectionMode.FullRowSelect,
                CellBorderStyle           = DataGridViewCellBorderStyle.SingleHorizontal,
                EnableHeadersVisualStyles = false,
                ScrollBars                = ScrollBars.Vertical
            };

            int rowH  = Math.Max(42, AppTheme.FontBody.Height + 22);
            int headH = Math.Max(40, AppTheme.FontBodySmall.Height + 22);
            grid.RowTemplate.Height                      = rowH;
            grid.ColumnHeadersHeightSizeMode             = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersHeight                     = headH;
            grid.DefaultCellStyle.BackColor              = AppTheme.Surface;
            grid.DefaultCellStyle.ForeColor              = AppTheme.TextDark;
            grid.DefaultCellStyle.SelectionBackColor     = ColorTranslator.FromHtml("#E7F4F0");
            grid.DefaultCellStyle.SelectionForeColor     = AppTheme.TextDark;
            grid.DefaultCellStyle.Padding                = new Padding(6, 4, 6, 4);
            grid.AlternatingRowsDefaultCellStyle.BackColor = ColorTranslator.FromHtml("#F6FBFA");
            grid.ColumnHeadersDefaultCellStyle.BackColor = ColorTranslator.FromHtml("#F3F7F6");
            grid.ColumnHeadersDefaultCellStyle.ForeColor = AppTheme.TextMedium;
            grid.ColumnHeadersDefaultCellStyle.Font      = AppTheme.FontBodySmall;
            grid.ColumnHeadersDefaultCellStyle.Padding   = new Padding(6, 4, 6, 4);
            grid.ColumnHeadersBorderStyle                = DataGridViewHeaderBorderStyle.None;
            return grid;
        }

        private static SurfaceCard MakeStatCard(string caption, string glyph, Color accent, out Label value)
        {
            var card = new SurfaceCard { Accent = accent, Padding = new Padding(16, 18, 14, 14) };
            var cap  = AppTheme.TextLabel(caption, AppTheme.FontBodySmall, AppTheme.TextMedium);
            value    = AppTheme.TextLabel("0", AppTheme.FontStat, AppTheme.TextDark);
            var icon = AppTheme.GlyphLabel(glyph, 18f, accent);
            card.Controls.Add(cap);
            card.Controls.Add(value);
            card.Controls.Add(icon);
            var number = value;
            card.Resize += (_, _) =>
            {
                var area = card.DisplayRectangle;
                icon.Location   = new Point(area.Right - icon.Width, area.Top);
                cap.MaximumSize = new Size(Math.Max(48, icon.Left - area.Left - 8), 0);
                cap.Location    = new Point(area.Left, area.Top + 2);
                number.Location = new Point(area.Left, cap.Bottom + 8);
            };
            return card;
        }

        private static Control BuildEmptyState(string heading, string message)
        {
            var wrap = new Panel { BackColor = Color.Transparent };
            var icon = AppTheme.GlyphLabel(AppTheme.IconList, 26f, AppTheme.Primary);
            var h    = AppTheme.TextLabel(heading, AppTheme.FontHeading3, AppTheme.TextDark);
            var m    = AppTheme.TextLabel(message, AppTheme.FontBody, AppTheme.TextMedium);
            wrap.Controls.Add(icon);
            wrap.Controls.Add(h);
            wrap.Controls.Add(m);
            wrap.Resize += (_, _) =>
            {
                int inner = Math.Max(120, wrap.Width - 48);
                h.MaximumSize = new Size(inner, 0);
                m.MaximumSize = new Size(inner, 0);
                int block = icon.Height + 12 + h.Height + 6 + m.Height;
                int y = Math.Max(16, (wrap.Height - block) / 2);
                icon.Location = new Point((wrap.Width - icon.Width) / 2, y);
                h.Location    = new Point((wrap.Width - h.Width) / 2, icon.Bottom + 12);
                m.Location    = new Point((wrap.Width - m.Width) / 2, h.Bottom + 6);
            };
            return wrap;
        }

        private static ComboBox MakeFilterCombo(string[] items, int width)
        {
            var cb = new ComboBox
            {
                Font          = AppTheme.FontBody,
                BackColor     = AppTheme.Background,
                ForeColor     = AppTheme.TextDark,
                FlatStyle     = FlatStyle.Popup,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width         = width
            };
            cb.Items.AddRange(items);
            if (items.Length > 0) cb.SelectedIndex = 0;
            return cb;
        }

        private static TextBox ReadOnlyInput(string text) => new()
        {
            Text        = text,
            ReadOnly    = true,
            Font        = AppTheme.FontBody,
            BackColor   = ColorTranslator.FromHtml("#E9EFEA"),
            ForeColor   = AppTheme.TextDark,
            BorderStyle = BorderStyle.FixedSingle,
            Height      = AppTheme.InputHeight
        };

        private static string FormatLocation(Complaint c)
        {
            string room = string.IsNullOrWhiteSpace(c.RoomNumber) ? "—" : $"Room {c.RoomNumber}";
            if (!string.IsNullOrWhiteSpace(c.FloorName))
                return $"{c.FloorName} · {room}";

            if (!string.IsNullOrWhiteSpace(c.RoomNumber) && char.IsDigit(c.RoomNumber.Trim()[0]))
            {
                char firstDigit = c.RoomNumber.Trim()[0];
                if (firstDigit is '1' or '2' or '3')
                    return $"Floor {firstDigit} · {room}";
            }
            return room;
        }

        private void ShowImageViewer(Complaint complaint)
        {
            Image? img = null;
            if (complaint.ImageData != null && complaint.ImageData.Length > 0)
            {
                try
                {
                    using var ms = new MemoryStream(complaint.ImageData);
                    img = new Bitmap(ms);
                }
                catch { }
            }

            if (img == null && !string.IsNullOrEmpty(complaint.ImagePath))
            {
                string path = Path.Combine(AppSettings.UploadsDirectory, complaint.ImagePath);
                if (File.Exists(path))
                {
                    try
                    {
                        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        img = new Bitmap(fs);
                    }
                    catch { }
                }
            }

            if (img == null)
            {
                MessageBox.Show("Image could not be retrieved from the database.",
                    "Image Not Found", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            using var viewer = new Form
            {
                Text            = $"{complaint.ComplaintNumber} — Attachment",
                Size            = new Size(820, 640),
                MinimumSize     = new Size(500, 400),
                StartPosition   = FormStartPosition.CenterParent,
                BackColor       = AppTheme.Surface,
                FormBorderStyle = FormBorderStyle.Sizable,
                ShowIcon        = false
            };

            var pic = new PictureBox
            {
                Dock      = DockStyle.Fill,
                Image     = img,
                SizeMode  = PictureBoxSizeMode.Zoom,
                BackColor = Color.FromArgb(20, 26, 25)
            };

            var bottomBar = new Panel
            {
                Dock      = DockStyle.Bottom,
                Height    = 52,
                BackColor = AppTheme.Background,
                Padding   = new Padding(16, 8, 16, 8)
            };

            var lblInfo = AppTheme.TextLabel(
                $"{complaint.ComplaintNumber}   ·   {complaint.Title}   ·   {complaint.Category} ({complaint.HostelName}, {FormatLocation(complaint)})",
                AppTheme.FontBodySmall, AppTheme.TextMedium);
            lblInfo.Dock      = DockStyle.Left;
            lblInfo.TextAlign = ContentAlignment.MiddleLeft;

            var btnClose = AppTheme.PrimaryButton("Close");
            btnClose.Dock  = DockStyle.Right;
            btnClose.Width = 90;
            btnClose.Click += (_, _) => viewer.Close();

            bottomBar.Controls.Add(lblInfo);
            bottomBar.Controls.Add(btnClose);
            viewer.Controls.Add(pic);
            viewer.Controls.Add(bottomBar);
            viewer.FormClosed += (_, _) => img.Dispose();
            viewer.ShowDialog(this);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (!_isLoggingOut)
            {
                _server.Stop();
                _server.Dispose();
                _boldFont.Dispose();
            }
            base.OnFormClosed(e);
        }
    }
}
