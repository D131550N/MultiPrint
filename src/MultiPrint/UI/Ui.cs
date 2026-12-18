using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MultiPrint.UI
{
    /// <summary>DPI scaling, fonts and colors shared by the windows.</summary>
    internal static class Ui
    {
        private static float _scale = -1;

        public static float Scale
        {
            get
            {
                if (_scale < 0)
                {
                    try
                    {
                        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                            _scale = Math.Max(1f, g.DpiX / 96f);
                    }
                    catch (Exception)
                    {
                        _scale = 1f;
                    }
                }

                return _scale;
            }
        }

        public static int S(int pixels) { return (int)Math.Round(pixels * Scale); }

        public static Size S(int width, int height) { return new Size(S(width), S(height)); }

        public static Padding P(int all) { return new Padding(S(all)); }

        public static Padding P(int left, int top, int right, int bottom) { return new Padding(S(left), S(top), S(right), S(bottom)); }

        /// <summary>Segoe UI 9 on Windows Vista and later.</summary>
        public static Font BaseFont
        {
            get { return SystemFonts.MessageBoxFont ?? SystemFonts.DefaultFont; }
        }

        /// <summary>
        /// Heading font, <paramref name="extraPoints"/> larger than the base font: Segoe UI Semibold where the base font is
        /// Segoe UI (Windows Vista and later), the bold base font elsewhere.
        /// </summary>
        public static Font TitleFont(float extraPoints)
        {
            Font baseFont = BaseFont;
            float size = baseFont.SizeInPoints + extraPoints;
            if (baseFont.FontFamily.Name == "Segoe UI")
            {
                // A missing family silently becomes Microsoft Sans Serif: the name tells whether it exists.
                var semibold = new Font("Segoe UI Semibold", size, FontStyle.Regular);
                if (semibold.Name == "Segoe UI Semibold")
                    return semibold;
                semibold.Dispose();
            }

            return new Font(baseFont.FontFamily, size, FontStyle.Bold);
        }

        /// <summary>Distance in pixels from the top of a line of text to its baseline, to line up texts of different sizes.</summary>
        public static int Ascent(Font font)
        {
            FontFamily family = font.FontFamily;
            return (int)Math.Round(font.GetHeight() * family.GetCellAscent(font.Style) / family.GetLineSpacing(font.Style));
        }

        public static bool HighContrast { get { return SystemInformation.HighContrast; } }

        /// <summary>Text of the dialogs, a little softer than black.</summary>
        public static Color BodyText { get { return HighContrast ? SystemColors.WindowText : Color.FromArgb(52, 58, 68); } }

        /// <summary>Headings.</summary>
        public static Color HeadingText { get { return HighContrast ? SystemColors.WindowText : Color.FromArgb(28, 33, 41); } }

        public static Color Accent { get { return HighContrast ? SystemColors.Highlight : Color.FromArgb(30, 99, 214); } }

        public static Color AccentDark { get { return HighContrast ? SystemColors.Highlight : Color.FromArgb(22, 78, 176); } }

        public static Color PanelBack { get { return HighContrast ? SystemColors.Control : Color.FromArgb(246, 247, 249); } }

        public static Color Border { get { return HighContrast ? SystemColors.ControlDark : Color.FromArgb(218, 221, 226); } }

        public static Color MutedText { get { return HighContrast ? SystemColors.GrayText : Color.FromArgb(96, 104, 116); } }

        public static Color Success { get { return HighContrast ? SystemColors.WindowText : Color.FromArgb(22, 128, 61); } }

        public static Color Error { get { return HighContrast ? SystemColors.WindowText : Color.FromArgb(200, 40, 40); } }

        public static Color Warning { get { return HighContrast ? SystemColors.WindowText : Color.FromArgb(180, 110, 0); } }

        public static Label SectionTitle(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Font = new Font(BaseFont.FontFamily, BaseFont.SizeInPoints + 0.5f, FontStyle.Bold),
                ForeColor = HighContrast ? SystemColors.WindowText : Color.FromArgb(40, 48, 60),
                Margin = P(0, 12, 0, 4),
            };
        }

        public static Label FieldLabel(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = P(0, 6, 8, 2),
            };
        }

        public static Label Hint(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                ForeColor = MutedText,
                Margin = P(0, 0, 0, 2),
            };
        }

        public static ComboBox DropDown()
        {
            return new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill,
                Margin = P(0, 3, 0, 3),
                IntegralHeight = false,
                MaxDropDownItems = 20,
            };
        }

        /// <summary>A rectangle with round corners of the given radius.</summary>
        public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            if (d <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }

            path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        /// <summary>Opens a web page in the default browser.</summary>
        public static void OpenInBrowser(IWin32Window owner, string url)
        {
            try
            {
                using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }))
                {
                }
            }
            catch (Exception ex)
            {
                MultiPrint.Core.Log.Error("Não foi possível abrir " + url, ex);
                MessageBox.Show(owner, "Não foi possível abrir o navegador. Acesse este endereço:\n" + url, "MultiPrint",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 0)
                return string.Empty;
            if (bytes < 1024)
                return bytes + " B";
            if (bytes < 1024 * 1024)
                return (bytes / 1024.0).ToString("N0") + " KB";
            if (bytes < 1024L * 1024 * 1024)
                return (bytes / (1024.0 * 1024)).ToString("N1") + " MB";
            return (bytes / (1024.0 * 1024 * 1024)).ToString("N2") + " GB";
        }

        public static string Plural(int count, string singular, string plural)
        {
            return count.ToString("N0") + " " + (count == 1 ? singular : plural);
        }
    }

    /// <summary>A Panel without flicker.</summary>
    internal class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }
    }

    /// <summary>
    /// The main action button: accent color with rounded corners, darker on hover and press, and a clearly
    /// "off" look while disabled (a disabled flat button would keep the blue background with gray text).
    /// </summary>
    internal sealed class AccentButton : Button
    {
        private bool _hover;
        private bool _pressed;

        public AccentButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        /// <summary>Drawn before the text while the button is enabled.</summary>
        public Image EnabledImage { get; set; }

        /// <summary>Drawn before the text while the button is disabled.</summary>
        public Image DisabledImage { get; set; }

        /// <summary>Cream with brown text instead of the blue: a quieter button beside the main one ("Doe um café").</summary>
        public bool Soft { get; set; }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }

            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            _hover = _hover && Enabled;
            _pressed = false;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackgroundColor());
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color fill, text, border = Color.Empty;
            if (Soft)
            {
                fill = !Enabled ? Color.FromArgb(244, 245, 247)
                    : _pressed ? Color.FromArgb(244, 221, 192)
                    : _hover ? Color.FromArgb(250, 235, 214)
                    : Color.FromArgb(255, 247, 236);
                border = Enabled ? Color.FromArgb(230, 196, 154) : Ui.Border;
                text = Enabled ? Icons.Coffee : Color.FromArgb(128, 135, 146);
            }
            else
            {
                fill = !Enabled ? Color.FromArgb(228, 231, 236)
                    : _pressed ? Color.FromArgb(16, 60, 140)
                    : _hover ? Ui.AccentDark
                    : Ui.Accent;
                text = Enabled ? Color.White : Color.FromArgb(128, 135, 146);
            }

            using (GraphicsPath path = Ui.RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), Ui.S(6)))
            using (var brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
                if (border != Color.Empty)
                {
                    using (var pen = new Pen(border))
                        g.DrawPath(pen, path);
                }
            }

            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            Image image = Enabled ? EnabledImage : DisabledImage;
            Size textSize = TextRenderer.MeasureText(g, Text, Font, Size, flags);
            int gap = image != null ? Ui.S(8) : 0;
            int imageWidth = image != null ? image.Width : 0;
            int x = (Width - (imageWidth + gap + textSize.Width)) / 2;
            if (image != null)
                g.DrawImage(image, x, (Height - image.Height) / 2, image.Width, image.Height);
            var textBounds = new Rectangle(x + imageWidth + gap, 0, textSize.Width + 1, Height);
            TextRenderer.DrawText(g, Text, Font, textBounds, text, fill, flags);

            if (Focused && ShowFocusCues && Enabled)
            {
                Rectangle focus = ClientRectangle;
                focus.Inflate(-Ui.S(4), -Ui.S(4));
                ControlPaint.DrawFocusRectangle(g, focus, text, fill);
            }
        }

        private Color BackgroundColor()
        {
            for (Control c = Parent; c != null; c = c.Parent)
            {
                if (c.BackColor.A == 255)
                    return c.BackColor;
            }

            return SystemColors.Control;
        }
    }

    /// <summary>A ListView that does not flicker while statuses are refreshed.</summary>
    internal sealed class SmoothListView : ListView
    {
        public SmoothListView()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }
    }
}
