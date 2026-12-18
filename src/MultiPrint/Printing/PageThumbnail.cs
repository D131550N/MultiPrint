using System;
using System.Drawing;
using System.Drawing.Imaging;
using MultiPrint.Pdf;

namespace MultiPrint.Printing
{
    /// <summary>A small picture of a page, for previews on the screen.</summary>
    internal static class PageThumbnail
    {
        /// <summary>The page drawn on a white bitmap whose longer side is <paramref name="maxSide"/> pixels.</summary>
        public static Bitmap Render(PrintablePage page, int maxSide)
        {
            double scale = maxSide / (double)Math.Max(1f, Math.Max(page.Width, page.Height));
            int width = Math.Max(1, (int)Math.Round(page.Width * scale));
            int height = Math.Max(1, (int)Math.Round(page.Height * scale));
            var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            try
            {
                var pdf = page as PdfPrintablePage;
                if (pdf != null)
                    RenderPdf(pdf.Page, bitmap);
                else
                    RenderWithGdi(page, bitmap, scale);
                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }

        private static void RenderPdf(PdfPage page, Bitmap bitmap)
        {
            var area = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            BitmapData data = bitmap.LockBits(area, ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);
            try
            {
                lock (Pdfium.Sync)
                {
                    // PDFium draws straight into the pixels of the bitmap (same top-down BGR layout).
                    IntPtr handle = Pdfium.FPDFBitmap_CreateEx(area.Width, area.Height, Pdfium.FPDFBitmap_BGR, data.Scan0, data.Stride);
                    if (handle == IntPtr.Zero)
                        throw new OutOfMemoryException("memória insuficiente para a prévia");
                    try
                    {
                        Pdfium.FPDFBitmap_FillRect(handle, 0, 0, area.Width, area.Height, 0xFFFFFFFF);
                        page.RenderToBitmap(handle, 0, 0, area.Width, area.Height, 0, Pdfium.FPDF_ANNOT);
                    }
                    finally
                    {
                        Pdfium.FPDFBitmap_Destroy(handle);
                    }
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }

        private static void RenderWithGdi(PrintablePage page, Bitmap bitmap, double scale)
        {
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.White);
                IntPtr hdc = g.GetHdc();
                try
                {
                    var place = new Placement { X = 0, Y = 0, Width = bitmap.Width, Height = bitmap.Height, Rotate = 0, Scale = scale };
                    page.Draw(hdc, place, new DeviceMetrics(), false);
                }
                finally
                {
                    g.ReleaseHdc(hdc);
                }
            }
        }
    }
}
