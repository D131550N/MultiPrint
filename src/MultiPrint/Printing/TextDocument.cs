using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Text;
using MultiPrint.Core;

namespace MultiPrint.Printing
{
    /// <summary>
    /// A plain text file laid out on A4 (Letter in the US and Canada) in a fixed-width font, with the file name and
    /// the page number on top. Long lines wrap; a form feed starts a new page. The layout does not depend on the
    /// printer, so the page count shown in the list is the one printed.
    /// </summary>
    internal sealed class TextDocument : PrintableDocument
    {
        private const float FontSize = 10f;
        private const float LineHeight = 12.5f;
        private const float MarginX = 51f;     // 1.8 cm
        private const float MarginTop = 62f;   // room for the header
        private const float MarginBottom = 51f;
        private const float HeaderSize = 7.5f;
        private const int TabSize = 8;         // like Notepad

        private static readonly object FontSync = new object();
        private static string _fontName;
        private static float _charWidth;

        private readonly List<string[]> _pages;
        private readonly float _pageWidth;
        private readonly float _pageHeight;
        private readonly string _name;

        private TextDocument(string path, List<string[]> pages, float pageWidth, float pageHeight)
        {
            FilePath = path;
            _pages = pages;
            _pageWidth = pageWidth;
            _pageHeight = pageHeight;
            _name = Path.GetFileName(path);
        }

        public override int PageCount { get { return _pages.Count; } }

        public static TextDocument Open(string path)
        {
            string text = Read(path);

            // A4 where the metric system is used, Letter elsewhere (as the printer's default paper usually is).
            bool letter = false;
            try { letter = !RegionInfo.CurrentRegion.IsMetric; } catch (ArgumentException) { }
            float width = letter ? 612f : 595.28f;
            float height = letter ? 792f : 841.89f;

            EnsureFont();
            int columns = Math.Max(20, (int)((width - 2 * MarginX) / _charWidth));
            int rows = Math.Max(10, (int)((height - MarginTop - MarginBottom) / LineHeight));
            List<string[]> pages = Paginate(text, columns, rows);
            if (pages.Count == 0)
                throw new DocumentException("o arquivo de texto está vazio");
            return new TextDocument(path, pages, width, height);
        }

        public override PrintablePage LoadPage(int index)
        {
            return new TextPage(this, index);
        }

        public override void Dispose()
        {
        }

        // ------------------------------------------------------------------ reading and layout

        private static string Read(string path)
        {
            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(path);
            }
            catch (FileNotFoundException ex) { throw new DocumentException("arquivo não encontrado", ex); }
            catch (DirectoryNotFoundException ex) { throw new DocumentException("arquivo não encontrado", ex); }
            catch (UnauthorizedAccessException ex) { throw new DocumentException("sem permissão para ler o arquivo", ex); }
            catch (OutOfMemoryException ex) { throw new DocumentException("o arquivo de texto é grande demais", ex); }
            catch (IOException ex) { throw new DocumentException("o arquivo não pôde ser lido: " + ex.Message, ex); }

            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            try
            {
                // Without a mark: UTF-8 when it is valid UTF-8, otherwise the Windows code page (e.g. Windows-1252).
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.Default.GetString(bytes);
            }
        }

        private static List<string[]> Paginate(string text, int columns, int rows)
        {
            var pages = new List<string[]>();
            var page = new List<string>();
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var builder = new StringBuilder();

            foreach (string raw in lines)
            {
                string[] parts = raw.Split('\f');
                for (int p = 0; p < parts.Length; p++)
                {
                    if (p > 0)
                        NewPage(pages, ref page, true); // form feed

                    string line = Clean(parts[p], builder);
                    if (p > 0 && p == parts.Length - 1 && line.Length == 0)
                        continue; // "\f" at the end of a line: the page break alone
                    do
                    {
                        string piece = line;
                        if (line.Length > columns)
                        {
                            int cut = line.LastIndexOf(' ', columns);
                            if (cut < columns * 6 / 10)
                                cut = columns; // no good space: cut the word
                            piece = line.Substring(0, cut).TrimEnd(' ');
                            line = line.Substring(cut).TrimStart(' ');
                        }
                        else
                        {
                            line = string.Empty;
                        }

                        page.Add(piece);
                        if (page.Count == rows)
                            NewPage(pages, ref page, false);
                    }
                    while (line.Length > 0);
                }
            }

            // Blank lines at the end do not make a blank page.
            while (page.Count > 0 && page[page.Count - 1].Trim().Length == 0)
                page.RemoveAt(page.Count - 1);
            if (page.Count > 0)
                pages.Add(page.ToArray());
            while (pages.Count > 0 && IsBlank(pages[pages.Count - 1]))
                pages.RemoveAt(pages.Count - 1);
            return pages;
        }

        private static void NewPage(List<string[]> pages, ref List<string> page, bool keepEmpty)
        {
            if (page.Count > 0 || keepEmpty)
                pages.Add(page.ToArray());
            page = new List<string>();
        }

        private static bool IsBlank(string[] page)
        {
            foreach (string line in page)
            {
                if (line.Trim().Length > 0)
                    return false;
            }

            return true;
        }

        /// <summary>Tabs become spaces (stops every 8 columns); other control characters are dropped.</summary>
        private static string Clean(string line, StringBuilder builder)
        {
            builder.Length = 0;
            foreach (char c in line)
            {
                if (c == '\t')
                    builder.Append(' ', TabSize - builder.Length % TabSize);
                else if (c >= ' ' || c == '\u00A0')
                    builder.Append(c);
            }

            return builder.ToString().TrimEnd(' ');
        }

        /// <summary>Consolas (Windows Vista and later) or Courier New, and the width of one character in points.</summary>
        private static void EnsureFont()
        {
            lock (FontSync)
            {
                if (_fontName != null)
                    return;
                string name = "Courier New";
                using (var consolas = new Font("Consolas", FontSize, FontStyle.Regular, GraphicsUnit.Point))
                {
                    if (consolas.Name == "Consolas")
                        name = "Consolas";
                }

                float width = FontSize * 0.6f;
                try
                {
                    using (var bitmap = new Bitmap(1, 1))
                    using (Graphics g = Graphics.FromImage(bitmap))
                    using (var font = new Font(name, FontSize, FontStyle.Regular, GraphicsUnit.Point))
                    using (StringFormat format = TypographicFormat())
                    {
                        g.PageUnit = GraphicsUnit.Point;
                        width = g.MeasureString(new string('0', 100), font, new PointF(0, 0), format).Width / 100f;
                    }
                }
                catch (Exception)
                {
                    // Keep the estimate.
                }

                _charWidth = width > 1f ? width : FontSize * 0.6f;
                _fontName = name;
            }
        }

        private static StringFormat TypographicFormat()
        {
            var format = (StringFormat)StringFormat.GenericTypographic.Clone();
            format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
            format.Trimming = StringTrimming.None;
            return format;
        }

        // ------------------------------------------------------------------ drawing

        private sealed class TextPage : PrintablePage
        {
            private readonly TextDocument _doc;
            private readonly int _index;

            public TextPage(TextDocument doc, int index)
            {
                _doc = doc;
                _index = index;
                Width = doc._pageWidth;
                Height = doc._pageHeight;
            }

            public override void Draw(IntPtr hdc, Placement place, DeviceMetrics device, bool grayscale)
            {
                using (Graphics g = Graphics.FromHdc(hdc))
                {
                    g.PageUnit = GraphicsUnit.Pixel;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.SmoothingMode = SmoothingMode.HighQuality;

                    // Points of the page to device pixels, turned with the page when needed.
                    PointF topLeft, topRight, bottomLeft, bottomRight;
                    PageGeometry.Corners(place, out topLeft, out topRight, out bottomLeft, out bottomRight);
                    using (var matrix = new Matrix(new RectangleF(0, 0, Width, Height), new[] { topLeft, topRight, bottomLeft }))
                        g.Transform = matrix;

                    using (var font = new Font(_fontName, FontSize, FontStyle.Regular, GraphicsUnit.World))
                    using (var small = new Font(_fontName, HeaderSize, FontStyle.Regular, GraphicsUnit.World))
                    using (StringFormat format = TypographicFormat())
                    using (StringFormat right = TypographicFormat())
                    using (var gray = new SolidBrush(Color.FromArgb(100, 100, 100)))
                    using (var rule = new Pen(Color.FromArgb(190, 190, 190), 0.5f))
                    {
                        right.Alignment = StringAlignment.Far;
                        float headerY = MarginTop - 26f;
                        float textWidth = Width - 2 * MarginX;
                        string pageText = "Página " + (_index + 1).ToString("N0") + " de " + _doc._pages.Count.ToString("N0");
                        float pageTextWidth = g.MeasureString(pageText, small, new PointF(0, 0), format).Width;
                        g.DrawString(pageText, small, gray, new RectangleF(MarginX, headerY, textWidth, HeaderSize * 1.4f), right);
                        g.DrawString(Fit(g, _doc._name, small, format, textWidth - pageTextWidth - 18f), small, gray, MarginX, headerY, format);
                        g.DrawLine(rule, MarginX, headerY + HeaderSize * 1.6f, Width - MarginX, headerY + HeaderSize * 1.6f);

                        string[] lines = _doc._pages[_index];
                        for (int i = 0; i < lines.Length; i++)
                        {
                            if (lines[i].Length > 0)
                                g.DrawString(lines[i], font, Brushes.Black, MarginX, MarginTop + i * LineHeight, format);
                        }
                    }
                }
            }

            public override void Dispose()
            {
            }

            /// <summary>The file name, cut with "..." when it does not fit beside the page number.</summary>
            private static string Fit(Graphics g, string text, Font font, StringFormat format, float width)
            {
                if (width <= 0 || g.MeasureString(text, font, new PointF(0, 0), format).Width <= width)
                    return text;
                for (int length = text.Length - 1; length > 1; length--)
                {
                    string candidate = text.Substring(0, length) + "\u2026";
                    if (g.MeasureString(candidate, font, new PointF(0, 0), format).Width <= width)
                        return candidate;
                }

                return text.Substring(0, 1) + "\u2026";
            }
        }
    }
}
