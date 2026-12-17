using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MultiPrint.UI
{
    /// <summary>
    /// The look shared by the app's dialogs: white page, a round badge with a heading and a short text on the left,
    /// content aligned with the text, and a light footer band with the buttons on the right.
    /// </summary>
    internal abstract class CardDialog : Form
    {
        protected const TextFormatFlags LineFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        protected const TextFormatFlags WrapFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;

        private readonly ToolTip _toolTip = new ToolTip();
        private readonly List<Font> _fonts = new List<Font>();
        private DialogFooter _footer;
        private int _footerRight;
        private int _footerLeft;

        protected CardDialog(string caption, int width)
        {
            Text = caption;
            Font = Ui.BaseFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = SystemColors.Window;

            DialogWidth = width;
            ContentLeft = Ui.S(24);
            ContentTop = Ui.S(24);
            BadgeSize = Ui.S(48);
            TextLeft = ContentLeft + BadgeSize + Ui.S(16);
            TextWidth = DialogWidth - TextLeft - Ui.S(28);
        }

        protected int DialogWidth { get; private set; }

        protected int ContentLeft { get; private set; }

        protected int ContentTop { get; private set; }

        protected int BadgeSize { get; private set; }

        /// <summary>Left edge of the heading and of everything below it.</summary>
        protected int TextLeft { get; private set; }

        protected int TextWidth { get; private set; }

        protected ToolTip ToolTips { get { return _toolTip; } }

        protected DialogFooter Footer { get { return _footer; } }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _toolTip.Dispose();
                foreach (Font font in _fonts)
                    font.Dispose();
                _fonts.Clear();
            }

            base.Dispose(disposing);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // The main button starts with the focus, even when a link comes before it.
            var accept = AcceptButton as Control;
            if (accept != null)
                accept.Focus();
        }

        /// <summary>A font created for this dialog, disposed with it.</summary>
        protected Font OwnFont(Font font)
        {
            _fonts.Add(font);
            return font;
        }

        /// <summary>A wrapped label with the height its text needs, on the dialog or on <paramref name="parent"/>.</summary>
        protected Label AddText(string text, Font font, Color color, int x, int y, int width, Control parent = null)
        {
            var label = new Label
            {
                Text = text,
                Font = font,
                ForeColor = color,
                AutoSize = false,
                UseMnemonic = false,
                Location = new Point(x, y),
            };
            label.Size = new Size(width, label.GetPreferredSize(new Size(width, 0)).Height);
            (parent ?? this).Controls.Add(label);
            return label;
        }

        /// <summary>The badge with the heading and the text beside it. Returns the bottom of the text.</summary>
        protected int AddHeader(Image badge, string title, string body, out PictureBox badgeBox)
        {
            badgeBox = new PictureBox
            {
                Image = badge,
                Size = new Size(BadgeSize, BadgeSize),
                Location = new Point(ContentLeft, ContentTop),
                AccessibleName = title,
                AccessibleRole = AccessibleRole.Graphic,
            };
            Controls.Add(badgeBox);

            Label heading = AddText(title, OwnFont(Ui.TitleFont(5f)), Ui.HeadingText, TextLeft, ContentTop + Ui.S(2), TextWidth);
            if (string.IsNullOrEmpty(body))
                return heading.Bottom;
            Label text = AddText(body, Font, Ui.BodyText, TextLeft, heading.Bottom + Ui.S(6), TextWidth);
            return text.Bottom;
        }

        /// <summary>The footer band starting at <paramref name="y"/>; the dialog ends with it.</summary>
        protected DialogFooter AddFooter(int y)
        {
            _footer = new DialogFooter { Location = new Point(0, y), Size = new Size(DialogWidth, Ui.S(64)), BackColor = Ui.PanelBack };
            Controls.Add(_footer);
            _footerRight = DialogWidth - Ui.S(24);
            _footerLeft = ContentLeft;
            ClientSize = new Size(DialogWidth, _footer.Bottom);
            return _footer;
        }

        /// <summary>A footer button, placed right to left: the first one added is the rightmost.</summary>
        protected Button AddFooterButton(string text, bool primary, Image image = null)
        {
            Button button;
            if (primary && !Ui.HighContrast)
                button = new AccentButton { EnabledImage = image };
            else
                button = new Button { UseVisualStyleBackColor = true, Image = image, TextImageRelation = TextImageRelation.ImageBeforeText };

            button.Text = text;
            int textWidth = TextRenderer.MeasureText(text, Font).Width;
            int imageWidth = image != null ? image.Width + Ui.S(8) : 0;
            button.Size = new Size(Math.Max(Ui.S(100), textWidth + imageWidth + Ui.S(40)), Ui.S(34));
            button.Location = new Point(_footerRight - button.Width, (_footer.Height - button.Height) / 2);
            _footerRight = button.Left - Ui.S(8);
            _footer.Controls.Add(button);
            return button;
        }

        /// <summary>A link on the left of the footer; links and check boxes go left to right.</summary>
        protected LinkLabel AddFooterLink(string text, string toolTip, EventHandler click)
        {
            LinkLabel link = NewLink(text, toolTip, click);
            link.Location = new Point(_footerLeft, (_footer.Height - link.PreferredHeight) / 2);
            _footer.Controls.Add(link);
            _footerLeft = link.Left + link.PreferredWidth + Ui.S(16);
            return link;
        }

        /// <summary>A link in the accent color, underlined on hover; not added to the dialog yet.</summary>
        protected LinkLabel NewLink(string text, string toolTip, EventHandler click)
        {
            var link = new LinkLabel
            {
                Text = text,
                AutoSize = true,
                LinkBehavior = LinkBehavior.HoverUnderline,
                LinkColor = Ui.Accent,
                ActiveLinkColor = Ui.AccentDark,
                VisitedLinkColor = Ui.Accent,
                UseMnemonic = false,
            };
            link.LinkClicked += (s, e) => click(s, e);
            if (!string.IsNullOrEmpty(toolTip))
                _toolTip.SetToolTip(link, toolTip);
            return link;
        }

        /// <summary>A check box on the left of the footer.</summary>
        protected CheckBox AddFooterCheck(string text, string toolTip)
        {
            var check = new CheckBox { Text = text, AutoSize = true, UseVisualStyleBackColor = true };
            Size size = check.GetPreferredSize(Size.Empty);
            check.Location = new Point(_footerLeft, (_footer.Height - size.Height) / 2);
            if (!string.IsNullOrEmpty(toolTip))
                _toolTip.SetToolTip(check, toolTip);
            _footer.Controls.Add(check);
            _footerLeft = check.Left + size.Width + Ui.S(16);
            return check;
        }
    }

    /// <summary>The light band at the bottom of the dialogs, with a line on top.</summary>
    internal sealed class DialogFooter : BufferedPanel
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Ui.Border))
                e.Graphics.DrawLine(pen, 0, 0, Width, 0);
        }
    }

    /// <summary>A number with its caption below, on a rounded light tile ("12 / arquivos").</summary>
    internal sealed class StatTile : Control
    {
        private const TextFormatFlags LineFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        private readonly string _value;
        private readonly string _caption;
        private readonly Font _valueFont;
        private readonly int _padX = Ui.S(16);
        private readonly int _padY = Ui.S(10);

        public StatTile(string value, string caption)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            _value = value;
            _caption = caption;
            _valueFont = Ui.TitleFont(8f);
            Font = Ui.BaseFont;
            Text = value + " " + caption;
            AccessibleRole = AccessibleRole.StaticText;

            Size valueSize = TextRenderer.MeasureText(value, _valueFont, Size.Empty, LineFlags);
            Size captionSize = TextRenderer.MeasureText(caption, Font, Size.Empty, LineFlags);
            Size = new Size(Math.Max(Ui.S(104), Math.Max(valueSize.Width, captionSize.Width) + 2 * _padX),
                _padY + valueSize.Height + Ui.S(1) + captionSize.Height + _padY + Ui.S(2));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _valueFont.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : SystemColors.Window);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color back = Ui.HighContrast ? SystemColors.Window : Ui.PanelBack;
            using (GraphicsPath path = Ui.RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), Ui.S(8)))
            using (var fill = new SolidBrush(back))
            using (var border = new Pen(Ui.Border))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }

            Size valueSize = TextRenderer.MeasureText(g, _value, _valueFont, Size.Empty, LineFlags);
            TextRenderer.DrawText(g, _value, _valueFont, new Point(_padX, _padY), Ui.HeadingText, back, LineFlags);
            TextRenderer.DrawText(g, _caption, Font, new Point(_padX, _padY + valueSize.Height + Ui.S(1)), Ui.MutedText, back, LineFlags);
        }
    }

    /// <summary>Tint of a <see cref="NoteBox"/>.</summary>
    internal enum NoteTone
    {
        Neutral,
        Warning,
        Error,
    }

    /// <summary>A heading and a bulleted list on a tinted, rounded box: amber for warnings, red for errors.</summary>
    internal sealed class NoteBox : Control
    {
        /// <summary>Lines shown before "... e mais N".</summary>
        public const int MaxLines = 6;

        private const TextFormatFlags LineFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        private const TextFormatFlags WrapFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;

        private readonly string _heading;
        private readonly List<string> _lines = new List<string>();
        private readonly Font _headingFont;
        private readonly Color _back;
        private readonly Color _border;
        private readonly Color _headingColor;
        private readonly int _pad = Ui.S(14);
        private readonly int _bullet = Ui.S(14);

        /// <param name="moreText">What follows "... e mais N" when the list is cut, e.g. "A coluna "Situação" da lista mostra todos."</param>
        public NoteBox(NoteTone tone, string heading, IList<string> items, string moreText, int width, Font font)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Font = font;
            _headingFont = new Font(font, FontStyle.Bold);
            _heading = heading;
            for (int i = 0; i < items.Count && i < MaxLines; i++)
                _lines.Add(Shorten(items[i]));
            if (items.Count > MaxLines)
                _lines.Add("... e mais " + (items.Count - MaxLines).ToString("N0") + "." + (string.IsNullOrEmpty(moreText) ? string.Empty : " " + moreText));
            Text = _heading + ": " + string.Join("; ", _lines.ToArray());
            AccessibleRole = AccessibleRole.StaticText;

            if (Ui.HighContrast)
            {
                _back = SystemColors.Window;
                _border = SystemColors.WindowText;
                _headingColor = SystemColors.WindowText;
            }
            else if (tone == NoteTone.Error)
            {
                _back = Color.FromArgb(253, 239, 239);
                _border = Color.FromArgb(242, 198, 198);
                _headingColor = Color.FromArgb(164, 32, 36);
            }
            else if (tone == NoteTone.Warning)
            {
                _back = Color.FromArgb(255, 248, 232);
                _border = Color.FromArgb(242, 219, 166);
                _headingColor = Color.FromArgb(133, 84, 0);
            }
            else
            {
                _back = Ui.PanelBack;
                _border = Ui.Border;
                _headingColor = Ui.HeadingText;
            }

            int height = _pad + Measure(_heading, _headingFont, width - 2 * _pad) + Ui.S(6);
            foreach (string line in _lines)
                height += Measure(line, Font, width - 2 * _pad - _bullet) + Ui.S(3);
            Size = new Size(width, height + _pad - Ui.S(3));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _headingFont.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : SystemColors.Window);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Ui.RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), Ui.S(8)))
            using (var fill = new SolidBrush(_back))
            using (var border = new Pen(_border))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }

            int inner = Width - 2 * _pad;
            int y = _pad;
            int h = Measure(_heading, _headingFont, inner);
            TextRenderer.DrawText(g, _heading, _headingFont, new Rectangle(_pad, y, inner, h), _headingColor, _back, WrapFlags);
            y += h + Ui.S(6);
            foreach (string line in _lines)
            {
                h = Measure(line, Font, inner - _bullet);
                if (!line.StartsWith("...", StringComparison.Ordinal))
                    TextRenderer.DrawText(g, "\u2022", Font, new Point(_pad + Ui.S(2), y), _headingColor, _back, LineFlags);
                TextRenderer.DrawText(g, line, Font, new Rectangle(_pad + _bullet, y, inner - _bullet, h), Ui.BodyText, _back, WrapFlags);
                y += h + Ui.S(3);
            }
        }

        private static int Measure(string text, Font font, int width)
        {
            return TextRenderer.MeasureText(text, font, new Size(width, int.MaxValue), WrapFlags).Height;
        }

        private static string Shorten(string text)
        {
            const int max = 160;
            return text.Length <= max ? text : text.Substring(0, max - 1) + "\u2026";
        }
    }

    /// <summary>Label and value rows on a light rounded box ("Impressora    Impressora do escritório").</summary>
    internal sealed class SummaryBox : Control
    {
        private const TextFormatFlags LineFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        private const TextFormatFlags WrapFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;
        private const TextFormatFlags PathFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.PathEllipsis;

        private readonly List<KeyValuePair<string, string>> _rows = new List<KeyValuePair<string, string>>();
        private readonly List<bool> _paths = new List<bool>();
        private readonly int _padX = Ui.S(14);
        private readonly int _padY = Ui.S(12);
        private readonly int _rowGap = Ui.S(6);
        private int _labelWidth;

        public SummaryBox(int width, Font font)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Font = font;
            AccessibleRole = AccessibleRole.StaticText;
            Width = width;
        }

        public int Count { get { return _rows.Count; } }

        /// <summary>Adds a row; a <paramref name="path"/> value stays on one line, with "..." in the middle when too long.</summary>
        public void Add(string label, string value, bool path = false)
        {
            _rows.Add(new KeyValuePair<string, string>(label, string.IsNullOrEmpty(value) ? "-" : value));
            _paths.Add(path);
            Measure();
        }

        /// <summary>The rows as "Label: value" lines, for the clipboard.</summary>
        public string ToText()
        {
            var lines = new List<string>();
            foreach (KeyValuePair<string, string> row in _rows)
                lines.Add(row.Key + ": " + row.Value);
            return string.Join(Environment.NewLine, lines.ToArray());
        }

        private void Measure()
        {
            _labelWidth = 0;
            foreach (KeyValuePair<string, string> row in _rows)
                _labelWidth = Math.Max(_labelWidth, TextRenderer.MeasureText(row.Key, Font, Size.Empty, LineFlags).Width);
            _labelWidth += Ui.S(16);

            int height = _padY;
            for (int i = 0; i < _rows.Count; i++)
                height += RowHeight(i) + (i > 0 ? _rowGap : 0);
            Height = height + _padY;

            var text = new List<string>();
            foreach (KeyValuePair<string, string> row in _rows)
                text.Add(row.Key + ": " + row.Value);
            Text = string.Join("; ", text.ToArray());
            Invalidate();
        }

        private int ValueWidth { get { return Width - 2 * _padX - _labelWidth; } }

        private int RowHeight(int i)
        {
            int label = TextRenderer.MeasureText(_rows[i].Key, Font, Size.Empty, LineFlags).Height;
            int value = _paths[i]
                ? TextRenderer.MeasureText("Ag", Font, Size.Empty, PathFlags).Height
                : TextRenderer.MeasureText(_rows[i].Value, Font, new Size(Math.Max(1, ValueWidth), int.MaxValue), WrapFlags).Height;
            return Math.Max(label, value);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : SystemColors.Window);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color back = Ui.HighContrast ? SystemColors.Window : Ui.PanelBack;
            using (GraphicsPath path = Ui.RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), Ui.S(8)))
            using (var fill = new SolidBrush(back))
            using (var border = new Pen(Ui.Border))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }

            int y = _padY;
            for (int i = 0; i < _rows.Count; i++)
            {
                if (i > 0)
                    y += _rowGap;
                int h = RowHeight(i);
                TextRenderer.DrawText(g, _rows[i].Key, Font, new Point(_padX, y), Ui.MutedText, back, LineFlags);
                var valueBounds = new Rectangle(_padX + _labelWidth, y, ValueWidth, h);
                TextRenderer.DrawText(g, _rows[i].Value, Font, valueBounds, Ui.HeadingText, back, _paths[i] ? PathFlags : WrapFlags);
                y += h;
            }
        }
    }
}
