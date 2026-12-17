using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Media;
using System.Windows.Forms;
using MultiPrint.Core;

namespace MultiPrint.UI
{
    /// <summary>How a print run ended.</summary>
    internal enum CompletionKind
    {
        /// <summary>Every file went to the printer.</summary>
        Success,

        /// <summary>Something went to the printer, but some files (or pages) had a problem.</summary>
        Warning,

        /// <summary>Nothing went to the printer.</summary>
        Failed,

        /// <summary>The user canceled.</summary>
        Canceled,
    }

    /// <summary>
    /// The end of a print run, in the look of the main window: a status badge, what went to which printer, the files
    /// that had a problem and the next steps (open the print queue, clear the list).
    /// </summary>
    internal sealed class CompletionForm : Form
    {
        private const int MaxProblemLines = 6;
        private const TextFormatFlags LineFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        private const TextFormatFlags WrapFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;

        private readonly CompletionKind _kind;
        private readonly string _printerName;
        private readonly ToolTip _toolTip = new ToolTip();

        public CompletionForm(CompletionKind kind, int filesSent, int filesTotal, long pagesSent, string printerName, IList<string> problems)
        {
            _kind = kind;
            _printerName = printerName;
            problems = problems ?? new List<string>();

            Text = "MultiPrint";
            Font = Ui.BaseFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = SystemColors.Window;

            // Non-breaking spaces keep the printer name on one line ("Impressora do escritório" is not split).
            string printer = "\"" + (printerName ?? string.Empty).Replace(' ', '\u00A0') + "\"";
            string title, body;
            bool stats = false, clear = false;
            switch (kind)
            {
                case CompletionKind.Success:
                    title = "Impressão enviada";
                    body = (filesSent == 1 ? "O arquivo foi" : "Todos os arquivos foram") + " para a fila da impressora " + printer + ".";
                    stats = clear = true;
                    break;

                case CompletionKind.Warning:
                    if (filesSent < filesTotal)
                    {
                        title = "Alguns arquivos não foram impressos";
                        body = filesSent.ToString("N0") + " de " + Ui.Plural(filesTotal, "arquivo", "arquivos") + (filesSent == 1 ? " foi" : " foram") +
                               " para a fila da impressora " + printer + ". Veja abaixo o que aconteceu com os outros.";
                    }
                    else
                    {
                        title = "Impressão enviada, com avisos";
                        body = (filesSent == 1 ? "O arquivo foi" : "Todos os arquivos foram") + " para a fila da impressora " + printer + ", mas houve avisos.";
                    }

                    stats = clear = true;
                    break;

                case CompletionKind.Failed:
                    title = "Nenhum arquivo foi impresso";
                    body = "Nada foi enviado para a impressora " + printer + "." +
                           (problems.Count == 0 ? string.Empty : problems.Count == 1 ? " Veja o motivo abaixo." : " Veja os motivos abaixo.");
                    break;

                default:
                    title = "Impressão cancelada";
                    body = filesSent == 0
                        ? "Nenhum arquivo chegou a ser enviado para a impressora."
                        : Ui.Plural(filesSent, "arquivo enviado", "arquivos enviados") + " (" + Ui.Plural((int)Math.Min(int.MaxValue, pagesSent), "página", "páginas") +
                          ") antes do cancelamento " + (filesSent == 1 ? "continua" : "continuam") + " na fila da impressora " + printer + ". Para " +
                          (filesSent == 1 ? "tirá-lo" : "tirá-los") + " de lá, abra a fila da impressora.";
                    break;
            }

            int width = Ui.S(500);
            int left = Ui.S(24);
            int top = Ui.S(24);
            int badgeSize = Ui.S(48);
            int textLeft = left + badgeSize + Ui.S(16);
            int textWidth = width - textLeft - Ui.S(28);

            var badge = new PictureBox
            {
                Image = Icons.StatusBadge(badgeSize, kind),
                Size = new Size(badgeSize, badgeSize),
                Location = new Point(left, top),
                AccessibleName = title,
                AccessibleRole = AccessibleRole.Graphic,
            };
            Controls.Add(badge);

            Label heading = AddText(title, Ui.TitleFont(5f), Ui.HeadingText, textLeft, top + Ui.S(2), textWidth);
            Label text = AddText(body, Font, Ui.BodyText, textLeft, heading.Bottom + Ui.S(6), textWidth);
            int y = text.Bottom;

            if (stats)
            {
                y += Ui.S(16);
                var files = new StatTile(filesSent.ToString("N0"), filesSent == 1 ? "arquivo" : "arquivos") { Location = new Point(textLeft, y) };
                var pages = new StatTile(pagesSent.ToString("N0"), pagesSent == 1 ? "página" : "páginas") { Location = new Point(files.Right + Ui.S(10), y) };
                Controls.Add(files);
                Controls.Add(pages);
                y = files.Bottom;
            }

            if (problems.Count > 0)
            {
                y += Ui.S(16);
                var note = new NoteBox(kind, problems, textWidth, Font) { Location = new Point(textLeft, y) };
                Controls.Add(note);
                y = note.Bottom;
            }

            y = Math.Max(y, badge.Bottom) + Ui.S(24);

            // Footer: the same light band as the bottom of the main window, with the buttons on the right.
            var footer = new FooterPanel { Location = new Point(0, y), Size = new Size(width, Ui.S(64)), BackColor = Ui.PanelBack };
            Controls.Add(footer);

            Button ok = Ui.HighContrast ? new Button { UseVisualStyleBackColor = true } : new AccentButton();
            ok.Text = "OK";
            ok.DialogResult = DialogResult.OK;
            ok.Size = Ui.S(100, 34);
            ok.Location = new Point(width - Ui.S(24) - ok.Width, (footer.Height - ok.Height) / 2);
            footer.Controls.Add(ok);

            if (clear)
            {
                var clearButton = new Button { Text = "Limpar a lista", UseVisualStyleBackColor = true };
                clearButton.Size = new Size(Math.Max(Ui.S(120), TextRenderer.MeasureText(clearButton.Text, Font).Width + Ui.S(32)), ok.Height);
                clearButton.Location = new Point(ok.Left - Ui.S(8) - clearButton.Width, ok.Top);
                clearButton.Click += (s, e) =>
                {
                    ClearListRequested = true;
                    DialogResult = DialogResult.OK;
                };
                _toolTip.SetToolTip(clearButton, "Tira todos os arquivos da lista, para começar outra impressão.");
                footer.Controls.Add(clearButton);
            }

            if (filesSent > 0 && !string.IsNullOrEmpty(printerName))
            {
                var queue = new LinkLabel
                {
                    Text = "Abrir a fila da impressora",
                    AutoSize = true,
                    LinkBehavior = LinkBehavior.HoverUnderline,
                    LinkColor = Ui.Accent,
                    ActiveLinkColor = Ui.AccentDark,
                    VisitedLinkColor = Ui.Accent,
                    UseMnemonic = false,
                };
                queue.Location = new Point(left, (footer.Height - queue.PreferredHeight) / 2);
                queue.LinkClicked += (s, e) => OpenQueue();
                _toolTip.SetToolTip(queue, "Mostra os trabalhos que estão na fila da impressora " + printer + ".");
                footer.Controls.Add(queue);
            }

            ClientSize = new Size(width, footer.Bottom);
            AcceptButton = ok;
            CancelButton = ok;
        }

        /// <summary>The user chose "Limpar a lista".</summary>
        public bool ClearListRequested { get; private set; }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                if (_kind == CompletionKind.Warning || _kind == CompletionKind.Failed)
                    SystemSounds.Exclamation.Play();
                else
                    SystemSounds.Asterisk.Play();
            }
            catch (Exception)
            {
                // No sound: nothing to do.
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _toolTip.Dispose();
            base.Dispose(disposing);
        }

        private Label AddText(string text, Font font, Color color, int x, int y, int width)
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
            Controls.Add(label);
            return label;
        }

        private void OpenQueue()
        {
            try
            {
                var info = new ProcessStartInfo("rundll32.exe", "printui.dll,PrintUIEntry /o /n \"" + _printerName + "\"") { UseShellExecute = false };
                using (Process.Start(info))
                {
                }
            }
            catch (Exception ex)
            {
                Log.Error("Não foi possível abrir a fila da impressora " + _printerName, ex);
                MessageBox.Show(this, "Não foi possível abrir a fila de impressão:\n" + ex.Message, "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        /// <summary>The light band at the bottom, with a line on top.</summary>
        private sealed class FooterPanel : BufferedPanel
        {
            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                using (var pen = new Pen(Ui.Border))
                    e.Graphics.DrawLine(pen, 0, 0, Width, 0);
            }
        }

        /// <summary>A number with its caption below, on a rounded light tile ("12 / arquivos").</summary>
        private sealed class StatTile : Control
        {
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

        /// <summary>The files that had a problem, on a tinted box: amber for warnings, red when nothing was printed.</summary>
        private sealed class NoteBox : Control
        {
            private readonly string _heading;
            private readonly List<string> _lines = new List<string>();
            private readonly Font _headingFont;
            private readonly Color _back;
            private readonly Color _border;
            private readonly Color _headingColor;
            private readonly int _pad = Ui.S(14);
            private readonly int _bullet = Ui.S(14);

            public NoteBox(CompletionKind kind, IList<string> problems, int width, Font font)
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, false);
                TabStop = false;
                Font = font;
                _headingFont = new Font(font, FontStyle.Bold);
                _heading = problems.Count == 1 ? "Arquivo com problema" : "Arquivos com problema (" + problems.Count.ToString("N0") + ")";
                for (int i = 0; i < problems.Count && i < MaxProblemLines; i++)
                    _lines.Add(Shorten(problems[i]));
                if (problems.Count > MaxProblemLines)
                    _lines.Add("... e mais " + (problems.Count - MaxProblemLines).ToString("N0") + ". A coluna \"Situação\" da lista mostra todos.");
                Text = _heading + ": " + string.Join("; ", _lines.ToArray());
                AccessibleRole = AccessibleRole.StaticText;

                if (Ui.HighContrast)
                {
                    _back = SystemColors.Window;
                    _border = SystemColors.WindowText;
                    _headingColor = SystemColors.WindowText;
                }
                else if (kind == CompletionKind.Failed)
                {
                    _back = Color.FromArgb(253, 239, 239);
                    _border = Color.FromArgb(242, 198, 198);
                    _headingColor = Color.FromArgb(164, 32, 36);
                }
                else if (kind == CompletionKind.Warning)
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
    }
}
