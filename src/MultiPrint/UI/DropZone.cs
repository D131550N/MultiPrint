using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MultiPrint.UI
{
    /// <summary>The big "drop your files here" area shown while the list is empty. Clicking it opens the file picker.</summary>
    internal sealed class DropZone : BufferedPanel
    {
        private bool _highlight;
        private bool _hover;
        private Bitmap _illustration;

        public DropZone()
        {
            Cursor = Cursors.Hand;
            BackColor = SystemColors.Window;
            AccessibleName = "Área para soltar arquivos";
            AccessibleRole = AccessibleRole.PushButton;
            TabStop = true;
        }

        public string Title = "Arraste arquivos ou pastas para cá";
        public string Subtitle = "ou clique aqui para escolher os arquivos";
        public string Footnote = "Dica: no Explorador de Arquivos, selecione os arquivos, clique com o botão direito e escolha \"Imprimir com MultiPrint\".";

        /// <summary>The formats MultiPrint prints, shown as colored chips.</summary>
        private static readonly KeyValuePair<string, Color>[] Formats =
        {
            new KeyValuePair<string, Color>("PDF", Color.FromArgb(220, 38, 38)),
            new KeyValuePair<string, Color>("JPG", Color.FromArgb(13, 128, 120)),
            new KeyValuePair<string, Color>("PNG", Color.FromArgb(13, 128, 120)),
            new KeyValuePair<string, Color>("TIFF", Color.FromArgb(13, 128, 120)),
            new KeyValuePair<string, Color>("Word", Color.FromArgb(43, 87, 154)),
            new KeyValuePair<string, Color>("Excel", Color.FromArgb(33, 115, 70)),
            new KeyValuePair<string, Color>("PowerPoint", Color.FromArgb(200, 75, 30)),
            new KeyValuePair<string, Color>("TXT", Color.FromArgb(96, 106, 120)),
        };

        public bool Highlight
        {
            get { return _highlight; }
            set
            {
                if (_highlight == value) return;
                _highlight = value;
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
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

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Enter || keyData == Keys.Space || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }

            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);

            Rectangle area = ClientRectangle;
            area.Inflate(-Ui.S(16), -Ui.S(16));
            if (area.Width < 50 || area.Height < 50)
                return;

            // The keyboard focus shows only after the keyboard is used (Windows convention), not right after opening.
            bool active = _highlight || _hover || (Focused && ShowFocusCues);
            Color border = active ? Ui.Accent : Ui.Border;
            Color fill = Ui.HighContrast ? SystemColors.Window : (_highlight ? Color.FromArgb(232, 240, 253) : (_hover ? Color.FromArgb(246, 249, 255) : Color.FromArgb(250, 251, 252)));

            using (GraphicsPath path = Rounded(area, Ui.S(12)))
            {
                using (var brush = new SolidBrush(fill))
                    g.FillPath(brush, path);
                using (var pen = new Pen(border, Math.Max(1.5f, Ui.Scale * 2f)) { DashStyle = DashStyle.Dash })
                    g.DrawPath(pen, path);
            }

            int iconSize = Ui.S(92);
            if (_illustration == null || _illustration.Width != iconSize)
            {
                if (_illustration != null)
                    _illustration.Dispose();
                _illustration = Icons.DropIllustration(iconSize);
            }

            using (var titleFont = new Font(Ui.BaseFont.FontFamily, Ui.BaseFont.SizeInPoints + 5f, FontStyle.Regular))
            using (var subFont = new Font(Ui.BaseFont.FontFamily, Ui.BaseFont.SizeInPoints + 1.5f, FontStyle.Regular))
            {
                int width = area.Width - Ui.S(40);
                Size titleSize = TextRenderer.MeasureText(g, Title, titleFont, new Size(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter);
                Size subSize = TextRenderer.MeasureText(g, Subtitle, subFont, new Size(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter);
                Size noteSize = TextRenderer.MeasureText(g, Footnote, Font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter);
                int gap = Ui.S(10);
                int chipsHeight = Ui.S(22);
                int chipsWidth = ChipsWidth(g);
                bool chips = chipsWidth <= width;
                int total = iconSize + gap * 2 + titleSize.Height + subSize.Height + gap * 2 + noteSize.Height + (chips ? chipsHeight + gap * 2 : 0);
                int y = area.Top + Math.Max(Ui.S(8), (area.Height - total) / 2);
                int cx = area.Left + area.Width / 2;

                g.DrawImage(_illustration, cx - iconSize / 2, y, iconSize, iconSize);
                y += iconSize + gap * 2;

                Color titleColor = Ui.HighContrast ? SystemColors.WindowText : Color.FromArgb(36, 42, 52);
                TextRenderer.DrawText(g, Title, titleFont, new Rectangle(area.Left + Ui.S(20), y, width, titleSize.Height), titleColor,
                    TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter);
                y += titleSize.Height;
                TextRenderer.DrawText(g, Subtitle, subFont, new Rectangle(area.Left + Ui.S(20), y, width, subSize.Height), active ? Ui.Accent : Ui.MutedText,
                    TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter);
                y += subSize.Height + gap * 2;
                if (chips)
                {
                    DrawChips(g, cx - chipsWidth / 2, y, chipsHeight);
                    y += chipsHeight + gap * 2;
                }

                TextRenderer.DrawText(g, Footnote, Font, new Rectangle(area.Left + Ui.S(20), y, width, noteSize.Height), Ui.MutedText,
                    TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter);
            }
        }

        private const TextFormatFlags ChipFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        private int ChipWidth(Graphics g, string text)
        {
            return TextRenderer.MeasureText(g, text, Font, Size.Empty, ChipFlags).Width + Ui.S(16);
        }

        private int ChipsWidth(Graphics g)
        {
            int width = 0;
            foreach (KeyValuePair<string, Color> format in Formats)
                width += ChipWidth(g, format.Key) + Ui.S(6);
            return width - Ui.S(6);
        }

        /// <summary>One rounded chip per format, tinted with the color of the format.</summary>
        private void DrawChips(Graphics g, int x, int y, int height)
        {
            foreach (KeyValuePair<string, Color> format in Formats)
            {
                int width = ChipWidth(g, format.Key);
                var chip = new Rectangle(x, y, width, height);
                Color text = Ui.HighContrast ? SystemColors.WindowText : format.Value;
                using (GraphicsPath path = Rounded(chip, height / 2))
                {
                    if (!Ui.HighContrast)
                    {
                        using (var fill = new SolidBrush(Color.FromArgb(24, format.Value)))
                            g.FillPath(fill, path);
                    }

                    using (var pen = new Pen(Color.FromArgb(Ui.HighContrast ? 255 : 70, text)))
                        g.DrawPath(pen, path);
                }

                TextRenderer.DrawText(g, format.Key, Font, chip, text, ChipFlags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                x += width + Ui.S(6);
            }
        }

        private static GraphicsPath Rounded(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _illustration != null)
            {
                _illustration.Dispose();
                _illustration = null;
            }

            base.Dispose(disposing);
        }
    }
}
