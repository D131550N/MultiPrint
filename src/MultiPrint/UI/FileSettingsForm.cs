using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading;
using System.Windows.Forms;
using MultiPrint.Core;
using MultiPrint.Printing;

namespace MultiPrint.UI
{
    /// <summary>A sheet for the preview: size and unprintable margins in points, portrait.</summary>
    internal sealed class PreviewPaper
    {
        public string Name = "A4";
        public float Width = 595.3f;
        public float Height = 841.9f;
        public float Left;
        public float Top;
        public float Right;
        public float Bottom;
    }

    /// <summary>The settings of the whole print: what "Como na impressão" means, and the paper for the preview.</summary>
    internal sealed class FileSettingsDefaults
    {
        public OrientationMode Orientation;
        public ScaleMode Scale;
        public int Copies = 1;

        /// <summary>The paper a page of this size (points) is printed on.</summary>
        public Func<float, float, PreviewPaper> PaperFor;
    }

    /// <summary>
    /// Orientation, size on the sheet and copies of one file, or of the selected files, with a preview of the first
    /// page on the sheet. "Como na impressão" follows the settings panel; with several files that differ, "Manter"
    /// leaves each one as it is.
    /// </summary>
    internal sealed class FileSettingsForm : CardDialog
    {
        private const int Keep = -2;    // files with different values: each one keeps its own
        private const int Default = -1; // "Como na impressão"

        private readonly List<PrintItem> _items;
        private readonly FileSettingsDefaults _defaults;
        private readonly ComboBox _orientation;
        private readonly ComboBox _scale;
        private readonly CheckBox _ownCopies;
        private readonly NumericUpDown _copies;
        private readonly Label _orientationHint;
        private readonly Label _scaleHint;
        private readonly Label _copiesHint;
        private readonly SheetPreview _preview;
        private volatile bool _closed;

        public FileSettingsForm(List<PrintItem> items, FileSettingsDefaults defaults)
            : base(items.Count == 1 ? "Ajustes do arquivo" : "Ajustes dos arquivos", Ui.S(660))
        {
            _items = items;
            _defaults = defaults;

            string title = items.Count == 1 ? "Ajustes deste arquivo" : "Ajustes de " + items.Count.ToString("N0") + " arquivos";
            string body = (items.Count == 1 ? "Valem só para este arquivo." : "Valem só para os arquivos selecionados.") +
                          " Os outros seguem as configurações da impressão.";
            PictureBox badge;
            int y = AddHeader(Icons.AdjustBadge(BadgeSize), title, body, out badge);

            var names = new List<string>();
            for (int i = 0; i < items.Count && i < 3; i++)
                names.Add(items[i].Name);
            string list = string.Join(", ", names.ToArray()) + (items.Count > 3 ? " e mais " + (items.Count - 3).ToString("N0") : string.Empty);
            Label files = AddText(list, Font, Ui.MutedText, TextLeft, y + Ui.S(4), TextWidth);
            files.AutoEllipsis = true;
            files.Height = TextRenderer.MeasureText("Ag", Font, Size.Empty, LineFlags).Height + Ui.S(2);

            int previewWidth = Ui.S(210);
            int previewLeft = DialogWidth - Ui.S(28) - previewWidth;
            int columnWidth = previewLeft - Ui.S(24) - TextLeft;
            int top = files.Bottom + Ui.S(18);
            y = top;
            Font heading = OwnFont(new Font(Font, FontStyle.Bold));

            // --- Orientation
            AddText("Orientação", heading, Ui.HeadingText, TextLeft, y, columnWidth);
            y += Ui.S(22);
            OrientationMode? orientation = items[0].Orientation;
            bool mixedOrientation = items.Exists(item => item.Orientation != orientation);
            _orientation = NewCombo(TextLeft, y, columnWidth);
            if (mixedOrientation)
                _orientation.Items.Add(new Option("Manter como está (varia)", Keep));
            _orientation.Items.Add(new Option("Como na impressão (" + OrientationName(defaults.Orientation) + ")", Default));
            _orientation.Items.Add(new Option(OrientationName(OrientationMode.Auto), (int)OrientationMode.Auto));
            _orientation.Items.Add(new Option(OrientationName(OrientationMode.Portrait), (int)OrientationMode.Portrait));
            _orientation.Items.Add(new Option(OrientationName(OrientationMode.Landscape), (int)OrientationMode.Landscape));
            Select(_orientation, mixedOrientation ? Keep : orientation.HasValue ? (int)orientation.Value : Default);
            y = _orientation.Bottom + Ui.S(4);
            _orientationHint = HintLabel(TextLeft, y, columnWidth, new[]
            {
                OrientationHint(Keep), OrientationHint(Default), OrientationHint((int)OrientationMode.Auto),
                OrientationHint((int)OrientationMode.Portrait), OrientationHint((int)OrientationMode.Landscape),
            });
            y = _orientationHint.Bottom + Ui.S(14);

            // --- Size on the sheet
            AddText("Tamanho na folha", heading, Ui.HeadingText, TextLeft, y, columnWidth);
            y += Ui.S(22);
            ScaleMode? scale = items[0].Scale;
            bool mixedScale = items.Exists(item => item.Scale != scale);
            _scale = NewCombo(TextLeft, y, columnWidth);
            if (mixedScale)
                _scale.Items.Add(new Option("Manter como está (varia)", Keep));
            _scale.Items.Add(new Option("Como na impressão (" + ScaleName(defaults.Scale) + ")", Default));
            foreach (ScaleMode mode in new[] { ScaleMode.Fit, ScaleMode.Fill, ScaleMode.ShrinkOversized, ScaleMode.ActualSize })
                _scale.Items.Add(new Option(ScaleName(mode), (int)mode));
            Select(_scale, mixedScale ? Keep : scale.HasValue ? (int)scale.Value : Default);
            y = _scale.Bottom + Ui.S(4);
            _scaleHint = HintLabel(TextLeft, y, columnWidth, new[]
            {
                ScaleHint(Keep), ScaleHint(Default), ScaleHint((int)ScaleMode.Fit), ScaleHint((int)ScaleMode.Fill),
                ScaleHint((int)ScaleMode.ShrinkOversized), ScaleHint((int)ScaleMode.ActualSize),
            });
            y = _scaleHint.Bottom + Ui.S(14);

            // --- Copies
            AddText("Cópias", heading, Ui.HeadingText, TextLeft, y, columnWidth);
            y += Ui.S(22);
            int? copies = items[0].Copies;
            bool mixedCopies = items.Exists(item => item.Copies != copies);
            _ownCopies = new CheckBox
            {
                Text = "Quantidade própria:",
                AutoSize = true,
                ThreeState = mixedCopies,
                CheckState = mixedCopies ? CheckState.Indeterminate : copies.HasValue ? CheckState.Checked : CheckState.Unchecked,
                Location = new Point(TextLeft, y + Ui.S(2)),
                UseVisualStyleBackColor = true,
            };
            Controls.Add(_ownCopies);
            _copies = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 999,
                Value = Math.Max(1, Math.Min(999, copies ?? FirstCopies(items) ?? defaults.Copies)),
                Width = Ui.S(64),
                TextAlign = HorizontalAlignment.Right,
                Location = new Point(TextLeft + _ownCopies.GetPreferredSize(Size.Empty).Width + Ui.S(8), y),
            };
            Controls.Add(_copies);
            y = Math.Max(_copies.Bottom, _ownCopies.Bottom) + Ui.S(4);
            string printCopies = "Na impressão: " + Ui.Plural(defaults.Copies, "cópia", "cópias") + ".";
            _copiesHint = HintLabel(TextLeft, y, columnWidth, new[]
            {
                printCopies, "Os arquivos selecionados têm quantidades diferentes; marque para usar a mesma em todos.",
            });
            _copiesHint.Text = mixedCopies ? "Os arquivos selecionados têm quantidades diferentes; marque para usar a mesma em todos." : printCopies;
            y = _copiesHint.Bottom;

            // --- Preview, beside the options
            _preview = new SheetPreview
            {
                Location = new Point(previewLeft, top),
                Size = new Size(previewWidth, Math.Max(y - top, Ui.S(260))),
            };
            ToolTips.SetToolTip(_preview, "Como a primeira página de \"" + items[0].Name + "\" sai na folha.");
            Controls.Add(_preview);
            y = Math.Max(y, _preview.Bottom) + Ui.S(24);

            AddFooter(y);
            Button ok = AddFooterButton("OK", true);
            ok.DialogResult = DialogResult.OK;
            AcceptButton = ok;
            Button cancel = AddFooterButton("Cancelar", false);
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;
            AddFooterLink("Voltar ao padrão", "Seguir as configurações da impressão em orientação, tamanho e cópias", (s, e) => ResetToDefault());

            _orientation.SelectedIndexChanged += (s, e) => UpdatePreview();
            _scale.SelectedIndexChanged += (s, e) => UpdatePreview();
            _ownCopies.CheckStateChanged += (s, e) => UpdateCopies();
            UpdateCopies();
            UpdatePreview();
        }

        // ------------------------------------------------------------------ names shared with the list

        public static string OrientationName(OrientationMode mode)
        {
            switch (mode)
            {
                case OrientationMode.Portrait: return "Retrato";
                case OrientationMode.Landscape: return "Paisagem";
                default: return "Automática";
            }
        }

        public static string ScaleName(ScaleMode mode)
        {
            switch (mode)
            {
                case ScaleMode.Fill: return "Preencher a folha";
                case ScaleMode.ShrinkOversized: return "Reduzir só páginas grandes";
                case ScaleMode.ActualSize: return "Tamanho real (100%)";
                default: return "Ajustar à folha";
            }
        }

        /// <summary>The "Ajustes" column of the list: "Paisagem, preencher, 3 cópias", or "Padrão".</summary>
        public static string Describe(PrintItem item)
        {
            if (!item.HasOwnSettings)
                return "Padrão";
            var parts = new List<string>();
            if (item.Orientation.HasValue)
                parts.Add(OrientationName(item.Orientation.Value).ToLowerInvariant());
            if (item.Scale.HasValue)
            {
                switch (item.Scale.Value)
                {
                    case ScaleMode.Fill: parts.Add("preencher"); break;
                    case ScaleMode.ShrinkOversized: parts.Add("reduzir se maior"); break;
                    case ScaleMode.ActualSize: parts.Add("100%"); break;
                    default: parts.Add("ajustar"); break;
                }
            }

            if (item.Copies.HasValue)
                parts.Add(Ui.Plural(item.Copies.Value, "cópia", "cópias"));
            string text = string.Join(", ", parts.ToArray());
            return char.ToUpperInvariant(text[0]) + text.Substring(1);
        }

        // ------------------------------------------------------------------ result

        /// <summary>Gives the file the settings chosen here (fields left on "Manter" do not change).</summary>
        public void ApplyTo(PrintItem item)
        {
            int orientation = Value(_orientation);
            if (orientation != Keep)
                item.Orientation = orientation == Default ? (OrientationMode?)null : (OrientationMode)orientation;
            int scale = Value(_scale);
            if (scale != Keep)
                item.Scale = scale == Default ? (ScaleMode?)null : (ScaleMode)scale;
            if (_ownCopies.CheckState != CheckState.Indeterminate)
                item.Copies = _ownCopies.Checked ? (int?)(int)_copies.Value : null;
        }

        // ------------------------------------------------------------------ preview

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            PrintItem item = _items[0];
            if (item.Kind == FileKind.Document && item.ConvertedPath == null)
            {
                _preview.SetPage(SizeF.Empty, null, item.State == ItemState.Invalid
                    ? "Prévia indisponível: " + item.Message
                    : "A prévia aparece depois que o documento for convertido para PDF.");
                return;
            }

            _preview.SetPage(SizeF.Empty, null, "Carregando a prévia...");
            string path = item.PrintPath;
            FileKind kind = item.PrintKind;
            string password = item.Password;
            int side = Ui.S(420);
            var thread = new Thread(() => LoadPreview(path, kind, password, side)) { IsBackground = true, Name = "MultiPrint preview" };
            thread.Start();
        }

        private void LoadPreview(string path, FileKind kind, string password, int side)
        {
            Bitmap thumbnail = null;
            SizeF size = SizeF.Empty;
            string message = null;
            try
            {
                using (PrintableDocument doc = PrintableDocument.Open(path, kind, password))
                {
                    if (doc.PageCount > 0)
                    {
                        using (PrintablePage page = doc.LoadPage(0))
                        {
                            size = new SizeF(page.Width, page.Height);
                            thumbnail = PageThumbnail.Render(page, side);
                        }
                    }
                }
            }
            catch (DocumentException ex)
            {
                message = "Prévia indisponível: " + ex.Message;
            }
            catch (Exception ex)
            {
                Log.Error("Falha na prévia de " + path, ex);
                message = "Prévia indisponível.";
            }

            if (_closed)
            {
                if (thumbnail != null)
                    thumbnail.Dispose();
                return;
            }

            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (_closed || IsDisposed)
                    {
                        if (thumbnail != null)
                            thumbnail.Dispose();
                        return;
                    }

                    _preview.SetPage(size, thumbnail, message);
                    UpdatePreview();
                });
            }
            catch (InvalidOperationException)
            {
                if (thumbnail != null)
                    thumbnail.Dispose(); // the dialog closed meanwhile
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _closed = true;
            base.OnFormClosed(e);
        }

        private void UpdatePreview()
        {
            int orientation = Value(_orientation);
            int scale = Value(_scale);
            _orientationHint.Text = OrientationHint(orientation);
            _scaleHint.Text = ScaleHint(scale);

            PrintItem first = _items[0];
            OrientationMode effectiveOrientation = orientation == Keep ? first.Orientation ?? _defaults.Orientation
                : orientation == Default ? _defaults.Orientation : (OrientationMode)orientation;
            ScaleMode effectiveScale = scale == Keep ? first.Scale ?? _defaults.Scale
                : scale == Default ? _defaults.Scale : (ScaleMode)scale;

            SizeF page = _preview.PageSize.IsEmpty ? new SizeF(595.3f, 841.9f) : _preview.PageSize;
            PreviewPaper paper = null;
            try
            {
                if (_defaults.PaperFor != null)
                    paper = _defaults.PaperFor(page.Width, page.Height);
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao escolher o papel da prévia", ex);
            }

            _preview.Configure(paper ?? new PreviewPaper(), effectiveOrientation, effectiveScale);
        }

        private void UpdateCopies()
        {
            _copies.Enabled = _ownCopies.CheckState == CheckState.Checked;
            if (_ownCopies.CheckState != CheckState.Indeterminate)
                _copiesHint.Text = "Na impressão: " + Ui.Plural(_defaults.Copies, "cópia", "cópias") + ".";
        }

        private void ResetToDefault()
        {
            Select(_orientation, Default);
            Select(_scale, Default);
            _ownCopies.CheckState = CheckState.Unchecked;
        }

        private string OrientationHint(int value)
        {
            switch (value)
            {
                case Keep: return "Cada arquivo continua com a orientação que já tem.";
                case Default: return "Segue a orientação escolhida no painel da impressão.";
                case (int)OrientationMode.Portrait: return "Folha em pé. Páginas deitadas ficam menores para caber.";
                case (int)OrientationMode.Landscape: return "Folha deitada: bom para tabelas largas e fotos na horizontal.";
                default: return "Páginas e fotos deitadas giram para aproveitar a folha.";
            }
        }

        private string ScaleHint(int value)
        {
            switch (value)
            {
                case Keep: return "Cada arquivo continua com o tamanho que já tem.";
                case Default: return "Segue o tamanho escolhido no painel da impressão.";
                case (int)ScaleMode.Fill: return "Cobre a folha toda; o que passar dela é cortado.";
                case (int)ScaleMode.ShrinkOversized: return "Só páginas maiores que a folha são reduzidas.";
                case (int)ScaleMode.ActualSize: return "Sem ampliar nem reduzir; o que não couber é cortado.";
                default: return "A página inteira aparece; pode sobrar margem.";
            }
        }

        // ------------------------------------------------------------------ helpers

        private static int? FirstCopies(List<PrintItem> items)
        {
            foreach (PrintItem item in items)
            {
                if (item.Copies.HasValue)
                    return item.Copies;
            }

            return null;
        }

        private ComboBox NewCombo(int x, int y, int width)
        {
            ComboBox combo = Ui.DropDown();
            combo.Dock = DockStyle.None;
            combo.Location = new Point(x, y);
            combo.Width = width;
            Controls.Add(combo);
            return combo;
        }

        /// <summary>A muted label tall enough for the longest of its possible texts.</summary>
        private Label HintLabel(int x, int y, int width, string[] texts)
        {
            int height = 0;
            foreach (string text in texts)
                height = Math.Max(height, TextRenderer.MeasureText(text, Font, new Size(width, int.MaxValue), WrapFlags).Height);
            var label = new Label
            {
                AutoSize = false,
                UseMnemonic = false,
                ForeColor = Ui.MutedText,
                Location = new Point(x, y),
                Size = new Size(width, height + Ui.S(2)),
            };
            Controls.Add(label);
            return label;
        }

        private static void Select(ComboBox combo, int value)
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (((Option)combo.Items[i]).Value == value)
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }

            if (combo.Items.Count > 0)
                combo.SelectedIndex = 0;
        }

        private static int Value(ComboBox combo)
        {
            var option = combo.SelectedItem as Option;
            return option != null ? option.Value : Default;
        }

        private sealed class Option
        {
            public Option(string text, int value)
            {
                Text = text;
                Value = value;
            }

            public string Text { get; private set; }

            public int Value { get; private set; }

            public override string ToString()
            {
                return Text;
            }
        }
    }

    /// <summary>
    /// The first page of a file on the sheet, as it comes out of the printer (turned the way it is read): the
    /// unprintable margins dotted, and what is cut off shown faintly outside the printable area.
    /// </summary>
    internal sealed class SheetPreview : Control
    {
        private Bitmap _thumbnail;
        private SizeF _page = SizeF.Empty;
        private string _message;
        private PreviewPaper _paper = new PreviewPaper();
        private OrientationMode _orientation;
        private ScaleMode _scale;

        public SheetPreview()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Ui.PanelBack;
            AccessibleName = "Prévia da folha";
            AccessibleRole = AccessibleRole.Graphic;
        }

        /// <summary>Size in points of the page shown; empty while unknown.</summary>
        public SizeF PageSize
        {
            get { return _page; }
        }

        /// <summary>The page and its picture (owned by the preview from now on), or a message instead of the picture.</summary>
        public void SetPage(SizeF size, Bitmap thumbnail, string message)
        {
            if (_thumbnail != null && !ReferenceEquals(_thumbnail, thumbnail))
                _thumbnail.Dispose();
            _page = size;
            _thumbnail = thumbnail;
            _message = message;
            Invalidate();
        }

        public void Configure(PreviewPaper paper, OrientationMode orientation, ScaleMode scale)
        {
            _paper = paper;
            _orientation = orientation;
            _scale = scale;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            int lineHeight = TextRenderer.MeasureText("Ag", Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Height;
            int captionHeight = lineHeight * 2 + Ui.S(10);
            var area = new Rectangle(Ui.S(14), Ui.S(14), Width - Ui.S(28), Height - Ui.S(22) - captionHeight);
            if (area.Width < 20 || area.Height < 20)
                return;

            // The sheet as it is read: a landscape page in "Automática" comes out turned on the paper.
            SizeF page = _page.IsEmpty ? new SizeF(595.3f, 841.9f) : _page;
            bool pageLandscape = page.Width > page.Height * 1.01f;
            bool landscape = _orientation == OrientationMode.Landscape || (_orientation == OrientationMode.Auto && pageLandscape);
            float sheetW = landscape ? _paper.Height : _paper.Width;
            float sheetH = landscape ? _paper.Width : _paper.Height;
            float left = landscape ? _paper.Bottom : _paper.Left;
            float top = landscape ? _paper.Left : _paper.Top;
            float right = landscape ? _paper.Top : _paper.Right;
            float bottom = landscape ? _paper.Right : _paper.Bottom;

            var device = new DeviceMetrics
            {
                DpiX = 72, // one unit = one point
                DpiY = 72,
                PhysicalWidth = (int)Math.Round(sheetW),
                PhysicalHeight = (int)Math.Round(sheetH),
                OffsetX = (int)Math.Round(left),
                OffsetY = (int)Math.Round(top),
                PrintableWidth = Math.Max(1, (int)Math.Round(sheetW - left - right)),
                PrintableHeight = Math.Max(1, (int)Math.Round(sheetH - top - bottom)),
            };
            Placement place = PageLayout.Compute(page.Width, page.Height, device, _scale, false);

            float k = Math.Min(area.Width / sheetW, area.Height / sheetH);
            var sheet = new RectangleF(area.Left + (area.Width - sheetW * k) / 2f, area.Top + (area.Height - sheetH * k) / 2f, sheetW * k, sheetH * k);
            var printable = new RectangleF(sheet.Left + device.OffsetX * k, sheet.Top + device.OffsetY * k, device.PrintableWidth * k, device.PrintableHeight * k);
            var content = new RectangleF(printable.Left + place.X * k, printable.Top + place.Y * k, place.Width * k, place.Height * k);

            using (var shadow = new SolidBrush(Color.FromArgb(34, 20, 30, 50)))
                g.FillRectangle(shadow, sheet.X + Ui.S(2), sheet.Y + Ui.S(3), sheet.Width, sheet.Height);
            g.FillRectangle(Brushes.White, sheet);

            if (_thumbnail != null)
            {
                // What falls outside the printable area is cut by the printer: drawn faintly, the rest in full.
                using (var faint = new ImageAttributes())
                {
                    faint.SetColorMatrix(new ColorMatrix { Matrix33 = 0.2f });
                    g.DrawImage(_thumbnail, Rectangle.Round(content), 0, 0, _thumbnail.Width, _thumbnail.Height, GraphicsUnit.Pixel, faint);
                }

                GraphicsState state = g.Save();
                g.SetClip(printable);
                g.DrawImage(_thumbnail, content);
                using (var edge = new Pen(Color.FromArgb(60, 20, 30, 50)))
                    g.DrawRectangle(edge, content.X, content.Y, content.Width - 1, content.Height - 1);
                g.Restore(state);
            }
            else
            {
                GraphicsState state = g.Save();
                g.SetClip(printable);
                using (var brush = new SolidBrush(Color.FromArgb(232, 237, 245)))
                    g.FillRectangle(brush, content);
                g.Restore(state);
            }

            using (var border = new Pen(Ui.Border))
                g.DrawRectangle(border, sheet.X, sheet.Y, sheet.Width, sheet.Height);
            if (left + top + right + bottom > 1f)
            {
                using (var margin = new Pen(Color.FromArgb(150, 172, 205)) { DashStyle = DashStyle.Dot })
                    g.DrawRectangle(margin, printable.X, printable.Y, printable.Width, printable.Height);
            }

            // Caption: the sheet, then the size of the page on it (or why there is no picture).
            string sheetText = (string.IsNullOrEmpty(_paper.Name) ? "Folha" : _paper.Name) + " · " + (landscape ? "folha deitada" : "folha em pé");
            string detail = _message ?? SizeText(place, content, printable);
            var line1 = new Rectangle(0, area.Bottom + Ui.S(10), Width, lineHeight);
            var line2 = new Rectangle(Ui.S(6), line1.Bottom + Ui.S(2), Width - Ui.S(12), Height - line1.Bottom - Ui.S(2));
            const TextFormatFlags center = TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g, sheetText, Font, line1, Ui.BodyText, center | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, detail, Font, line2, Ui.MutedText, center | TextFormatFlags.WordBreak);
        }

        private static string SizeText(Placement place, RectangleF content, RectangleF printable)
        {
            double percent = place.Scale * 100.0;
            string text;
            if (Math.Abs(percent - 100.0) < 0.5)
                text = "Tamanho real (100%)";
            else if (percent < 100.0)
                text = "Reduzida para " + Math.Round(percent).ToString("N0") + "%";
            else
                text = "Ampliada para " + Math.Round(percent).ToString("N0") + "%";

            bool cut = content.Width > printable.Width + 1.5f || content.Height > printable.Height + 1.5f;
            return cut ? text + " · bordas cortadas" : text;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _thumbnail != null)
            {
                _thumbnail.Dispose();
                _thumbnail = null;
            }

            base.Dispose(disposing);
        }
    }
}
