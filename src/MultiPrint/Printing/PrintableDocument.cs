using System;
using MultiPrint.Core;
using MultiPrint.Pdf;

namespace MultiPrint.Printing
{
    /// <summary>
    /// A file opened for printing, whatever its format: a list of pages with their size in points. PDFs (and the
    /// PDFs converted from Office documents) are drawn by PDFium, images and text by GDI+.
    /// </summary>
    internal abstract class PrintableDocument : IDisposable
    {
        public abstract int PageCount { get; }

        public string FilePath { get; protected set; }

        /// <summary>Loads one page; throws <see cref="DocumentException"/> when that page cannot be read.</summary>
        public abstract PrintablePage LoadPage(int index);

        public abstract void Dispose();

        /// <summary>Opens a file of the given kind (a converted document is opened as the PDF it became).</summary>
        public static PrintableDocument Open(string path, FileKind kind, string password)
        {
            switch (kind)
            {
                case FileKind.Image:
                    return ImageDocument.Open(path);
                case FileKind.Text:
                    return TextDocument.Open(path);
                default:
                    return new PdfPrintable(PdfDocument.Open(path, password));
            }
        }
    }

    /// <summary>One page, with its size in points (1/72 inch) as it should appear on paper.</summary>
    internal abstract class PrintablePage : IDisposable
    {
        public float Width { get; protected set; }

        public float Height { get; protected set; }

        /// <summary>
        /// Draws the page on the printer DC in <paramref name="place"/> (device pixels, relative to the printable area).
        /// PDF pages are drawn by the engine itself (vector or raster), so they do not implement it.
        /// </summary>
        public abstract void Draw(IntPtr hdc, Placement place, DeviceMetrics device, bool grayscale);

        public abstract void Dispose();
    }

    internal sealed class PdfPrintable : PrintableDocument
    {
        private readonly PdfDocument _doc;

        public PdfPrintable(PdfDocument doc)
        {
            _doc = doc;
            FilePath = doc.FilePath;
        }

        public override int PageCount { get { return _doc.PageCount; } }

        public override PrintablePage LoadPage(int index)
        {
            return new PdfPrintablePage(_doc.LoadPage(index));
        }

        public override void Dispose()
        {
            _doc.Dispose();
        }
    }

    internal sealed class PdfPrintablePage : PrintablePage
    {
        public PdfPrintablePage(PdfPage page)
        {
            Page = page;
            Width = page.Width;
            Height = page.Height;
        }

        public PdfPage Page { get; private set; }

        public override void Draw(IntPtr hdc, Placement place, DeviceMetrics device, bool grayscale)
        {
            throw new NotSupportedException("PDF pages are drawn by the print engine.");
        }

        public override void Dispose()
        {
            Page.Dispose();
        }
    }
}
