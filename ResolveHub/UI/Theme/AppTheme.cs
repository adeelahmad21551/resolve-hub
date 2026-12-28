using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ResolveHub.UI.Theme
{

    public static class AppTheme
    {

        public static readonly Color Primary      = ColorTranslator.FromHtml("#1A7F6E");
        public static readonly Color PrimaryDark  = ColorTranslator.FromHtml("#0D5C4E");
        public static readonly Color Secondary    = ColorTranslator.FromHtml("#0D2B27");
        public static readonly Color Background   = ColorTranslator.FromHtml("#F5F7F6");
        public static readonly Color Surface      = Color.White;
        public static readonly Color TextDark     = ColorTranslator.FromHtml("#1C2B29");
        public static readonly Color TextMedium   = ColorTranslator.FromHtml("#3D5550");
        public static readonly Color TextLight    = ColorTranslator.FromHtml("#6B8A84");
        public static readonly Color Border       = ColorTranslator.FromHtml("#DDE8E5");
        public static readonly Color Success      = ColorTranslator.FromHtml("#27AE85");
        public static readonly Color Warning      = ColorTranslator.FromHtml("#E8A020");
        public static readonly Color Danger       = ColorTranslator.FromHtml("#D94040");
        public static readonly Color Pending      = ColorTranslator.FromHtml("#E8A020");
        public static readonly Color InProgress   = ColorTranslator.FromHtml("#1A7F6E");
        public static readonly Color Resolved     = ColorTranslator.FromHtml("#27AE85");

        public static readonly Font FontHeading1  = new("Segoe UI", 22f, FontStyle.Bold);
        public static readonly Font FontHeading2  = new("Segoe UI", 16f, FontStyle.Bold);
        public static readonly Font FontHeading3  = new("Segoe UI", 13f, FontStyle.Bold);
        public static readonly Font FontStat      = new("Segoe UI", 26f, FontStyle.Bold);
        public static readonly Font FontBody      = new("Segoe UI", 10f, FontStyle.Regular);
        public static readonly Font FontBodySmall = new("Segoe UI",  9f, FontStyle.Regular);
        public static readonly Font FontLabel     = new("Segoe UI",  9.5f, FontStyle.Regular);
        public static readonly Font FontButton    = new("Segoe UI", 10.5f, FontStyle.Bold);
        public static readonly Font FontCaption   = new("Segoe UI",  8.5f, FontStyle.Regular);
        public static readonly Font FontNav       = new("Segoe UI", 10f, FontStyle.Regular);
        public static readonly Font FontNavActive = new("Segoe UI", 10f, FontStyle.Bold);

        public static readonly string IconFamily =
            Array.Exists(FontFamily.Families, f => f.Name.Equals("Segoe MDL2 Assets", StringComparison.OrdinalIgnoreCase))
                ? "Segoe MDL2 Assets"
                : "Segoe UI Symbol";

        public static Font IconFont(float size) =>
            new(IconFamily, size, FontStyle.Regular, GraphicsUnit.Point);

        public static int LineHeight(Font font, int extra = 12) => font.Height + extra;

        public static int ComfortableButtonHeight => Math.Max(48, FontButton.Height + 26);

        public const string IconHome      = "\uE80F";
        public const string IconEdit      = "\uE70F";
        public const string IconList      = "\uE8FD";
        public const string IconBell      = "\uEA8F";
        public const string IconCheck     = "\uE73E";
        public const string IconClock     = "\uE823";
        public const string IconWrench    = "\uE90F";
        public const string IconCalendar  = "\uE787";
        public const string IconContact   = "\uE77B";
        public const string IconStack     = "\uE8F1";

        public const int SpaceXS  =  4;
        public const int SpaceSM  =  8;
        public const int SpaceMD  = 16;
        public const int SpaceLG  = 24;
        public const int SpaceXL  = 32;
        public const int SpaceXXL = 48;

        public const int CornerRadius  = 12;
        public const int InputHeight   = 40;
        public const int ButtonHeight  = 48;
        public const int SidebarWidth  = 248;

        public static Button PrimaryButton(string text)
        {
            int height = ComfortableButtonHeight;
            var btn = new Button
            {
                Text            = text,
                BackColor       = Primary,
                ForeColor       = Color.White,
                FlatStyle       = FlatStyle.Flat,
                Font            = FontButton,
                Height          = height,
                MinimumSize     = new Size(120, height),
                Cursor          = Cursors.Hand,
                TextAlign       = ContentAlignment.MiddleCenter,
                Padding         = new Padding(16, 6, 16, 6),
                UseMnemonic     = false,
                UseVisualStyleBackColor = false
            };
            btn.FlatAppearance.BorderSize  = 0;
            btn.FlatAppearance.MouseOverBackColor  = PrimaryDark;
            btn.FlatAppearance.MouseDownBackColor  = Secondary;
            return btn;
        }

        public static Button GhostButton(string text)
        {
            var btn = new Button
            {
                Text      = text,
                BackColor = Color.Transparent,
                ForeColor = Primary,
                FlatStyle = FlatStyle.Flat,
                Font      = FontButton,
                Height    = ComfortableButtonHeight,
                MinimumSize = new Size(80, ComfortableButtonHeight),
                UseMnemonic = false,
                Cursor    = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = Primary;
            btn.FlatAppearance.BorderSize  = 1;
            return btn;
        }

        public static TextBox TextInput(string placeholder = "")
        {
            var tb = new TextBox
            {
                Font        = FontBody,
                BackColor   = Surface,
                ForeColor   = TextDark,
                BorderStyle = BorderStyle.FixedSingle,
                Height      = InputHeight
            };
            return tb;
        }

        public static ComboBox ComboInput()
        {
            var cb = new ComboBox
            {
                Font        = FontBody,
                BackColor   = Surface,
                ForeColor   = TextDark,
                FlatStyle   = FlatStyle.Flat,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            return cb;
        }

        public static Label SectionLabel(string text)
        {
            return new Label
            {
                Text        = text,
                Font        = FontHeading3,
                ForeColor   = TextDark,
                UseMnemonic = false,
                AutoSize    = true
            };
        }

        public static Label FieldLabel(string text)
        {
            return new Label
            {
                Text        = text,
                Font        = FontLabel,
                ForeColor   = TextMedium,
                UseMnemonic = false,
                AutoSize    = true
            };
        }

        public static Color StatusColor(ResolveHub.Core.Models.ComplaintStatus status) =>
            status switch
            {
                ResolveHub.Core.Models.ComplaintStatus.Pending    => Pending,
                ResolveHub.Core.Models.ComplaintStatus.InProgress => InProgress,
                ResolveHub.Core.Models.ComplaintStatus.Resolved   => Resolved,
                _                                                  => TextLight
            };

        public static Label TextLabel(string text, Font font, Color color)
        {
            return new Label
            {
                Text      = text,
                Font      = font,
                ForeColor = color,
                AutoSize  = true,
                BackColor = Color.Transparent,
                UseMnemonic = false,
                UseCompatibleTextRendering = false,
                Margin    = Padding.Empty,
                Padding   = new Padding(0, 1, 0, 2)
            };
        }

        public static Label GlyphLabel(string glyph, float size, Color color)
        {
            var font = IconFont(size);
            int box  = font.Height + 8;
            return new Label
            {
                Text      = glyph,
                Font      = font,
                ForeColor = color,
                AutoSize  = false,
                Size      = new Size(box, box),
                MinimumSize = new Size(box, box),
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.Transparent,
                Margin    = Padding.Empty
            };
        }

        public static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
        {
            int d = Math.Max(2, radius * 2);
            var path = new GraphicsPath();
            if (bounds.Width <= d || bounds.Height <= d)
            {
                path.AddRectangle(bounds);
                return path;
            }

            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static string StatusLabel(ResolveHub.Core.Models.ComplaintStatus status) =>
            status switch
            {
                ResolveHub.Core.Models.ComplaintStatus.Pending    => "Pending",
                ResolveHub.Core.Models.ComplaintStatus.InProgress => "In Progress",
                ResolveHub.Core.Models.ComplaintStatus.Resolved   => "Resolved",
                ResolveHub.Core.Models.ComplaintStatus.Rejected   => "Rejected",
                _                                                  => "Unknown"
            };
    }

    public class SurfaceCard : Panel
    {
        public int CornerRadius { get; set; } = AppTheme.CornerRadius;
        public Color Accent { get; set; } = Color.Empty;

        public SurfaceCard()
        {
            BackColor = AppTheme.Surface;
            DoubleBuffered = true;
            ResizeRedraw = true;
            Padding = new Padding(1);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width < 2 || Height < 2) return;

            using var path = AppTheme.RoundedRectangle(new Rectangle(0, 0, Width, Height), CornerRadius);
            var previous = Region;
            Region = new Region(path);
            previous?.Dispose();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using var path = AppTheme.RoundedRectangle(rect, CornerRadius);
            using var pen = new Pen(AppTheme.Border);
            e.Graphics.DrawPath(pen, path);

            if (Accent == Color.Empty) return;
            using var brush = new SolidBrush(Accent);
            e.Graphics.FillRectangle(brush, 0, 0, Width, 4);
        }
    }
}
