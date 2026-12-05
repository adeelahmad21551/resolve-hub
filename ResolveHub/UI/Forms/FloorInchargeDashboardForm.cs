using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using ResolveHub.Config;
using ResolveHub.Core.Engine;
using ResolveHub.Core.Models;
using ResolveHub.Data;
using ResolveHub.Network;
using ResolveHub.UI.Theme;

namespace ResolveHub.UI.Forms
{
    public sealed class FloorInchargeDashboardForm : Form
    {
        public event EventHandler? LoggedOut;

        private readonly DatabaseService _db;
        private readonly User            _currentUser;
        private readonly ComplaintEngine _engine = new();
        private readonly LocalTcpServer  _server = new();
        private readonly Font            _statusFont;

        private List<Complaint> _allComplaints = [];
        private bool            _isLoggingOut  = false;

        private Panel _contentArea   = null!;
        private Panel _activeSideBtn = null!;
        private Panel _navDashboard  = null!;
        private Panel _navManage     = null!;

        private Label _statTotal      = null!;
        private Label _statPending    = null!;
        private Label _statInProgress = null!;
        private Label _statResolved   = null!;

        public FloorInchargeDashboardForm(DatabaseService db, User user)
        {
            _db          = db   ?? throw new ArgumentNullException(nameof(db));
            _currentUser = user ?? throw new ArgumentNullException(nameof(user));
            _statusFont  = new Font(AppTheme.FontBody, FontStyle.Bold);

            LoadData();
            InitializeComponent();
            _server.Start();
        }

        private void LoadData()
        {
            _allComplaints = _db.GetAllComplaints();
            foreach (var c in _allComplaints)
                _engine.Ingest(c);
        }

        private List<Complaint> GetOrderedComplaints() => _engine.GetAllByPriority().ToList();

        private bool MatchesMyFloor(Complaint c)
        {
            if (c.FloorName.Equals(_currentUser.RoomNumber, StringComparison.OrdinalIgnoreCase))
                return true;

            string floorDigit = _currentUser.RoomNumber switch
            {
                "Floor 1" => "1",
                "Floor 2" => "2",
                "Floor 3" => "3",
                _         => ""
            };
            return !string.IsNullOrEmpty(floorDigit) &&
                   c.RoomNumber.Trim().StartsWith(floorDigit, StringComparison.Ordinal);
        }

        private void InitializeComponent()
        {
            Text            = $"Resolve Hub — Floor Incharge Dashboard ({_currentUser.RoomNumber})";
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
            _navDashboard = AddNavItem(nav, AppTheme.IconHome, "Priority Queue",    ShowDashboard, true);
            _navManage    = AddNavItem(nav, AppTheme.IconList, "Manage Complaints", ShowManageComplaints);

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
            var name = AppTheme.TextLabel(_currentUser.FullName, AppTheme.FontNavActive, Color.White);
            var role = AppTheme.TextLabel($"Floor Incharge ({_currentUser.RoomNumber})  ·  {_currentUser.StudentId}",
                           AppTheme.FontCaption, ColorTranslator.FromHtml("#B7D9D1"));

            userPanel.Controls.Add(name);
            userPanel.Controls.Add(role);
            userPanel.Resize += (_, _) =>
            {
                var area = userPanel.DisplayRectangle;
                name.MaximumSize = new Size(area.Width, 0);
                role.MaximumSize = new Size(area.Width, 0);
                name.Location    = new Point(area.Left, area.Top);
                role.Location    = new Point(area.Left, name.Bottom + 2);
            };
            return userPanel;
        }

        private void PerformLogout()
        {
            _isLoggingOut = true;
            _server.Stop();
            _server.Dispose();
            _statusFont.Dispose();
            LoggedOut?.Invoke(this, EventArgs.Empty);
            Close();
        }

        private Panel BuildTopBar()
        {
            var bar = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Surface, Padding = new Padding(28, 0, 28, 0) };
            bar.Paint += (_, e) =>
            {
                using var pen = new Pen(AppTheme.Border, 1);
                e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1);
            };
            var who = new Label
            {
                Text      = $"Floor Incharge ({_currentUser.RoomNumber}): {_currentUser.FullName}   ·   {AppSettings.HostelName}",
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
            bar.Controls.Add(who);
            bar.Controls.Add(version);
            return bar;
        }

        private Panel AddNavItem(FlowLayoutPanel parent, string glyph, string caption, Action onClick, bool isActive = false)
        {
            int iconBox = AppTheme.IconFont(13f).Height + 8;
            int navH    = Math.Max(48, Math.Max(iconBox, AppTheme.FontNav.Height) + 18);

            var btn = new Panel
            {
                Width     = AppTheme.SidebarWidth,
                Height    = navH,
                BackColor = isActive ? AppTheme.Primary : Color.Transparent,
                Cursor    = Cursors.Hand,
                Margin    = new Padding(0, 3, 0, 3)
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

        private void ShowDashboard()
        {
            ResetContent();

            var ordered = GetOrderedComplaints();
            var topUnresolved = ordered
                .Where(c => c.Status == ComplaintStatus.Pending || c.Status == ComplaintStatus.InProgress)
                .OrderByDescending(c => c.Priority)
                .FirstOrDefault();

            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };

            var title = AppTheme.TextLabel("Floor Incharge Dashboard", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel(
                $"{_currentUser.RoomNumber} · {AppSettings.HostelName} — grievances ranked by Max-Heap priority score.",
                AppTheme.FontBody, AppTheme.TextMedium);
            var date  = AppTheme.TextLabel(DateTime.Now.ToString("dddd, dd MMM yyyy"), AppTheme.FontBody, AppTheme.TextMedium);
            var manageBtn = AppTheme.PrimaryButton("Manage complaints");
            manageBtn.AutoSize = true;
            manageBtn.Click += (_, _) => Go(_navManage, ShowManageComplaints);

            int statH = Math.Max(132, AppTheme.FontBodySmall.Height + AppTheme.FontStat.Height + 64);
            var totalCard = MakeStatCard("Total Complaints", AppTheme.IconStack,  AppTheme.Primary,    out _statTotal);
            var pendCard  = MakeStatCard("Pending",          AppTheme.IconClock,  AppTheme.Pending,    out _statPending);
            var progCard  = MakeStatCard("In Progress",      AppTheme.IconWrench, AppTheme.InProgress, out _statInProgress);
            var doneCard  = MakeStatCard("Resolved",         AppTheme.IconCheck,  AppTheme.Resolved,   out _statResolved);
            SurfaceCard[] cards = [totalCard, pendCard, progCard, doneCard];

            var alertCard = new SurfaceCard
            {
                Accent  = topUnresolved is not null ? AppTheme.Warning : AppTheme.Success,
                Padding = new Padding(18, 16, 18, 14)
            };
            string alertTitleText = topUnresolved is not null
                ? $"Highest Priority Unresolved: {topUnresolved.ComplaintNumber} — {topUnresolved.Title}"
                : "All caught up — no pending or in-progress complaints";
            string alertMetaText = topUnresolved is not null
                ? $"Category: {topUnresolved.Category}  ·  Room {topUnresolved.RoomNumber}  ·  Urgency: {topUnresolved.Urgency}  ·  Reports: {1 + topUnresolved.DuplicateCount}  ·  Priority Score: {topUnresolved.Priority:F1}"
                : "New student submissions will appear at the top of the priority queue automatically.";

            var alertTitle = AppTheme.TextLabel(alertTitleText, AppTheme.FontHeading3, AppTheme.TextDark);
            var alertMeta  = AppTheme.TextLabel(alertMetaText, AppTheme.FontBodySmall, AppTheme.TextMedium);
            alertCard.Controls.Add(alertTitle);
            alertCard.Controls.Add(alertMeta);

            var queueCard  = new SurfaceCard();
            var queueTitle = AppTheme.TextLabel("Priority Queue (Max-Heap Order)", AppTheme.FontHeading3, AppTheme.TextDark);
            var queueSub   = AppTheme.TextLabel("Sorted by (Urgency × 10) + (Hours Pending × 1.5) + (Duplicates × 5).", AppTheme.FontBodySmall, AppTheme.TextMedium);
            var viewAll    = new LinkLabel
            {
                Text            = "Update status →",
                AutoSize        = true,
                Font            = AppTheme.FontBody,
                LinkColor       = AppTheme.Primary,
                ActiveLinkColor = AppTheme.PrimaryDark,
                LinkBehavior    = LinkBehavior.HoverUnderline,
                BackColor       = Color.Transparent
            };
            viewAll.LinkClicked += (_, _) => Go(_navManage, ShowManageComplaints);

            Control grid = ordered.Count == 0
                ? BuildEmptyState("No complaints filed yet", $"When students in {AppSettings.HostelName} submit issues, they will rank here by priority.")
                : BuildComplaintsGrid(ordered, null);

            page.Controls.Add(title);
            page.Controls.Add(sub);
            page.Controls.Add(date);
            page.Controls.Add(manageBtn);
            foreach (var card in cards) page.Controls.Add(card);
            page.Controls.Add(alertCard);
            queueCard.Controls.Add(queueTitle);
            queueCard.Controls.Add(queueSub);
            queueCard.Controls.Add(viewAll);
            queueCard.Controls.Add(grid);
            page.Controls.Add(queueCard);

            void LayoutPage(object? sender, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 80) return;
                int textW = Math.Max(180, w - 240);
                title.MaximumSize   = new Size(textW, 0);
                sub.MaximumSize     = new Size(textW, 0);
                title.Location      = new Point(0, 0);
                sub.Location        = new Point(0, title.Bottom + 6);
                date.Location       = new Point(Math.Max(0, w - date.Width), 4);
                manageBtn.Location  = new Point(Math.Max(0, w - manageBtn.Width), Math.Max(sub.Top, sub.Bottom - manageBtn.Height));

                int y = Math.Max(sub.Bottom, manageBtn.Bottom) + 22;
                int gap = 16;
                int cardW = Math.Max(120, (w - gap * 3) / 4);
                for (int i = 0; i < cards.Length; i++)
                    cards[i].SetBounds(i * (cardW + gap), y, cardW, statH);

                y += statH + 18;
                alertTitle.MaximumSize = new Size(Math.Max(120, w - 40), 0);
                alertMeta.MaximumSize  = new Size(Math.Max(120, w - 40), 0);
                alertTitle.Location    = new Point(alertCard.Padding.Left, alertCard.Padding.Top);
                alertMeta.Location     = new Point(alertCard.Padding.Left, alertTitle.Bottom + 4);
                int alertH = alertMeta.Bottom + alertCard.Padding.Bottom;
                alertCard.SetBounds(0, y, w, alertH);

                y += alertH + 18;
                int queueH = Math.Max(320, _contentArea.ClientSize.Height - y - 8);
                queueCard.SetBounds(0, y, w, queueH);
                page.Height = queueCard.Bottom + 4;

                var area = queueCard.DisplayRectangle;
                queueTitle.Location  = new Point(area.Left, area.Top);
                viewAll.Location     = new Point(Math.Max(area.Left, area.Right - viewAll.Width), area.Top + 2);
                queueSub.MaximumSize = new Size(Math.Max(80, viewAll.Left - area.Left - 12), 0);
                queueSub.Location    = new Point(area.Left, queueTitle.Bottom + 4);
                int listTop = queueSub.Bottom + 14;
                grid.SetBounds(area.Left, listTop, area.Width, Math.Max(80, area.Bottom - listTop));
            }

            page.Resize         += LayoutPage;
            queueCard.Resize    += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);

            _statTotal.Text      = ordered.Count.ToString();
            _statPending.Text    = ordered.Count(c => c.Status == ComplaintStatus.Pending).ToString();
            _statInProgress.Text = ordered.Count(c => c.Status == ComplaintStatus.InProgress).ToString();
            _statResolved.Text   = ordered.Count(c => c.Status == ComplaintStatus.Resolved).ToString();
        }

        private void ShowManageComplaints()
        {
            ResetContent();

            var page  = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };
            var title = AppTheme.TextLabel("Manage Complaints", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel(
                $"Filter {AppSettings.HostelName} grievances, inspect attached photos, and update resolution status.",
                AppTheme.FontBody, AppTheme.TextMedium);

            var filterCard = new SurfaceCard { Padding = new Padding(18, 14, 18, 14) };
            var lblScope   = AppTheme.TextLabel("Scope:", AppTheme.FontLabel, AppTheme.TextMedium);
            var cmbScope   = new ComboBox
            {
                Font          = AppTheme.FontBody,
                BackColor     = AppTheme.Background,
                ForeColor     = AppTheme.TextDark,
                FlatStyle     = FlatStyle.Popup,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width         = 140
            };
            cmbScope.Items.AddRange(["All Hostel", $"My Floor ({_currentUser.RoomNumber})"]);
            cmbScope.SelectedIndex = 0;

            var lblFilter = AppTheme.TextLabel("Status:", AppTheme.FontLabel, AppTheme.TextMedium);
            var cmbStatusFilter = new ComboBox
            {
                Font          = AppTheme.FontBody,
                BackColor     = AppTheme.Background,
                ForeColor     = AppTheme.TextDark,
                FlatStyle     = FlatStyle.Popup,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width         = 145
            };
            cmbStatusFilter.Items.AddRange(["All", "Pending", "In Progress", "Resolved", "Rejected"]);
            cmbStatusFilter.SelectedIndex = 0;

            var lblSearch = AppTheme.TextLabel("Search (Trie):", AppTheme.FontLabel, AppTheme.TextMedium);
            var txtSearch = new TextBox
            {
                Font            = AppTheme.FontBody,
                BackColor       = AppTheme.Background,
                ForeColor       = AppTheme.TextDark,
                BorderStyle     = BorderStyle.FixedSingle,
                PlaceholderText = "Type category or keyword…",
                Width           = 210
            };
            var lblSuggest = AppTheme.TextLabel("", AppTheme.FontCaption, AppTheme.Primary);

            filterCard.Controls.Add(lblScope);
            filterCard.Controls.Add(cmbScope);
            filterCard.Controls.Add(lblFilter);
            filterCard.Controls.Add(cmbStatusFilter);
            filterCard.Controls.Add(lblSearch);
            filterCard.Controls.Add(txtSearch);
            filterCard.Controls.Add(lblSuggest);

            var listCard   = new SurfaceCard();
            var actionCard = new SurfaceCard { Padding = new Padding(20, 16, 20, 16) };

            var lblSelected = AppTheme.TextLabel("Select a complaint row above to manage it.", AppTheme.FontHeading3, AppTheme.TextDark);
            var lblDetails  = AppTheme.TextLabel("", AppTheme.FontBodySmall, AppTheme.TextMedium);

            var lblNewStatus = AppTheme.TextLabel("Status:", AppTheme.FontLabel, AppTheme.TextMedium);
            var cmbNewStatus = new ComboBox
            {
                Font          = AppTheme.FontBody,
                BackColor     = AppTheme.Background,
                ForeColor     = AppTheme.TextDark,
                FlatStyle     = FlatStyle.Popup,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width         = 170,
                Enabled       = false
            };
            cmbNewStatus.Items.AddRange(["Pending", "In Progress", "Resolved", "Rejected"]);

            var btnSaveStatus = AppTheme.PrimaryButton("Update status");
            btnSaveStatus.AutoSize    = true;
            btnSaveStatus.Height      = 38;
            btnSaveStatus.MinimumSize = new Size(125, 38);
            btnSaveStatus.Enabled     = false;

            var btnViewImg = AppTheme.GhostButton("🖼️ View Image");
            btnViewImg.AutoSize    = true;
            btnViewImg.Height      = 38;
            btnViewImg.MinimumSize = new Size(120, 38);
            btnViewImg.Enabled     = false;

            actionCard.Controls.Add(lblSelected);
            actionCard.Controls.Add(lblDetails);
            actionCard.Controls.Add(lblNewStatus);
            actionCard.Controls.Add(cmbNewStatus);
            actionCard.Controls.Add(btnSaveStatus);
            actionCard.Controls.Add(btnViewImg);

            List<Complaint> currentRows = GetOrderedComplaints();
            var grid = BuildComplaintsGrid(currentRows, null);
            listCard.Controls.Add(grid);

            Complaint? selectedComplaint = null;

            void BindSelectedComplaint(Complaint? comp)
            {
                selectedComplaint = comp;
                if (comp == null)
                {
                    lblSelected.Text      = "Select a complaint row above to manage it.";
                    lblDetails.Text       = "";
                    cmbNewStatus.Enabled  = false;
                    btnSaveStatus.Enabled = false;
                    btnViewImg.Enabled    = false;
                    return;
                }

                lblSelected.Text = $"{comp.ComplaintNumber} — {comp.Title}";
                lblDetails.Text  = $"Student: {comp.StudentName} (Room {comp.RoomNumber})  ·  Category: {comp.Category}  ·  Reports: {1 + comp.DuplicateCount}  ·  Priority: {comp.Priority:F1}\nDescription: {(string.IsNullOrWhiteSpace(comp.Description) ? "No description provided." : comp.Description)}";

                cmbNewStatus.SelectedIndex = (int)comp.Status;
                cmbNewStatus.Enabled       = true;
                btnSaveStatus.Enabled      = true;
                btnViewImg.Enabled         = comp.ImageData != null || !string.IsNullOrEmpty(comp.ImagePath);
            }

            void ApplyFilter()
            {
                bool myFloorOnly = cmbScope.SelectedIndex == 1;
                string statusSel = cmbStatusFilter.SelectedItem?.ToString() ?? "All";
                string query     = txtSearch.Text.Trim().ToLowerInvariant();

                if (!string.IsNullOrEmpty(query))
                {
                    var suggestions = _engine.Suggest(query, 4);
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
                    if (myFloorOnly && !MatchesMyFloor(c))
                        return false;
                    if (statusSel != "All" && AppTheme.StatusLabel(c.Status) != statusSel)
                        return false;
                    if (!string.IsNullOrEmpty(query))
                    {
                        bool matches = c.Category.Contains(query, StringComparison.OrdinalIgnoreCase)
                                    || c.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
                                    || c.ComplaintNumber.Contains(query, StringComparison.OrdinalIgnoreCase)
                                    || c.RoomNumber.Contains(query, StringComparison.OrdinalIgnoreCase);
                        if (!matches) return false;
                    }
                    return true;
                }).ToList();

                PopulateComplaintsGrid(grid, currentRows, null);
                BindSelectedComplaint(currentRows.FirstOrDefault(c => c.Id == selectedComplaint?.Id));
            }

            cmbScope.SelectedIndexChanged        += (_, _) => ApplyFilter();
            cmbStatusFilter.SelectedIndexChanged += (_, _) => ApplyFilter();
            txtSearch.TextChanged                += (_, _) => ApplyFilter();

            grid.SelectionChanged += (_, _) =>
            {
                if (grid.SelectedRows.Count == 0)
                {
                    BindSelectedComplaint(null);
                    return;
                }
                string id = grid.SelectedRows[0].Cells[0].Value?.ToString() ?? "";
                BindSelectedComplaint(currentRows.FirstOrDefault(c => c.ComplaintNumber == id));
            };

            btnSaveStatus.Click += (_, _) =>
            {
                if (selectedComplaint == null) return;
                var newStatus = (ComplaintStatus)cmbNewStatus.SelectedIndex;
                _db.UpdateComplaintStatus(selectedComplaint.Id, newStatus);
                selectedComplaint.Status    = newStatus;
                selectedComplaint.UpdatedAt = DateTime.UtcNow;
                _engine.RebuildPriorityQueue();
                ApplyFilter();
                MessageBox.Show($"Complaint {selectedComplaint.ComplaintNumber} updated to {AppTheme.StatusLabel(newStatus)}.",
                    "Status Updated", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            btnViewImg.Click += (_, _) =>
            {
                if (selectedComplaint != null) ShowImageViewer(selectedComplaint);
            };

            page.Controls.Add(title);
            page.Controls.Add(sub);
            page.Controls.Add(filterCard);
            page.Controls.Add(listCard);
            page.Controls.Add(actionCard);

            void LayoutPage(object? sender, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 80) return;

                title.MaximumSize = new Size(w, 0);
                sub.MaximumSize   = new Size(w, 0);
                title.Location    = new Point(0, 0);
                sub.Location      = new Point(0, title.Bottom + 6);

                int y = sub.Bottom + 16;
                filterCard.SetBounds(0, y, w, 68);
                var fa = filterCard.DisplayRectangle;
                lblScope.Location        = new Point(fa.Left, fa.Top + 8);
                cmbScope.Location        = new Point(lblScope.Right + 6, fa.Top + 4);
                lblFilter.Location       = new Point(cmbScope.Right + 16, fa.Top + 8);
                cmbStatusFilter.Location = new Point(lblFilter.Right + 6, fa.Top + 4);
                lblSearch.Location       = new Point(cmbStatusFilter.Right + 16, fa.Top + 8);
                txtSearch.Location       = new Point(lblSearch.Right + 6, fa.Top + 4);
                lblSuggest.Location      = new Point(txtSearch.Right + 12, fa.Top + 10);
                lblSuggest.MaximumSize   = new Size(Math.Max(60, fa.Right - lblSuggest.Left), 0);

                y = filterCard.Bottom + 14;
                int actionH = 165;
                int gridH   = Math.Max(260, _contentArea.ClientSize.Height - y - actionH - 28);
                listCard.SetBounds(0, y, w, gridH);
                var la = listCard.DisplayRectangle;
                grid.SetBounds(la.Left, la.Top, la.Width, la.Height);

                y = listCard.Bottom + 14;
                actionCard.SetBounds(0, y, w, actionH);
                var aa = actionCard.DisplayRectangle;
                lblSelected.MaximumSize = new Size(aa.Width, 0);
                lblDetails.MaximumSize  = new Size(aa.Width, 0);
                lblSelected.Location    = new Point(aa.Left, aa.Top);
                lblDetails.Location     = new Point(aa.Left, lblSelected.Bottom + 4);

                int rowY = Math.Max(lblDetails.Bottom + 14, aa.Bottom - 44);
                lblNewStatus.Location  = new Point(aa.Left, rowY + 8);
                cmbNewStatus.Location  = new Point(lblNewStatus.Right + 8, rowY + 4);
                btnSaveStatus.Location = new Point(cmbNewStatus.Right + 12, rowY);
                btnViewImg.Location    = new Point(btnSaveStatus.Right + 16, rowY);

                page.Height = actionCard.Bottom + 8;
            }

            page.Resize         += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
        }

        private static SurfaceCard MakeStatCard(string caption, string glyph, Color accent, out Label value)
        {
            var card = new SurfaceCard { Accent = accent, Padding = new Padding(18, 20, 16, 16) };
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
                cap.MaximumSize = new Size(Math.Max(48, icon.Left - area.Left - 10), 0);
                cap.Location    = new Point(area.Left, area.Top + 2);
                number.Location = new Point(area.Left, cap.Bottom + 8);
            };
            return card;
        }

        private Control BuildEmptyState(string heading, string message)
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

        private DataGridView BuildComplaintsGrid(List<Complaint> source, int? limit)
        {
            var grid = new DataGridView
            {
                ReadOnly              = true,
                AllowUserToAddRows    = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                MultiSelect           = false,
                BorderStyle           = BorderStyle.None,
                BackgroundColor       = AppTheme.Surface,
                GridColor             = AppTheme.Border,
                Font                  = AppTheme.FontBody,
                RowHeadersVisible     = false,
                AutoSizeColumnsMode   = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode         = DataGridViewSelectionMode.FullRowSelect,
                CellBorderStyle       = DataGridViewCellBorderStyle.SingleHorizontal,
                EnableHeadersVisualStyles = false,
                ScrollBars            = ScrollBars.Vertical
            };
            int rowH  = Math.Max(42, AppTheme.FontBody.Height + 22);
            int headH = Math.Max(40, AppTheme.FontBodySmall.Height + 22);
            grid.RowTemplate.Height = rowH;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersHeight = headH;
            grid.DefaultCellStyle.BackColor = AppTheme.Surface;
            grid.DefaultCellStyle.ForeColor = AppTheme.TextDark;
            grid.DefaultCellStyle.SelectionBackColor = ColorTranslator.FromHtml("#E7F4F0");
            grid.DefaultCellStyle.SelectionForeColor = AppTheme.TextDark;
            grid.DefaultCellStyle.Padding = new Padding(6, 4, 6, 4);
            grid.AlternatingRowsDefaultCellStyle.BackColor = ColorTranslator.FromHtml("#F6FBFA");
            grid.ColumnHeadersDefaultCellStyle.BackColor = ColorTranslator.FromHtml("#F3F7F6");
            grid.ColumnHeadersDefaultCellStyle.ForeColor = AppTheme.TextMedium;
            grid.ColumnHeadersDefaultCellStyle.Font = AppTheme.FontBodySmall;
            grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 4, 6, 4);
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;

            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colId",       HeaderText = "ID",       FillWeight = 12 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colTitle",    HeaderText = "Title",    FillWeight = 24 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colCat",      HeaderText = "Category", FillWeight = 15 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStudent",  HeaderText = "Student",  FillWeight = 15 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colRoom",     HeaderText = "Room",     FillWeight = 8  });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colReports",  HeaderText = "Reports",  FillWeight = 8  });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colPriority", HeaderText = "Priority", FillWeight = 9  });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStatus",   HeaderText = "Status",   FillWeight = 11 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colImg",      HeaderText = "Image",    FillWeight = 9  });

            grid.CellFormatting += (_, e) =>
            {
                if (e.ColumnIndex == 7 && e.RowIndex >= 0 && e.Value is string status && e.CellStyle is not null)
                {
                    e.CellStyle.Font      = _statusFont;
                    e.CellStyle.ForeColor = status switch
                    {
                        "Pending"     => AppTheme.Pending,
                        "In Progress" => AppTheme.InProgress,
                        "Resolved"    => AppTheme.Resolved,
                        "Rejected"    => AppTheme.Danger,
                        _             => AppTheme.TextMedium
                    };
                }

                if (e.ColumnIndex == 8 && e.RowIndex >= 0 && e.Value is string imgText && e.CellStyle is not null)
                {
                    if (imgText.Contains("View"))
                    {
                        e.CellStyle.ForeColor = AppTheme.Primary;
                        e.CellStyle.Font      = _statusFont;
                    }
                    else
                    {
                        e.CellStyle.ForeColor = AppTheme.TextLight;
                    }
                }
            };

            grid.CellClick += (_, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == 8)
                {
                    string id = grid.Rows[e.RowIndex].Cells[0].Value?.ToString() ?? "";
                    var comp = _allComplaints.FirstOrDefault(c => c.ComplaintNumber == id);
                    if (comp != null && (comp.ImageData != null || !string.IsNullOrEmpty(comp.ImagePath)))
                        ShowImageViewer(comp);
                }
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
                grid.Rows.Add(
                    c.ComplaintNumber,
                    c.Title,
                    c.Category,
                    c.StudentName,
                    c.RoomNumber,
                    (1 + c.DuplicateCount).ToString(),
                    $"{c.Priority:F1}",
                    AppTheme.StatusLabel(c.Status),
                    (c.ImageData != null || !string.IsNullOrEmpty(c.ImagePath)) ? "🖼️ View" : "—");
            }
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
                $"{complaint.ComplaintNumber}   ·   {complaint.Title}   ·   {complaint.Category} ({complaint.HostelName}, Room {complaint.RoomNumber})",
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
                _statusFont.Dispose();
            }
            base.OnFormClosed(e);
        }
    }
}
