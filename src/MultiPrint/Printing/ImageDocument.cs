using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using MultiPrint.Core;

namespace MultiPrint.Printing
{
    /// <summary>
    /// A picture (JPG, PNG, BMP, GIF, TIFF, EMF, WMF) printed with GDI+. Each page of a TIFF is a page; the
    /// orientation saved by phones and cameras (EXIF) is respected; transparent areas print white.
    /// </summary>
    internal sealed class ImageDocument : PrintableDocument
    {
        private const int ExifOrientationTag = 0x0112;

        private readonly FileStream _stream;
        private readonly Image _image;
        private readonly int _pages;

        private ImageDocument(string path, FileStream stream, Image image)
        {
            FilePath = path;
            _stream = stream;
            _image = image;
            _pages = 1;
            try
            {
                foreach (Guid dimension in image.FrameDimensionsList)
                {
                    if (dimension == FrameDimension.Page.Guid)
                        _pages = Math.Max(1, image.GetFrameCount(FrameDimension.Page));
                }
            }
            catch (Exception)
            {
                _pages = 1; // animated GIFs and odd files: the first picture only
            }
        }

        public override int PageCount { get { return _pages; } }

        public static ImageDocument Open(string path)
        {
            FileStream stream = null;
            try
            {
                stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                // GDI+ reads the picture from the stream on demand: the stream stays open with the image.
                Image image = Image.FromStream(stream, false, false);
                return new ImageDocument(path, stream, image);
            }
            catch (Exception ex)
            {
                if (stream != null)
                    stream.Dispose();
                throw Describe(ex);
            }
        }

        public override PrintablePage LoadPage(int index)
        {
            try
            {
                if (_pages > 1)
                    _image.SelectActiveFrame(FrameDimension.Page, index);
                return new ImagePage(_image);
            }
            catch (Exception ex)
            {
                throw Describe(ex);
            }
        }

        public override void Dispose()
        {
            _image.Dispose();
            _stream.Dispose();
        }

        private static DocumentException Describe(Exception ex)
        {
            if (ex is DocumentException)
                return (DocumentException)ex;
            if (ex is FileNotFoundException || ex is DirectoryNotFoundException)
                return new DocumentException("arquivo não encontrado", ex);
            if (ex is UnauthorizedAccessException)
                return new DocumentException("sem permissão para ler o arquivo", ex);
            if (ex is IOException)
                return new DocumentException("o arquivo não pôde ser lido: " + ex.Message, ex);
            // GDI+ reports unknown or damaged files as ArgumentException ("Parameter is not valid") or OutOfMemoryException.
            if (ex is ArgumentException || ex is OutOfMemoryException || ex is System.Runtime.InteropServices.ExternalException)
                return new DocumentException("a imagem está danificada ou o formato não é suportado", ex);
            return new DocumentException(ex.Message, ex);
        }

        /// <summary>The current frame of the picture, with the size it has on paper.</summary>
        private sealed class ImagePage : PrintablePage
        {
            private readonly Image _image;
            private readonly int _orientation;

            public ImagePage(Image image)
            {
                _image = image;
                _orientation = ReadOrientation(image);

                float dpiX = SaneDpi(image.HorizontalResolution);
                float dpiY = SaneDpi(image.VerticalResolution);
                float width = image.Width * 72f / dpiX;
                float height = image.Height * 72f / dpiY;
                bool turned = _orientation >= 5 && _orientation <= 8; // 90° or 270°: width and height swap
                Width = turned ? height : width;
                Height = turned ? width : height;
            }

            public override void Draw(IntPtr hdc, Placement place, DeviceMetrics device, bool grayscale)
            {
                using (Graphics g = Graphics.FromHdc(hdc))
                {
                    g.PageUnit = GraphicsUnit.Pixel;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.SmoothingMode = SmoothingMode.HighQuality;

                    // Where the corners of the upright picture land (the page may be turned to fit the paper)...
                    PointF topLeft, topRight, bottomLeft, bottomRight;
                    PageGeometry.Corners(place, out topLeft, out topRight, out bottomLeft, out bottomRight);
                    // ...and where the corners of the stored picture go, after the EXIF orientation.
                    PointF[] target = Oriented(_orientation, topLeft, topRight, bottomLeft, bottomRight);

                    using (var attributes = new ImageAttributes())
                    {
                        attributes.SetWrapMode(WrapMode.TileFlipXY); // no light border from the bicubic filter
                        if (grayscale)
                            attributes.SetColorMatrix(GrayMatrix());

                        Image source = _image;
                        Bitmap flattened = null;
                        try
                        {
                            if (Image.IsAlphaPixelFormat(_image.PixelFormat) && !(_image is Metafile))
                                source = flattened = OnWhite(_image);
                            g.DrawImage(source, target, new RectangleF(0, 0, source.Width, source.Height), GraphicsUnit.Pixel, attributes);
                        }
                        finally
                        {
                            if (flattened != null)
                                flattened.Dispose();
                        }
                    }
                }
            }

            public override void Dispose()
            {
                // The image belongs to the document.
            }

            private static float SaneDpi(float dpi)
            {
                return dpi >= 10f && dpi <= 10000f ? dpi : 96f;
            }

            private static int ReadOrientation(Image image)
            {
                try
                {
                    foreach (int id in image.PropertyIdList)
                    {
                        if (id != ExifOrientationTag)
                            continue;
                        PropertyItem item = image.GetPropertyItem(ExifOrientationTag);
                        if (item.Value != null && item.Value.Length >= 2)
                        {
                            int value = BitConverter.ToUInt16(item.Value, 0); // GDI+ gives it in the machine's byte order
                            return value >= 1 && value <= 8 ? value : 1;
                        }
                    }
                }
                catch (Exception)
                {
                    // No metadata: upright.
                }

                return 1;
            }

            /// <summary>
            /// Destination of the stored picture's upper-left, upper-right and lower-left corners for each EXIF
            /// orientation (1 = upright, 3 = upside down, 6 = turned right, 8 = turned left, 2/4/5/7 = mirrored).
            /// </summary>
            private static PointF[] Oriented(int orientation, PointF tl, PointF tr, PointF bl, PointF br)
            {
                switch (orientation)
                {
                    case 2: return new[] { tr, tl, br };
                    case 3: return new[] { br, bl, tr };
                    case 4: return new[] { bl, br, tl };
                    case 5: return new[] { tl, bl, tr };
                    case 6: return new[] { tr, br, tl };
                    case 7: return new[] { br, tr, bl };
                    case 8: return new[] { bl, tl, br };
                    default: return new[] { tl, tr, bl };
                }
            }

            /// <summary>
            /// Transparent pixels over white: printer drivers cannot blend, and some print transparency as black.
            /// </summary>
            private static Bitmap OnWhite(Image image)
            {
                var bitmap = new Bitmap(image.Width, image.Height, PixelFormat.Format24bppRgb);
                bitmap.SetResolution(SaneDpi(image.HorizontalResolution), SaneDpi(image.VerticalResolution));
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.White);
                    g.DrawImage(image, new Rectangle(0, 0, image.Width, image.Height), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
                }

                return bitmap;
            }

            private static ColorMatrix GrayMatrix()
            {
                // Luminance (Rec. 601) on each channel.
                return new ColorMatrix(new[]
                {
                    new[] { 0.299f, 0.299f, 0.299f, 0f, 0f },
                    new[] { 0.587f, 0.587f, 0.587f, 0f, 0f },
                    new[] { 0.114f, 0.114f, 0.114f, 0f, 0f },
                    new[] { 0f, 0f, 0f, 1f, 0f },
                    new[] { 0f, 0f, 0f, 0f, 1f },
                });
            }
        }
    }

    /// <summary>Corners of a placed page on the device, for drawing with GDI+.</summary>
    internal static class PageGeometry
    {
        /// <summary>
        /// Where the corners of the upright page land on the device, with the turn of <see cref="Placement.Rotate"/>
        /// (0 = none, 1 = 90° clockwise, 2 = 180°, 3 = 90° counter-clockwise).
        /// </summary>
        public static void Corners(Placement place, out PointF topLeft, out PointF topRight, out PointF bottomLeft, out PointF bottomRight)
        {
            float x0 = place.X, y0 = place.Y, x1 = place.X + place.Width, y1 = place.Y + place.Height;
            switch (place.Rotate)
            {
                case 1:
                    topLeft = new PointF(x1, y0); topRight = new PointF(x1, y1); bottomLeft = new PointF(x0, y0); bottomRight = new PointF(x0, y1);
                    break;
                case 2:
                    topLeft = new PointF(x1, y1); topRight = new PointF(x0, y1); bottomLeft = new PointF(x1, y0); bottomRight = new PointF(x0, y0);
                    break;
                case 3:
                    topLeft = new PointF(x0, y1); topRight = new PointF(x0, y0); bottomLeft = new PointF(x1, y1); bottomRight = new PointF(x1, y0);
                    break;
                default:
                    topLeft = new PointF(x0, y0); topRight = new PointF(x1, y0); bottomLeft = new PointF(x0, y1); bottomRight = new PointF(x1, y1);
                    break;
            }
        }
    }
}
