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
using ResolveHub.Data;
using ResolveHub.Network;
using ResolveHub.UI.Theme;

namespace ResolveHub.UI.Forms
{
    public sealed class StudentDashboardForm : Form
    {
        private static readonly string[] Categories =
        [
            "Water supply", "Electricity", "Room maintenance",
            "Mess issues", "Sanitation", "Security", "Laundry", "Lift", "Plumbing", "Other"
        ];

        public event EventHandler? LoggedOut;

        private readonly DatabaseService _db;
        private readonly User            _currentUser;
        private readonly ComplaintEngine _engine = new();
        private readonly LocalTcpServer  _server = new();
        private readonly Font            _statusFont;

        private List<Complaint> _complaints     = [];
        private bool            _isLoggingOut   = false;

        private Panel _contentArea      = null!;
        private Panel _activeSideBtn    = null!;
        private Panel _navDashboard     = null!;
        private Panel _navSubmit        = null!;
        private Panel _navComplaints    = null!;
        private Panel _navNotifications = null!;

        private Label _statTotal      = null!;
        private Label _statPending    = null!;
        private Label _statInProgress = null!;
        private Label _statResolved   = null!;

        public StudentDashboardForm(DatabaseService db, User user)
        {
            _db          = db   ?? throw new ArgumentNullException(nameof(db));
            _currentUser = user ?? throw new ArgumentNullException(nameof(user));
            _statusFont  = new Font(AppTheme.FontBody, FontStyle.Bold);
            LoadComplaints();
            InitializeComponent();
            _server.Start();
        }

        private void InitializeComponent()
        {
            Text            = "Hostel Complaint Desk — Student Dashboard";
            Size            = new Size(1240, 800);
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
                AutoScroll    = false,
                Padding       = new Padding(AppTheme.SpaceSM, 0, AppTheme.SpaceSM, 0),
                BackColor     = Color.Transparent
            };
            _navDashboard     = AddNavItem(nav, AppTheme.IconHome, "Dashboard",        ShowDashboard, true);
            _navSubmit        = AddNavItem(nav, AppTheme.IconEdit, "Submit Complaint", ShowSubmitPanel);
            _navComplaints    = AddNavItem(nav, AppTheme.IconList, "My Complaints",    ShowMyComplaints);
            _navNotifications = AddNavItem(nav, AppTheme.IconBell, "Notifications",    ShowNotifications);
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
            var id   = AppTheme.TextLabel($"ID  {_currentUser.StudentId}", AppTheme.FontCaption,
                           ColorTranslator.FromHtml("#B7D9D1"));

            userPanel.Controls.Add(name);
            userPanel.Controls.Add(id);
            userPanel.Resize += (_, _) =>
            {
                var area = userPanel.DisplayRectangle;
                name.MaximumSize = new Size(area.Width, 0);
                id.MaximumSize   = new Size(area.Width, 0);
                name.Location    = new Point(area.Left, area.Top);
                id.Location      = new Point(area.Left, name.Bottom + 2);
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
                Text      = $"Signed in as {_currentUser.FullName}   ·   {_currentUser.HostelName}, Room {_currentUser.RoomNumber}",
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

            string first = _currentUser.FullName.Split(' ')[0];
            var page = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };

            var title   = AppTheme.TextLabel("Student Dashboard", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub     = AppTheme.TextLabel($"Welcome, {first}. See how your hostel complaints are moving.", AppTheme.FontBody, AppTheme.TextMedium);
            var date    = AppTheme.TextLabel(DateTime.Now.ToString("dddd, dd MMM yyyy"), AppTheme.FontBody, AppTheme.TextMedium);
            var newBtn  = AppTheme.PrimaryButton("New complaint");
            newBtn.AutoSize = true;
            newBtn.Click += (_, _) => Go(_navSubmit, ShowSubmitPanel);

            int statH = Math.Max(132, AppTheme.FontBodySmall.Height + AppTheme.FontStat.Height + 64);
            var totalCard = MakeStatCard("Total Complaints", AppTheme.IconStack,  AppTheme.Primary,    out _statTotal);
            var pendCard  = MakeStatCard("Pending",          AppTheme.IconClock,  AppTheme.Pending,    out _statPending);
            var progCard  = MakeStatCard("In Progress",      AppTheme.IconWrench, AppTheme.InProgress, out _statInProgress);
            var doneCard  = MakeStatCard("Resolved",         AppTheme.IconCheck,  AppTheme.Resolved,   out _statResolved);
            SurfaceCard[] cards = [totalCard, pendCard, progCard, doneCard];

            var recent      = new SurfaceCard();
            var recentTitle = AppTheme.TextLabel("Recent Complaints", AppTheme.FontHeading3, AppTheme.TextDark);
            var recentSub   = AppTheme.TextLabel("Your latest submissions and where each one stands.", AppTheme.FontBodySmall, AppTheme.TextMedium);
            var viewAll     = new LinkLabel
            {
                Text            = "View all",
                AutoSize        = true,
                Font            = AppTheme.FontBody,
                LinkColor       = AppTheme.Primary,
                ActiveLinkColor = AppTheme.PrimaryDark,
                LinkBehavior    = LinkBehavior.HoverUnderline,
                BackColor       = Color.Transparent
            };
            viewAll.LinkClicked += (_, _) => Go(_navComplaints, ShowMyComplaints);

            Control list = _complaints.Count == 0
                ? BuildEmptyState("No complaints yet", "Submit a hostel issue and it will show up here.")
                : BuildComplaintsGrid(4);

            page.Controls.Add(title);
            page.Controls.Add(sub);
            page.Controls.Add(date);
            page.Controls.Add(newBtn);
            foreach (var card in cards) page.Controls.Add(card);
            recent.Controls.Add(recentTitle);
            recent.Controls.Add(recentSub);
            recent.Controls.Add(viewAll);
            recent.Controls.Add(list);
            page.Controls.Add(recent);

            void LayoutPage(object? sender, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 80) return;
                int textW = Math.Max(180, w - 240);
                title.MaximumSize = new Size(textW, 0);
                sub.MaximumSize   = new Size(textW, 0);
                title.Location    = new Point(0, 0);
                sub.Location      = new Point(0, title.Bottom + 6);
                date.Location     = new Point(Math.Max(0, w - date.Width), 4);
                newBtn.Location   = new Point(Math.Max(0, w - newBtn.Width), Math.Max(sub.Top, sub.Bottom - newBtn.Height));

                int y = Math.Max(sub.Bottom, newBtn.Bottom) + 22;
                int gap = 16;
                int cardW = Math.Max(120, (w - gap * 3) / 4);
                for (int i = 0; i < cards.Length; i++)
                    cards[i].SetBounds(i * (cardW + gap), y, cardW, statH);

                y += statH + 22;
                int recentH = Math.Max(340, _contentArea.ClientSize.Height - y - 8);
                recent.SetBounds(0, y, w, recentH);
                page.Height = recent.Bottom + 4;

                var area = recent.DisplayRectangle;
                recentTitle.Location       = new Point(area.Left, area.Top);
                viewAll.Location           = new Point(Math.Max(area.Left, area.Right - viewAll.Width), area.Top + 2);
                recentSub.MaximumSize      = new Size(Math.Max(80, viewAll.Left - area.Left - 12), 0);
                recentSub.Location         = new Point(area.Left, recentTitle.Bottom + 4);
                int listTop = recentSub.Bottom + 14;
                list.SetBounds(area.Left, listTop, area.Width, Math.Max(80, area.Bottom - listTop));
            }

            page.Resize       += LayoutPage;
            recent.Resize     += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
            RefreshStats();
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
                icon.Location        = new Point(area.Right - icon.Width, area.Top);
                cap.MaximumSize      = new Size(Math.Max(48, icon.Left - area.Left - 10), 0);
                cap.Location         = new Point(area.Left, area.Top + 2);
                number.Location      = new Point(area.Left, cap.Bottom + 8);
            };
            return card;
        }

        private void ShowMyComplaints()
        {
            ResetContent();
            var page  = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };
            var title = AppTheme.TextLabel("My Complaints", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel("Every complaint you have submitted, newest first.", AppTheme.FontBody, AppTheme.TextMedium);
            var card  = new SurfaceCard();
            Control list = _complaints.Count == 0
                ? BuildEmptyState("Nothing here yet", "When you submit a complaint, the full list will live on this page.")
                : BuildComplaintsGrid(null);

            page.Controls.Add(title);
            page.Controls.Add(sub);
            card.Controls.Add(list);
            page.Controls.Add(card);

            void LayoutPage(object? sender, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 80) return;
                title.MaximumSize = new Size(w, 0);
                sub.MaximumSize   = new Size(w, 0);
                title.Location    = new Point(0, 0);
                sub.Location      = new Point(0, title.Bottom + 6);
                int y     = sub.Bottom + 20;
                int cardH = Math.Max(380, _contentArea.ClientSize.Height - y - 8);
                card.SetBounds(0, y, w, cardH);
                var area = card.DisplayRectangle;
                list.SetBounds(area.Left, area.Top, area.Width, area.Height);
                page.Height = card.Bottom + 4;
            }

            page.Resize         += LayoutPage;
            card.Resize         += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
        }

        private static bool IsValidPngOrJpg(byte[] bytes, out string detectedType)
        {
            detectedType = "Unknown";
            if (bytes == null || bytes.Length < 4) return false;

            if (bytes.Length >= 8 &&
                bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 &&
                bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
            {
                detectedType = "PNG";
                return true;
            }

            if (bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            {
                detectedType = "JPG";
                return true;
            }

            return false;
        }

        private void ShowSubmitPanel()
        {
            ResetContent();

            var page  = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };
            var title = AppTheme.TextLabel("Submit a Complaint", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel(
                "Describe your hostel issue below. You'll get a complaint id as soon as it's filed.",
                AppTheme.FontBody, AppTheme.TextMedium);

            var card      = new SurfaceCard { Padding = new Padding(28, 26, 28, 26) };
            var cardTitle = AppTheme.TextLabel("Complaint details", AppTheme.FontHeading3, AppTheme.TextDark);
            var cardHint  = AppTheme.TextLabel(
                "A short title and a clear description help the warden act faster.",
                AppTheme.FontBodySmall, AppTheme.TextMedium);

            var lblTitle    = FieldCaption("Complaint title");
            var txtTitle    = Input("Enter a short title");
            var lblCategory = FieldCaption("Category");
            var cmbCategory = new ComboBox
            {
                Font          = AppTheme.FontBody,
                BackColor     = AppTheme.Background,
                ForeColor     = AppTheme.TextDark,
                FlatStyle     = FlatStyle.Popup,
                DropDownStyle = ComboBoxStyle.DropDownList,
                IntegralHeight = false
            };
            cmbCategory.Items.AddRange(Categories);
            cmbCategory.SelectedIndex = 0;

            var lblRoom    = FieldCaption("Room number");
            var txtRoom    = Input(_currentUser.RoomNumber);
            txtRoom.Text   = _currentUser.RoomNumber;

            var lblUrgency  = FieldCaption("Urgency");
            var cmbUrgency  = new ComboBox
            {
                Font          = AppTheme.FontBody,
                BackColor     = AppTheme.Background,
                ForeColor     = AppTheme.TextDark,
                FlatStyle     = FlatStyle.Popup,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            cmbUrgency.Items.AddRange(["Low", "Medium", "High", "Critical"]);
            cmbUrgency.SelectedIndex = 1;

            var lblDesc  = FieldCaption("Description of the problem");
            var txtDesc  = Input("Describe the issue and where it occurred…", multiline: true);

            var lblImage = FieldCaption("Attach image (optional — PNG or JPG only, max 10MB)");
            string? selectedImagePath = null;
            byte[]? selectedImageBytes = null;

            var imgRow       = new Panel { BackColor = Color.Transparent };
            var lblImageName = AppTheme.TextLabel("No image selected", AppTheme.FontBodySmall, AppTheme.TextLight);
            var btnAttach    = AppTheme.GhostButton("Browse Image…");
            btnAttach.Height = Math.Max(36, AppTheme.FontButton.Height + 16);
            btnAttach.AutoSize = true;

            var btnRemoveImg = new Button
            {
                Text      = "✕ Remove",
                Font      = AppTheme.FontBodySmall,
                ForeColor = AppTheme.Danger,
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat,
                Cursor    = Cursors.Hand,
                Height    = 32,
                AutoSize  = true,
                Visible   = false
            };
            btnRemoveImg.FlatAppearance.BorderSize = 0;

            var picPreview = new PictureBox
            {
                Size        = new Size(110, 80),
                SizeMode    = PictureBoxSizeMode.Zoom,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor   = AppTheme.Surface,
                Visible     = false
            };

            btnAttach.Click += (_, _) =>
            {
                try
                {
                    using var dlg = new OpenFileDialog
                    {
                        Title            = "Select Complaint Image",
                        Filter           = "PNG and JPG Images (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg",
                        CheckFileExists  = true,
                        RestoreDirectory = true
                    };

                    string? chosenPath = null;
                    if (System.Threading.Thread.CurrentThread.GetApartmentState() == System.Threading.ApartmentState.STA)
                    {
                        if (dlg.ShowDialog(this) == DialogResult.OK)
                            chosenPath = dlg.FileName;
                    }
                    else
                    {
                        var staThread = new System.Threading.Thread(() =>
                        {
                            if (dlg.ShowDialog() == DialogResult.OK)
                                chosenPath = dlg.FileName;
                        });
                        staThread.SetApartmentState(System.Threading.ApartmentState.STA);
                        staThread.Start();
                        staThread.Join();
                    }

                    if (string.IsNullOrEmpty(chosenPath) || !File.Exists(chosenPath)) return;

                    string ext = Path.GetExtension(chosenPath).ToLowerInvariant();
                    if (ext is not (".png" or ".jpg" or ".jpeg"))
                    {
                        MessageBox.Show("Please select a valid image file (.png, .jpg, or .jpeg).",
                            "Invalid File Type", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    var fileInfo = new FileInfo(chosenPath);
                    if (fileInfo.Length > 10 * 1024 * 1024)
                    {
                        MessageBox.Show("Image file exceeds the 10 MB limit. Please select a smaller file.",
                            "File Too Large", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    byte[] bytes;
                    using (var fs = new FileStream(chosenPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var ms = new MemoryStream())
                    {
                        fs.CopyTo(ms);
                        bytes = ms.ToArray();
                    }

                    if (!IsValidPngOrJpg(bytes, out string detectedType))
                    {
                        MessageBox.Show("Security Verification Failed: The file does not have a valid PNG or JPG header signature.",
                            "Invalid Image File", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    selectedImagePath  = chosenPath;
                    selectedImageBytes = bytes;

                    lblImageName.Text      = $"{Path.GetFileName(chosenPath)} ({detectedType}, {fileInfo.Length / 1024} KB)";
                    lblImageName.ForeColor = AppTheme.Primary;
                    btnRemoveImg.Visible   = true;

                    using var previewStream = new MemoryStream(bytes);
                    if (picPreview.Image != null) picPreview.Image.Dispose();
                    picPreview.Image   = new Bitmap(previewStream);
                    picPreview.Visible = true;
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Could not read image: {ex.Message}", "Image Load Error",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };

            btnRemoveImg.Click += (_, _) =>
            {
                selectedImagePath  = null;
                selectedImageBytes = null;
                lblImageName.Text  = "No image selected";
                lblImageName.ForeColor = AppTheme.TextLight;
                btnRemoveImg.Visible = false;
                if (picPreview.Image != null)
                {
                    picPreview.Image.Dispose();
                    picPreview.Image = null;
                }
                picPreview.Visible = false;
            };

            imgRow.Controls.Add(lblImageName);
            imgRow.Controls.Add(btnAttach);
            imgRow.Controls.Add(btnRemoveImg);
            imgRow.Controls.Add(picPreview);

            imgRow.Resize += (_, _) =>
            {
                btnAttach.Location    = new Point(0, 0);
                btnRemoveImg.Location = new Point(btnAttach.Right + 8, 2);
                lblImageName.Location = new Point(btnRemoveImg.Visible ? btnRemoveImg.Right + 8 : btnAttach.Right + 8,
                    btnAttach.Height / 2 - lblImageName.Height / 2);
                picPreview.Location   = new Point(0, btnAttach.Bottom + 8);
                imgRow.Height         = picPreview.Visible ? btnAttach.Height + picPreview.Height + 14 : btnAttach.Height + 4;
            };

            var btnSubmit = AppTheme.PrimaryButton("Submit complaint");
            btnSubmit.Click += async (_, _) =>
                await SubmitComplaintAsync(txtTitle, cmbCategory, cmbUrgency, txtRoom, txtDesc,
                                           btnSubmit, () => selectedImagePath, () => selectedImageBytes);

            Control[] fields =
            [
                cardTitle, cardHint,
                lblTitle, txtTitle,
                lblCategory, cmbCategory,
                lblRoom, txtRoom,
                lblUrgency, cmbUrgency,
                lblDesc, txtDesc,
                lblImage, imgRow,
                btnSubmit
            ];
            foreach (var f in fields) card.Controls.Add(f);
            page.Controls.Add(title);
            page.Controls.Add(sub);
            page.Controls.Add(card);

            int inputH  = Math.Max(44, AppTheme.FontBody.Height + 18);
            int descH   = Math.Max(140, AppTheme.FontBody.Height * 5 + 24);
            int buttonH = AppTheme.ComfortableButtonHeight;

            void LayoutPage(object? sender, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 80) return;
                title.MaximumSize = new Size(w, 0);
                sub.MaximumSize   = new Size(Math.Max(200, w - 8), 0);
                title.Location    = new Point(0, 0);
                sub.Location      = new Point(0, title.Bottom + 6);

                int cardW = Math.Min(720, w);
                card.SetBounds(0, sub.Bottom + 22, cardW, card.Height);

                var area  = card.DisplayRectangle;
                int x     = area.Left;
                int y     = area.Top;
                int inner = area.Width;

                void PlaceLabel(Label label, int gapBefore)
                {
                    y += gapBefore;
                    label.MaximumSize = new Size(inner, 0);
                    label.Location    = new Point(x, y);
                    y += label.Height;
                }
                void PlaceBox(Control box, int height, int gapBefore)
                {
                    y += gapBefore;
                    box.SetBounds(x, y, inner, height);
                    y += height;
                }

                PlaceLabel(cardTitle,  0);
                PlaceLabel(cardHint,   4);
                PlaceLabel(lblTitle,  18);
                PlaceBox(txtTitle,   inputH, 6);
                PlaceLabel(lblCategory, 14);
                PlaceBox(cmbCategory, inputH, 6);
                PlaceLabel(lblRoom, 14);
                PlaceBox(txtRoom,  inputH, 6);
                PlaceLabel(lblUrgency, 14);
                PlaceBox(cmbUrgency, inputH, 6);
                PlaceLabel(lblDesc,  14);
                PlaceBox(txtDesc,  descH, 6);
                PlaceLabel(lblImage, 14);
                int imgH = picPreview.Visible ? btnAttach.Height + picPreview.Height + 16 : Math.Max(40, AppTheme.FontBody.Height + 20);
                PlaceBox(imgRow, imgH, 6);
                PlaceBox(btnSubmit, buttonH, 20);

                int needed = y + card.Padding.Bottom + 8;
                if (card.Height != needed) card.Height = needed;
                card.Width  = cardW;
                page.Height = card.Bottom + 12;
            }

            page.Resize         += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
        }

        private void ShowNotifications()
        {
            ResetContent();
            var page  = new Panel { Dock = DockStyle.Top, BackColor = Color.Transparent };
            var title = AppTheme.TextLabel("Notifications", AppTheme.FontHeading1, AppTheme.TextDark);
            var sub   = AppTheme.TextLabel(
                _complaints.Count == 0
                    ? "You're all caught up. New complaint updates will appear here."
                    : "A snapshot of the complaints you have filed.",
                AppTheme.FontBody, AppTheme.TextMedium);
            var card = new SurfaceCard { Padding = new Padding(8, 8, 8, 8) };

            page.Controls.Add(title);
            page.Controls.Add(sub);
            page.Controls.Add(card);

            if (_complaints.Count == 0)
            {
                var empty = BuildEmptyState("No notifications", "Submit a complaint and its status will be listed here.");
                card.Controls.Add(empty);
                LayoutNotice(page, title, sub, card, empty, 280);
                return;
            }

            int rowH   = AppTheme.FontBody.Height + AppTheme.FontBodySmall.Height + 28;
            var rows   = new List<Panel>();
            foreach (var complaint in _complaints)
            {
                var row  = new Panel { BackColor = Color.Transparent, Height = rowH };
                var line = AppTheme.TextLabel($"{complaint.ComplaintNumber}    {complaint.Title}", AppTheme.FontBody, AppTheme.TextDark);
                var meta = AppTheme.TextLabel(
                    $"{AppTheme.StatusLabel(complaint.Status)}   ·   {complaint.CreatedAt.ToLocalTime():dd MMM yyyy}",
                    AppTheme.FontBodySmall, AppTheme.StatusColor(complaint.Status));
                row.Controls.Add(line);
                row.Controls.Add(meta);
                row.Resize += (_, _) =>
                {
                    line.MaximumSize = new Size(Math.Max(40, row.Width - 8), 0);
                    meta.MaximumSize = new Size(Math.Max(40, row.Width - 8), 0);
                    line.Location    = new Point(12, 10);
                    meta.Location    = new Point(12, line.Bottom + 2);
                };
                rows.Add(row);
                card.Controls.Add(row);
            }

            void LayoutPage(object? sender, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 80) return;
                title.MaximumSize = new Size(w, 0);
                sub.MaximumSize   = new Size(w, 0);
                title.Location    = new Point(0, 0);
                sub.Location      = new Point(0, title.Bottom + 6);
                int y     = sub.Bottom + 20;
                int cardW = Math.Min(760, w);
                int cardH = 16 + rows.Count * rowH + 8;
                card.SetBounds(0, y, cardW, cardH);
                var area = card.DisplayRectangle;
                int ry   = area.Top;
                foreach (var row in rows) { row.SetBounds(area.Left, ry, area.Width, rowH); ry += rowH; }
                page.Height = card.Bottom + 12;
            }

            page.Resize         += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
        }

        private void LayoutNotice(Panel page, Label title, Label sub, SurfaceCard card, Control body, int bodyH)
        {
            void LayoutPage(object? sender, EventArgs e)
            {
                int w = page.ClientSize.Width;
                if (w < 80) return;
                title.MaximumSize = new Size(w, 0);
                sub.MaximumSize   = new Size(w, 0);
                title.Location    = new Point(0, 0);
                sub.Location      = new Point(0, title.Bottom + 6);
                int y = sub.Bottom + 20;
                card.SetBounds(0, y, Math.Min(760, w), bodyH);
                var area = card.DisplayRectangle;
                body.SetBounds(area.Left, area.Top, area.Width, area.Height);
                page.Height = card.Bottom + 12;
            }
            page.Resize         += LayoutPage;
            _contentArea.Resize += LayoutPage;
            _contentArea.Controls.Add(page);
            LayoutPage(page, EventArgs.Empty);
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
                h.MaximumSize    = new Size(inner, 0);
                m.MaximumSize    = new Size(inner, 0);
                int block        = icon.Height + 12 + h.Height + 6 + m.Height;
                int y            = Math.Max(16, (wrap.Height - block) / 2);
                icon.Location    = new Point((wrap.Width - icon.Width) / 2, y);
                h.Location       = new Point((wrap.Width - h.Width) / 2, icon.Bottom + 12);
                m.Location       = new Point((wrap.Width - m.Width) / 2, h.Bottom + 6);
            };
            return wrap;
        }

        private DataGridView BuildComplaintsGrid(int? limit)
        {
            var grid = new DataGridView
            {
                ReadOnly              = true,
                AllowUserToAddRows    = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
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
            grid.ColumnHeadersHeight         = headH;
            grid.DefaultCellStyle.BackColor          = AppTheme.Surface;
            grid.DefaultCellStyle.ForeColor          = AppTheme.TextDark;
            grid.DefaultCellStyle.Font               = AppTheme.FontBody;
            grid.DefaultCellStyle.SelectionBackColor = ColorTranslator.FromHtml("#E7F4F0");
            grid.DefaultCellStyle.SelectionForeColor = AppTheme.TextDark;
            grid.DefaultCellStyle.Padding            = new Padding(6, 4, 6, 4);
            grid.DefaultCellStyle.Alignment          = DataGridViewContentAlignment.MiddleLeft;
            grid.AlternatingRowsDefaultCellStyle.BackColor      = ColorTranslator.FromHtml("#F6FBFA");
            grid.ColumnHeadersDefaultCellStyle.BackColor        = ColorTranslator.FromHtml("#F3F7F6");
            grid.ColumnHeadersDefaultCellStyle.ForeColor        = AppTheme.TextMedium;
            grid.ColumnHeadersDefaultCellStyle.Font             = AppTheme.FontBodySmall;
            grid.ColumnHeadersDefaultCellStyle.Padding          = new Padding(6, 4, 6, 4);
            grid.ColumnHeadersDefaultCellStyle.Alignment        = DataGridViewContentAlignment.MiddleLeft;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;

            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colId",      HeaderText = "Complaint ID", FillWeight = 14 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colTitle",   HeaderText = "Title",        FillWeight = 26 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colCat",     HeaderText = "Category",     FillWeight = 16 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colReports", HeaderText = "Reports",      FillWeight = 10 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colDate",    HeaderText = "Date",         FillWeight = 13 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStatus",  HeaderText = "Status",       FillWeight = 11 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colImg",     HeaderText = "Attachment",   FillWeight = 10 });

            grid.CellFormatting += (_, e) =>
            {
                if (e.ColumnIndex == 5 && e.RowIndex >= 0 && e.Value is string status && e.CellStyle is not null)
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

                if (e.ColumnIndex == 6 && e.RowIndex >= 0 && e.Value is string imgText && e.CellStyle is not null)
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
                if (e.RowIndex >= 0 && e.ColumnIndex == 6)
                {
                    string id = grid.Rows[e.RowIndex].Cells[0].Value?.ToString() ?? "";
                    var comp = _complaints.FirstOrDefault(c => c.ComplaintNumber == id);
                    if (comp != null && (comp.ImageData != null || !string.IsNullOrEmpty(comp.ImagePath)))
                    {
                        ShowImageViewer(comp);
                    }
                }
            };

            PopulateGrid(grid, limit);
            return grid;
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

        private void LoadComplaints()
        {
            var allComplaints = _db.GetAllComplaints();
            foreach (var c in allComplaints)
                _engine.Ingest(c);

            var supportedIds = _db.GetSupportedComplaintIds(_currentUser.Id);
            _complaints = allComplaints
                .Where(c => c.StudentId == _currentUser.Id || supportedIds.Contains(c.Id))
                .OrderByDescending(c => c.CreatedAt)
                .ToList();
        }

        private async Task SubmitComplaintAsync(
            TextBox txtTitle, ComboBox cmbCat, ComboBox cmbUrgency, TextBox txtRoom,
            TextBox txtDesc, Button btnSubmit, Func<string?> getImagePath, Func<byte[]?> getImageBytes)
        {
            string title    = txtTitle.Text.Trim();
            string category = cmbCat.SelectedItem?.ToString() ?? "";
            string room     = txtRoom.Text.Trim();
            string desc     = txtDesc.Text.Trim();
            var urgency     = ParseUrgency(cmbUrgency.SelectedItem?.ToString());

            if (string.IsNullOrWhiteSpace(title))
            {
                MessageBox.Show("Please enter a complaint title.", "Validation",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            bool alreadySubmitted = _complaints.Any(c =>
                c.Category.Equals(category, StringComparison.OrdinalIgnoreCase) &&
                c.HostelName.Equals(_currentUser.HostelName, StringComparison.OrdinalIgnoreCase));

            if (alreadySubmitted)
            {
                MessageBox.Show(
                    $"You have already submitted a \"{category}\" complaint for {_currentUser.HostelName}.\n" +
                    "Only one complaint per category per hostel is allowed per student.",
                    "Duplicate Submission Blocked",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            btnSubmit.Enabled = false;
            btnSubmit.Text    = "Submitting…";

            try
            {
                string? savedFileName = null;
                byte[]? imageBytes = getImageBytes();

                if (imageBytes != null && imageBytes.Length > 0)
                {
                    if (IsValidPngOrJpg(imageBytes, out string detectedType))
                    {
                        string ext = detectedType.Equals("PNG", StringComparison.OrdinalIgnoreCase) ? ".png" : ".jpg";
                        savedFileName = $"{Guid.NewGuid()}{ext}";
                        string destPath = Path.Combine(AppSettings.UploadsDirectory, savedFileName);

                        try
                        {
                            Directory.CreateDirectory(AppSettings.UploadsDirectory);
                            File.WriteAllBytes(destPath, imageBytes);
                        }
                        catch
                        {
                        }
                    }
                }

                string complaintNumber = _db.GenerateComplaintNumber();
                var complaint = new Complaint
                {
                    ComplaintNumber = complaintNumber,
                    Title           = title,
                    Description     = desc,
                    Category        = category,
                    HostelName      = _currentUser.HostelName,
                    FloorName       = "",
                    RoomNumber      = string.IsNullOrWhiteSpace(room) ? _currentUser.RoomNumber : room,
                    Urgency         = urgency,
                    Status          = ComplaintStatus.Pending,
                    StudentId       = _currentUser.Id,
                    StudentName     = _currentUser.FullName,
                    ImagePath       = savedFileName,
                    ImageData       = imageBytes,
                    CreatedAt       = DateTime.UtcNow
                };

                var (isNew, existing) = _engine.Ingest(complaint);

                if (!isNew)
                {
                    _db.MergeComplaintReport(existing.Id, _currentUser.Id);
                    if (!_complaints.Any(c => c.Id == existing.Id))
                        _complaints.Insert(0, existing);

                    MessageBox.Show(
                        $"A complaint for \"{category}\" in {_currentUser.HostelName} was already filed\n" +
                        $"by another student ({existing.ComplaintNumber}).\n\n" +
                        $"Your report has been merged into it, added to your complaint log, and its priority boosted.\n" +
                        $"Total reports for this issue: {1 + existing.DuplicateCount}",
                        "Merged with Existing Complaint",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);

                    Go(_navComplaints, ShowMyComplaints);
                    return;
                }

                int newId       = _db.CreateComplaint(complaint);
                complaint.Id    = newId;
                _complaints.Insert(0, complaint);

                MessageBox.Show(
                    $"Complaint submitted successfully!\nComplaint ID: {complaint.ComplaintNumber}",
                    "Success",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);

                Go(_navComplaints, ShowMyComplaints);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Submission failed: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!btnSubmit.IsDisposed)
                {
                    btnSubmit.Enabled = true;
                    btnSubmit.Text    = "Submit complaint";
                }
            }
        }

        private static UrgencyLevel ParseUrgency(string? value) => value switch
        {
            "Low"      => UrgencyLevel.Low,
            "High"     => UrgencyLevel.High,
            "Critical" => UrgencyLevel.Critical,
            _          => UrgencyLevel.Medium
        };

        private void RefreshStats()
        {
            if (_statTotal == null || _statTotal.IsDisposed) return;
            int total      = _complaints.Count;
            int pending    = _complaints.FindAll(c => c.Status == ComplaintStatus.Pending).Count;
            int inProgress = _complaints.FindAll(c => c.Status == ComplaintStatus.InProgress).Count;
            int resolved   = _complaints.FindAll(c => c.Status == ComplaintStatus.Resolved).Count;
            if (InvokeRequired)
                Invoke(() => UpdateStatLabels(total, pending, inProgress, resolved));
            else
                UpdateStatLabels(total, pending, inProgress, resolved);
        }

        private void UpdateStatLabels(int total, int pending, int inProgress, int resolved)
        {
            _statTotal.Text      = total.ToString();
            _statPending.Text    = pending.ToString();
            _statInProgress.Text = inProgress.ToString();
            _statResolved.Text   = resolved.ToString();
        }

        private void PopulateGrid(DataGridView grid, int? limit)
        {
            grid.Rows.Clear();
            IEnumerable<Complaint> rows = _complaints;
            if (limit is int max && _complaints.Count > max)
                rows = _complaints.GetRange(0, max);

            foreach (var c in rows)
            {
                string reports = c.DuplicateCount > 0 ? $"{1 + c.DuplicateCount} (Merged)" : "1";
                grid.Rows.Add(
                    c.ComplaintNumber,
                    c.Title,
                    c.Category,
                    reports,
                    c.CreatedAt.ToLocalTime().ToString("dd MMM yyyy"),
                    AppTheme.StatusLabel(c.Status),
                    (c.ImageData != null || !string.IsNullOrEmpty(c.ImagePath)) ? "🖼️ View" : "—");
            }
        }

        private static Label FieldCaption(string text) =>
            AppTheme.TextLabel(text, AppTheme.FontLabel, AppTheme.TextMedium);

        private static TextBox Input(string placeholder, bool multiline = false) => new()
        {
            Font            = AppTheme.FontBody,
            BackColor       = AppTheme.Background,
            ForeColor       = AppTheme.TextDark,
            BorderStyle     = BorderStyle.FixedSingle,
            PlaceholderText = placeholder,
            Multiline       = multiline,
            ScrollBars      = multiline ? ScrollBars.Vertical : ScrollBars.None
        };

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
