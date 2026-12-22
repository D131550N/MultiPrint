using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using MultiPrint.Core;
using MultiPrint.Pdf;
using MultiPrint.Printing;
using MultiPrint.Shell;

namespace MultiPrint.UI
{
    /// <summary>
    /// About MultiPrint: name and version on a light band, how to use it, the keyboard shortcuts and the technical
    /// details that help when asking for support (with a button that copies them).
    /// </summary>
    internal sealed class AboutForm : CardDialog
    {
        private readonly string _version;
        private readonly SummaryBox _info;
        private readonly LinkLabel _copy;
        private readonly Timer _copiedTimer = new Timer { Interval = 2000 };
        private readonly LinkLabel _update;
        private ReleaseInfo _newRelease;
        private bool _checking;

        public AboutForm()
            : base("Sobre o MultiPrint", Ui.S(540))
        {
            _version = typeof(AboutForm).Assembly.GetName().Version.ToString(3);
            int width = DialogWidth - 2 * ContentLeft;

            // Band at the top: the icon, the name and the version.
            var band = new HeaderBand { Location = Point.Empty, Width = DialogWidth };
            Controls.Add(band);
            int iconSize = Ui.S(64);
            var icon = new PictureBox
            {
                Image = Icons.AppImage(iconSize),
                Size = new Size(iconSize, iconSize),
                Location = new Point(ContentLeft, Ui.S(22)),
                AccessibleName = "MultiPrint",
                AccessibleRole = AccessibleRole.Graphic,
            };
            band.Controls.Add(icon);

            int textLeft = icon.Right + Ui.S(18);
            int textWidth = DialogWidth - textLeft - ContentLeft;
            Label name = AddText("MultiPrint", OwnFont(Ui.TitleFont(9f)), Ui.HeadingText, textLeft, Ui.S(18), textWidth, band);
            var version = new Label
            {
                Text = "Versão " + _version,
                AutoSize = true,
                ForeColor = Ui.MutedText,
                UseMnemonic = false,
                Location = new Point(textLeft, name.Bottom),
            };
            band.Controls.Add(version);
            _update = NewLink("Procurar atualizações", "Consulta no GitHub se há uma versão mais nova do MultiPrint.", (s, e) => OnUpdateLink());
            _update.Location = new Point(version.Left + version.PreferredWidth + Ui.S(12), version.Top);
            band.Controls.Add(_update);
            Label tagline = AddText("Imprima vários arquivos de uma só vez (PDFs, imagens, Word, Excel, PowerPoint e textos), sem limite de arquivos ou de páginas.", Font, Ui.BodyText,
                textLeft, version.Top + version.PreferredHeight + Ui.S(6), textWidth, band);
            band.Height = Math.Max(icon.Bottom, tagline.Bottom) + Ui.S(22);

            // How to use.
            int y = band.Bottom + Ui.S(20);
            y = AddSection("Como usar", y);
            var steps = new StepList(width, Font,
                "Arraste arquivos ou pastas para a janela, ou clique com o botão direito nos arquivos e escolha \"" + ShellIntegration.PdfVerbText + "\".",
                "Escolha a impressora e as opções. Para mudar orientação, tamanho ou cópias de um arquivo só, use Alt+Enter na lista.",
                "Clique em Imprimir e acompanhe o andamento na lista.")
            {
                Location = new Point(ContentLeft, y),
            };
            Controls.Add(steps);
            y = steps.Bottom + Ui.S(20);

            // Keyboard shortcuts.
            y = AddSection("Atalhos do teclado", y);
            var keys = new ShortcutGrid(width, Font, new[]
            {
                "Ctrl+O", "Adicionar arquivos",
                "Delete", "Remover da lista",
                "Ctrl+P", "Imprimir",
                "Alt+Enter", "Ajustes do arquivo",
                "Alt+\u2191 \u2193", "Mover na lista",
                "Ctrl+A", "Selecionar todos",
                "Enter", "Abrir o arquivo",
                "F1", "Esta janela",
            })
            {
                Location = new Point(ContentLeft, y),
            };
            Controls.Add(keys);
            y = keys.Bottom + Ui.S(20);

            // Technical details, with a link that copies them for a support request.
            Label infoTitle;
            y = AddSection("Informações técnicas", y, out infoTitle);
            _copy = NewLink("Copiar", "Copia a versão e as informações técnicas, para colar em um pedido de suporte.", (s, e) => CopyInfo());
            _copy.Location = new Point(0, infoTitle.Top + Ui.Ascent(infoTitle.Font) - Ui.Ascent(_copy.Font));
            Controls.Add(_copy);
            AlignCopyLink();
            _copy.BringToFront(); // above the heading, which spans the whole width
            _info = new SummaryBox(width, Font) { Location = new Point(ContentLeft, y) };
            string library = Pdfium.LibraryPath;
            _info.Add("Leitor de PDF", "PDFium" + LibraryVersion(library));
            _info.Add("Componente", library ?? "pdfium.dll não encontrado: reinstale o MultiPrint", library != null);
            _info.Add("Documentos", DocumentConverter.ConverterDescription());
            _info.Add(".NET", SystemInfo.DotNetDescription());
            _info.Add("Windows", SystemInfo.WindowsDescription());
            _info.Add("Registro", Log.FilePath, true);
            Controls.Add(_info);
            y = _info.Bottom + Ui.S(24);

            AddFooter(y);
            Button ok = AddFooterButton("OK", true);
            ok.DialogResult = DialogResult.OK;
            _copiedTimer.Tick += (s, e) =>
            {
                _copiedTimer.Stop();
                _copy.Text = "Copiar";
                AlignCopyLink();
            };

            AddFooterLink("Licenças", "Avisos e licenças dos componentes de terceiros (PDFium).", (s, e) => OpenNotices());
            AddFooterLink("Pasta do registro", "Abre a pasta do registro de diagnóstico.", (s, e) => OpenLogFolder());

            AcceptButton = ok;
            CancelButton = ok;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _copiedTimer.Dispose();
            base.Dispose(disposing);
        }

        private int AddSection(string title, int y)
        {
            Label label;
            return AddSection(title, y, out label);
        }

        private int AddSection(string title, int y, out Label label)
        {
            label = AddText(title, OwnFont(Ui.TitleFont(1.5f)), Ui.HeadingText, ContentLeft, y, DialogWidth - 2 * ContentLeft);
            return label.Bottom + Ui.S(8);
        }

        /// <summary>"Procurar atualizações": asks GitHub in the background; after a new version is found, opens its page.</summary>
        private void OnUpdateLink()
        {
            if (_newRelease != null)
            {
                Ui.OpenInBrowser(this, _newRelease.PageUrl);
                return;
            }

            if (_checking)
                return;
            _checking = true;
            SetUpdateText("Procurando...", false);

            var thread = new System.Threading.Thread(() =>
            {
                ReleaseInfo latest = null;
                Exception error = null;
                try
                {
                    latest = UpdateChecker.FetchLatest();
                }
                catch (Exception ex)
                {
                    error = ex;
                }

                try
                {
                    if (!IsDisposed && IsHandleCreated)
                        BeginInvoke((MethodInvoker)(() => ShowUpdateResult(latest, error)));
                }
                catch (InvalidOperationException)
                {
                    // Window closed meanwhile.
                }
            })
            { IsBackground = true, Name = "MultiPrint update check" };
            thread.Start();
        }

        private void ShowUpdateResult(ReleaseInfo latest, Exception error)
        {
            _checking = false;
            if (error != null)
            {
                var failure = error as UpdateCheckException;
                Log.Info("Não foi possível procurar uma nova versão: " + (failure != null ? failure.Detail : error.ToString()));
                SetUpdateText((failure != null ? failure.Summary : "Não foi possível consultar o GitHub") + ". Tentar de novo", true);
                ToolTips.SetToolTip(_update, failure != null ? failure.Message : "Não foi possível consultar o GitHub. Detalhe: " + error.Message);
                return;
            }

            if (latest != null)
                Log.Info("Versão mais recente no GitHub: " + latest.Version.ToString(3) + " (" + latest.Source + ")");
            if (latest != null && latest.Version > UpdateChecker.CurrentVersion)
            {
                _newRelease = latest;
                SetUpdateText("Nova versão " + latest.Version.ToString(3) + ": baixar no GitHub", true);
                ToolTips.SetToolTip(_update, "Abre a página da versão " + latest.Version.ToString(3) + " no GitHub.");
            }
            else
            {
                SetUpdateText("Esta é a versão mais recente.", false);
                ToolTips.SetToolTip(_update, null);
            }
        }

        private void SetUpdateText(string text, bool clickable)
        {
            _update.Text = text;
            _update.LinkArea = clickable ? new LinkArea(0, text.Length) : new LinkArea(0, 0);
            _update.ForeColor = Ui.MutedText;
            _update.Size = _update.PreferredSize;
        }

        /// <summary>Keeps the "Copiar" link on the right edge when its text changes.</summary>
        private void AlignCopyLink()
        {
            _copy.Size = _copy.PreferredSize;
            _copy.Left = DialogWidth - ContentLeft - _copy.Width;
        }

        private static string LibraryVersion(string path)
        {
            try
            {
                if (path == null)
                    return string.Empty;
                FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
                string version = info.ProductVersion ?? info.FileVersion;
                return string.IsNullOrEmpty(version) ? string.Empty : " " + version.Trim();
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private void CopyInfo()
        {
            try
            {
                Clipboard.SetText("MultiPrint " + _version + Environment.NewLine + _info.ToText());
                _copy.Text = "Copiado!";
                AlignCopyLink();
                _copiedTimer.Stop();
                _copiedTimer.Start();
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao copiar as informações", ex);
                MessageBox.Show(this, "Não foi possível copiar:\n" + ex.Message, "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OpenNotices()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "THIRD-PARTY-NOTICES.txt");
            if (!File.Exists(path))
            {
                MessageBox.Show(this, "O arquivo de licenças não foi encontrado na pasta do MultiPrint:\n" + path, "MultiPrint",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Start(path, null);
        }

        private void OpenLogFolder()
        {
            string path = Log.FilePath;
            if (File.Exists(path))
                Start("explorer.exe", "/select,\"" + path + "\"");
            else if (Directory.Exists(Path.GetDirectoryName(path)))
                Start(Path.GetDirectoryName(path), null);
            else
                MessageBox.Show(this, "O registro ainda não foi criado: ele começa quando há algo a registrar.", "MultiPrint",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void Start(string file, string arguments)
        {
            try
            {
                using (Process.Start(new ProcessStartInfo(file) { Arguments = arguments ?? string.Empty, UseShellExecute = true }))
                {
                }
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao abrir " + file, ex);
                MessageBox.Show(this, "Não foi possível abrir:\n" + ex.Message, "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        /// <summary>The light blue band at the top, with a line below.</summary>
        private sealed class HeaderBand : BufferedPanel
        {
            public HeaderBand()
            {
                BackColor = Ui.HighContrast ? SystemColors.Window : Color.FromArgb(240, 245, 253);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                using (var pen = new Pen(Ui.HighContrast ? SystemColors.WindowText : Color.FromArgb(214, 225, 243)))
                    e.Graphics.DrawLine(pen, 0, Height - 1, Width, Height - 1);
            }
        }
    }

    /// <summary>Numbered steps: a round number and a wrapped text on each line.</summary>
    internal sealed class StepList : Control
    {
        private const TextFormatFlags LineFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        private const TextFormatFlags WrapFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;
        private const TextFormatFlags CenterFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                                                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;

        private readonly string[] _steps;
        private readonly Font _numberFont;
        private readonly int _circle = Ui.S(22);
        private readonly int _gap = Ui.S(12);
        private readonly int _rowGap = Ui.S(8);

        public StepList(int width, Font font, params string[] steps)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Font = font;
            _numberFont = new Font(font, FontStyle.Bold);
            _steps = steps;
            AccessibleRole = AccessibleRole.StaticText;

            var text = new List<string>();
            for (int i = 0; i < steps.Length; i++)
                text.Add((i + 1) + ". " + steps[i]);
            Text = string.Join(" ", text.ToArray());

            Width = width;
            int height = 0;
            for (int i = 0; i < steps.Length; i++)
                height += RowHeight(i) + (i > 0 ? _rowGap : 0);
            Height = height;
        }

        private int TextWidth { get { return Width - _circle - _gap; } }

        /// <summary>Moves the text down so that its first line is centered on the number.</summary>
        private int TextOffset { get { return Math.Max(0, (_circle - TextRenderer.MeasureText("Ag", Font, Size.Empty, LineFlags).Height) / 2); } }

        private int RowHeight(int i)
        {
            int text = TextRenderer.MeasureText(_steps[i], Font, new Size(TextWidth, int.MaxValue), WrapFlags).Height;
            return Math.Max(_circle, TextOffset + text);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _numberFont.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color back = Parent != null ? Parent.BackColor : SystemColors.Window;
            g.Clear(back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color tint = Ui.HighContrast ? SystemColors.Window : Color.FromArgb(228, 238, 252);
            Color number = Ui.HighContrast ? SystemColors.WindowText : Ui.AccentDark;

            int y = 0;
            for (int i = 0; i < _steps.Length; i++)
            {
                var circle = new Rectangle(0, y, _circle, _circle);
                using (var fill = new SolidBrush(tint))
                    g.FillEllipse(fill, circle);
                if (Ui.HighContrast)
                {
                    using (var pen = new Pen(SystemColors.WindowText))
                        g.DrawEllipse(pen, circle.X, circle.Y, circle.Width - 1, circle.Height - 1);
                }

                TextRenderer.DrawText(g, (i + 1).ToString(), _numberFont, circle, number, tint, CenterFlags);
                int h = RowHeight(i);
                TextRenderer.DrawText(g, _steps[i], Font, new Rectangle(_circle + _gap, y + TextOffset, TextWidth, h - TextOffset), Ui.BodyText, back, WrapFlags);
                y += h + _rowGap;
            }
        }
    }

    /// <summary>Keyboard shortcuts in two columns: the keys on a small key cap, then what they do.</summary>
    internal sealed class ShortcutGrid : Control
    {
        private const TextFormatFlags LineFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        private const TextFormatFlags CenterFlags = LineFlags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;

        private readonly string[] _keys;
        private readonly string[] _actions;
        private readonly int _capHeight;
        private readonly int _capPad = Ui.S(7);
        private readonly int _rowGap = Ui.S(6);
        private readonly int _columnGap = Ui.S(20);
        private readonly int[] _capWidth = new int[2];

        /// <param name="pairs">Keys and action, alternated; filled row by row, two per row.</param>
        public ShortcutGrid(int width, Font font, string[] pairs)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Font = font;
            AccessibleRole = AccessibleRole.StaticText;

            int count = pairs.Length / 2;
            _keys = new string[count];
            _actions = new string[count];
            var text = new List<string>();
            for (int i = 0; i < count; i++)
            {
                _keys[i] = pairs[2 * i];
                _actions[i] = pairs[2 * i + 1];
                text.Add(_keys[i] + ": " + _actions[i]);
                int column = i % 2;
                _capWidth[column] = Math.Max(_capWidth[column], TextRenderer.MeasureText(_keys[i], font, Size.Empty, LineFlags).Width + 2 * _capPad);
            }

            Text = string.Join("; ", text.ToArray());
            _capHeight = TextRenderer.MeasureText("Ag", font, Size.Empty, LineFlags).Height + Ui.S(6);
            int rows = (count + 1) / 2;
            Size = new Size(width, rows * _capHeight + Math.Max(0, rows - 1) * _rowGap);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color back = Parent != null ? Parent.BackColor : SystemColors.Window;
            g.Clear(back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color capBack = Ui.HighContrast ? SystemColors.Window : Ui.PanelBack;
            int columnWidth = (Width - _columnGap) / 2;

            for (int i = 0; i < _keys.Length; i++)
            {
                int column = i % 2;
                int x = column * (columnWidth + _columnGap);
                int y = (i / 2) * (_capHeight + _rowGap);
                int capWidth = TextRenderer.MeasureText(_keys[i], Font, Size.Empty, LineFlags).Width + 2 * _capPad;
                var cap = new Rectangle(x, y, capWidth, _capHeight);
                using (GraphicsPath path = Ui.RoundedRect(new Rectangle(cap.X, cap.Y, cap.Width - 1, cap.Height - 1), Ui.S(4)))
                using (var fill = new SolidBrush(capBack))
                using (var border = new Pen(Ui.Border))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(border, path);
                    // A slightly darker bottom edge, like a key.
                    using (var edge = new Pen(Ui.HighContrast ? SystemColors.WindowText : Color.FromArgb(196, 200, 207)))
                        g.DrawLine(edge, cap.X + Ui.S(3), cap.Bottom - 1, cap.Right - Ui.S(4), cap.Bottom - 1);
                }

                TextRenderer.DrawText(g, _keys[i], Font, cap, Ui.HeadingText, capBack, CenterFlags);
                int textX = x + _capWidth[column] + Ui.S(10);
                var textBounds = new Rectangle(textX, y, Math.Max(1, x + columnWidth - textX), _capHeight);
                TextRenderer.DrawText(g, _actions[i], Font, textBounds, Ui.BodyText, back, LineFlags | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }
    }
}
