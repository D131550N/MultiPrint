using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;

namespace MultiPrint.UI
{
    /// <summary>Small vector icons drawn at run time, so they look the same and stay sharp at any DPI on Windows 7 to 11.</summary>
    internal static class Icons
    {
        private static readonly Color Green = Color.FromArgb(46, 160, 67);
        private static readonly Color Red = Color.FromArgb(214, 57, 57);
        private static readonly Color Blue = Color.FromArgb(30, 99, 214);
        private static readonly Color Ink = Color.FromArgb(70, 78, 90);
        private static readonly Color PdfRed = Color.FromArgb(220, 38, 38);
        private static readonly Color WordBlue = Color.FromArgb(43, 87, 154);
        private static readonly Color ExcelGreen = Color.FromArgb(33, 115, 70);
        private static readonly Color PowerPointOrange = Color.FromArgb(200, 75, 30);
        private static readonly Color FolderYellow = Color.FromArgb(244, 190, 66);
        private static readonly Color FolderDark = Color.FromArgb(214, 152, 32);

        public static Icon AppIcon()
        {
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("MultiPrint.ico"))
                    return stream != null ? new Icon(stream) : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// The app icon as a bitmap of <paramref name="size"/> pixels, from the nearest frame of the .ico. Only the
        /// bitmap frames are used (up to 128 pixels): the 256-pixel frame is a PNG, which older .NET versions cannot convert.
        /// </summary>
        public static Bitmap AppImage(int size)
        {
            int[] frames = { 16, 20, 24, 32, 40, 48, 64, 128 };
            int frame = frames[frames.Length - 1];
            foreach (int candidate in frames)
            {
                if (candidate >= size)
                {
                    frame = candidate;
                    break;
                }
            }

            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("MultiPrint.ico"))
                {
                    if (stream == null)
                        return null;
                    using (var icon = new Icon(stream, frame, frame))
                    using (Bitmap source = icon.ToBitmap())
                    {
                        var bmp = new Bitmap(size, size);
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.CompositingQuality = CompositingQuality.HighQuality;
                            g.Clear(Color.Transparent);
                            g.DrawImage(source, new Rectangle(0, 0, size, size));
                        }

                        return bmp;
                    }
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        private delegate void Painter(Graphics g, float s);

        private static Bitmap Draw(int size, Painter painter)
        {
            var bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                painter(g, size / 16f);
            }

            return bmp;
        }

        private static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
        {
            var path = new GraphicsPath();
            float d = r * 2;
            if (d <= 0.01f)
            {
                path.AddRectangle(new RectangleF(x, y, w, h));
                return path;
            }

            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void Document(Graphics g, float s, float x, float y, float w, float h, bool pdfBand)
        {
            Document(g, s, x, y, w, h, pdfBand ? PdfRed : Color.Empty, !pdfBand);
        }

        /// <summary>A page with a folded corner and, optionally, a colored band (the kind of file) or text lines.</summary>
        private static void Document(Graphics g, float s, float x, float y, float w, float h, Color band, bool lines)
        {
            float fold = 3.5f * s;
            using (var path = new GraphicsPath())
            {
                path.AddLine(x, y, x + w - fold, y);
                path.AddLine(x + w - fold, y, x + w, y + fold);
                path.AddLine(x + w, y + fold, x + w, y + h);
                path.AddLine(x + w, y + h, x, y + h);
                path.CloseFigure();
                using (var fill = new SolidBrush(Color.White))
                    g.FillPath(fill, path);
                using (var pen = new Pen(Color.FromArgb(120, 128, 140), Math.Max(1f, 1f * s)))
                    g.DrawPath(pen, path);
            }

            using (var pen = new Pen(Color.FromArgb(120, 128, 140), Math.Max(1f, 0.9f * s)))
                g.DrawLines(pen, new[] { new PointF(x + w - fold, y), new PointF(x + w - fold, y + fold), new PointF(x + w, y + fold) });

            if (!band.IsEmpty)
            {
                using (var brush = new SolidBrush(band))
                    g.FillRectangle(brush, x - 1.2f * s, y + h * 0.52f, w * 0.78f, 3.6f * s);
            }
            else if (lines)
            {
                using (var pen = new Pen(Color.FromArgb(170, 176, 186), Math.Max(1f, 0.9f * s)))
                {
                    for (int i = 0; i < 3; i++)
                        g.DrawLine(pen, x + 2f * s, y + (5f + i * 2.4f) * s, x + w - 2f * s, y + (5f + i * 2.4f) * s);
                }
            }
        }

        private static void PlusBadge(Graphics g, float s, Color color)
        {
            float d = 8.2f * s;
            float x = 16 * s - d - 0.2f * s, y = 16 * s - d - 0.2f * s;
            using (var brush = new SolidBrush(color))
                g.FillEllipse(brush, x, y, d, d);
            using (var pen = new Pen(Color.White, Math.Max(1.2f, 1.6f * s)))
            {
                float cx = x + d / 2, cy = y + d / 2, r = d * 0.27f;
                g.DrawLine(pen, cx - r, cy, cx + r, cy);
                g.DrawLine(pen, cx, cy - r, cx, cy + r);
            }
        }

        public static Bitmap AddFiles(int size)
        {
            return Draw(size, (g, s) =>
            {
                Document(g, s, 2.5f * s, 0.8f * s, 9.5f * s, 12.5f * s, true);
                PlusBadge(g, s, Green);
            });
        }

        private static void Folder(Graphics g, float s, float x, float y, float w, float h)
        {
            using (var back = new SolidBrush(FolderDark))
            using (var tab = RoundRect(x, y, w * 0.45f, h * 0.35f, 1f * s))
                g.FillPath(back, tab);
            using (var backBody = new SolidBrush(FolderDark))
            using (var body = RoundRect(x, y + h * 0.18f, w, h * 0.82f, 1.2f * s))
                g.FillPath(backBody, body);
            using (var front = new SolidBrush(FolderYellow))
            using (var body = RoundRect(x, y + h * 0.32f, w, h * 0.68f, 1.2f * s))
                g.FillPath(front, body);
        }

        public static Bitmap AddFolder(int size)
        {
            return Draw(size, (g, s) =>
            {
                Folder(g, s, 0.8f * s, 2.2f * s, 12.5f * s, 10.5f * s);
                PlusBadge(g, s, Green);
            });
        }

        public static Bitmap Remove(int size)
        {
            return Draw(size, (g, s) =>
            {
                using (var brush = new SolidBrush(Red))
                    g.FillEllipse(brush, 1.5f * s, 1.5f * s, 13f * s, 13f * s);
                using (var pen = new Pen(Color.White, Math.Max(1.5f, 2f * s)))
                    g.DrawLine(pen, 4.8f * s, 8f * s, 11.2f * s, 8f * s);
            });
        }

        public static Bitmap Clear(int size)
        {
            return Draw(size, (g, s) =>
            {
                using (var pen = new Pen(Ink, Math.Max(1f, 1.3f * s)))
                using (var lid = new SolidBrush(Ink))
                {
                    g.FillRectangle(lid, 2.5f * s, 3f * s, 11f * s, 1.6f * s);
                    g.FillRectangle(lid, 6f * s, 1.5f * s, 4f * s, 1.5f * s);
                    using (var body = new GraphicsPath())
                    {
                        body.AddLines(new[]
                        {
                            new PointF(3.6f * s, 5.3f * s), new PointF(12.4f * s, 5.3f * s),
                            new PointF(11.5f * s, 14.5f * s), new PointF(4.5f * s, 14.5f * s)
                        });
                        body.CloseFigure();
                        g.DrawPath(pen, body);
                    }

                    g.DrawLine(pen, 6.5f * s, 7.3f * s, 6.8f * s, 12.5f * s);
                    g.DrawLine(pen, 9.5f * s, 7.3f * s, 9.2f * s, 12.5f * s);
                }
            });
        }

        private static Bitmap Arrow(int size, bool up)
        {
            return Draw(size, (g, s) =>
            {
                using (var brush = new SolidBrush(Blue))
                {
                    var pts = up
                        ? new[] { new PointF(8 * s, 1.5f * s), new PointF(14.2f * s, 8 * s), new PointF(10.2f * s, 8 * s), new PointF(10.2f * s, 14.5f * s), new PointF(5.8f * s, 14.5f * s), new PointF(5.8f * s, 8 * s), new PointF(1.8f * s, 8 * s) }
                        : new[] { new PointF(8 * s, 14.5f * s), new PointF(14.2f * s, 8 * s), new PointF(10.2f * s, 8 * s), new PointF(10.2f * s, 1.5f * s), new PointF(5.8f * s, 1.5f * s), new PointF(5.8f * s, 8 * s), new PointF(1.8f * s, 8 * s) };
                    g.FillPolygon(brush, pts);
                }
            });
        }

        public static Bitmap Up(int size) { return Arrow(size, true); }

        public static Bitmap Down(int size) { return Arrow(size, false); }

        public static Bitmap Sort(int size)
        {
            return Draw(size, (g, s) =>
            {
                using (var font = new Font("Segoe UI", 5.2f * s, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var brush = new SolidBrush(Ink))
                {
                    g.DrawString("A", font, brush, 0.2f * s, -0.3f * s);
                    g.DrawString("Z", font, brush, 0.2f * s, 7.6f * s);
                }

                using (var pen = new Pen(Blue, Math.Max(1f, 1.5f * s)))
                using (var brush = new SolidBrush(Blue))
                {
                    g.DrawLine(pen, 11.5f * s, 1.5f * s, 11.5f * s, 11.5f * s);
                    g.FillPolygon(brush, new[] { new PointF(8.3f * s, 10.5f * s), new PointF(14.7f * s, 10.5f * s), new PointF(11.5f * s, 14.8f * s) });
                }
            });
        }

        public static Bitmap Settings(int size)
        {
            return Draw(size, (g, s) =>
            {
                float cx = 8 * s, cy = 8 * s;
                using (var path = new GraphicsPath())
                {
                    const int teeth = 8;
                    var pts = new PointF[teeth * 4];
                    for (int i = 0; i < teeth; i++)
                    {
                        double a0 = (i * 2 * Math.PI) / teeth;
                        double step = Math.PI / teeth;
                        pts[i * 4 + 0] = Polar(cx, cy, 5.2f * s, a0 - step * 0.55);
                        pts[i * 4 + 1] = Polar(cx, cy, 7.4f * s, a0 - step * 0.35);
                        pts[i * 4 + 2] = Polar(cx, cy, 7.4f * s, a0 + step * 0.35);
                        pts[i * 4 + 3] = Polar(cx, cy, 5.2f * s, a0 + step * 0.55);
                    }

                    path.AddPolygon(pts);
                    path.AddEllipse(cx - 2.4f * s, cy - 2.4f * s, 4.8f * s, 4.8f * s);
                    path.FillMode = FillMode.Alternate;
                    using (var brush = new SolidBrush(Ink))
                        g.FillPath(brush, path);
                }
            });
        }

        private static PointF Polar(float cx, float cy, float r, double angle)
        {
            return new PointF(cx + (float)(Math.Cos(angle) * r), cy + (float)(Math.Sin(angle) * r));
        }

        public static Bitmap Info(int size)
        {
            return Draw(size, (g, s) =>
            {
                using (var brush = new SolidBrush(Blue))
                    g.FillEllipse(brush, 1.2f * s, 1.2f * s, 13.6f * s, 13.6f * s);
                using (var white = new SolidBrush(Color.White))
                {
                    g.FillEllipse(white, 7f * s, 3.6f * s, 2f * s, 2f * s);
                    g.FillRectangle(white, 7.05f * s, 6.6f * s, 1.9f * s, 5.8f * s);
                }
            });
        }

        public static Bitmap Printer(int size, Color body)
        {
            return Printer(size, body, body);
        }

        /// <summary>A printer; <paramref name="paper"/> outlines the sheets (useful when the body is white).</summary>
        public static Bitmap Printer(int size, Color body, Color paper)
        {
            return Draw(size, (g, s) =>
            {
                using (var sheet = new SolidBrush(Color.White))
                using (var outline = new Pen(paper, Math.Max(1f, 1.1f * s)))
                {
                    g.FillRectangle(sheet, 4f * s, 1f * s, 8f * s, 5f * s);
                    g.DrawRectangle(outline, 4f * s, 1f * s, 8f * s, 5f * s);
                }

                using (var brush = new SolidBrush(body))
                using (var chassis = RoundRect(0.8f * s, 5f * s, 14.4f * s, 6.8f * s, 1.4f * s))
                    g.FillPath(brush, chassis);

                using (var sheet = new SolidBrush(Color.White))
                using (var outline = new Pen(paper, Math.Max(1f, 1.1f * s)))
                {
                    g.FillRectangle(sheet, 4f * s, 9.5f * s, 8f * s, 5.5f * s);
                    g.DrawRectangle(outline, 4f * s, 9.5f * s, 8f * s, 5.5f * s);
                    g.DrawLine(outline, 5.6f * s, 12f * s, 10.4f * s, 12f * s);
                }

                using (var led = new SolidBrush(Color.FromArgb(120, 220, 120)))
                    g.FillEllipse(led, 12f * s, 6.5f * s, 1.6f * s, 1.6f * s);
            });
        }

        /// <summary>Icon for list rows: a page with a red PDF band.</summary>
        public static Bitmap PdfFile(int size)
        {
            return Draw(size, (g, s) => Document(g, s, 3f * s, 0.8f * s, 10f * s, 14.2f * s, true));
        }

        public static Bitmap WordFile(int size)
        {
            return Draw(size, (g, s) => Document(g, s, 3f * s, 0.8f * s, 10f * s, 14.2f * s, WordBlue, false));
        }

        public static Bitmap ExcelFile(int size)
        {
            return Draw(size, (g, s) => Document(g, s, 3f * s, 0.8f * s, 10f * s, 14.2f * s, ExcelGreen, false));
        }

        public static Bitmap PowerPointFile(int size)
        {
            return Draw(size, (g, s) => Document(g, s, 3f * s, 0.8f * s, 10f * s, 14.2f * s, PowerPointOrange, false));
        }

        public static Bitmap TextFile(int size)
        {
            return Draw(size, (g, s) => Document(g, s, 3f * s, 0.8f * s, 10f * s, 14.2f * s, Color.Empty, true));
        }

        /// <summary>A page with a small landscape picture: sky, sun and hills.</summary>
        public static Bitmap ImageFile(int size)
        {
            return Draw(size, (g, s) =>
            {
                float x = 3f * s, y = 0.8f * s, w = 10f * s, h = 14.2f * s;
                Document(g, s, x, y, w, h, Color.Empty, false);
                var picture = new RectangleF(x + 1.7f * s, y + 5f * s, w - 3.4f * s, 6.8f * s);
                using (var sky = new SolidBrush(Color.FromArgb(125, 185, 245)))
                    g.FillRectangle(sky, picture);
                using (var sun = new SolidBrush(Color.FromArgb(250, 196, 50)))
                    g.FillEllipse(sun, picture.Right - 3f * s, picture.Top + 0.8f * s, 2.2f * s, 2.2f * s);
                using (var hills = new SolidBrush(Color.FromArgb(46, 150, 70)))
                {
                    g.FillPolygon(hills, new[]
                    {
                        new PointF(picture.Left, picture.Bottom),
                        new PointF(picture.Left, picture.Bottom - 1.4f * s),
                        new PointF(picture.Left + picture.Width * 0.35f, picture.Top + picture.Height * 0.38f),
                        new PointF(picture.Left + picture.Width * 0.62f, picture.Bottom - picture.Height * 0.3f),
                        new PointF(picture.Left + picture.Width * 0.8f, picture.Bottom - picture.Height * 0.48f),
                        new PointF(picture.Right, picture.Bottom - picture.Height * 0.25f),
                        new PointF(picture.Right, picture.Bottom),
                    });
                }
            });
        }

        /// <summary>Three sliders: the settings of one file.</summary>
        public static Bitmap Adjust(int size)
        {
            return Draw(size, (g, s) => Sliders(g, s, Ink, Blue, Color.White));
        }

        private static void Sliders(Graphics g, float s, Color line, Color knob, Color ring)
        {
            float[] ys = { 3.5f, 8f, 12.5f };
            float[] xs = { 10.5f, 5.5f, 9.5f };
            using (var pen = new Pen(line, Math.Max(1f, 1.5f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var fill = new SolidBrush(knob))
            using (var border = new Pen(ring, Math.Max(1f, 1.1f * s)))
            {
                for (int i = 0; i < ys.Length; i++)
                {
                    float r = 2.3f * s;
                    g.DrawLine(pen, 1.5f * s, ys[i] * s, 14.5f * s, ys[i] * s);
                    g.FillEllipse(fill, xs[i] * s - r, ys[i] * s - r, 2 * r, 2 * r);
                    g.DrawEllipse(border, xs[i] * s - r, ys[i] * s - r, 2 * r, 2 * r);
                }
            }
        }

        /// <summary>Round blue badge with white sliders, for the dialog of the settings of a file.</summary>
        public static Bitmap AdjustBadge(int size)
        {
            var bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                float u = size / 48f;
                bool contrast = System.Windows.Forms.SystemInformation.HighContrast;
                Color color = contrast ? System.Drawing.SystemColors.WindowText : Blue;
                Color white = contrast ? System.Drawing.SystemColors.Window : Color.White;
                if (!contrast)
                {
                    using (var halo = new SolidBrush(Color.FromArgb(38, color)))
                        g.FillEllipse(halo, 0f, 0f, 48f * u, 48f * u);
                }

                using (var brush = new SolidBrush(color))
                    g.FillEllipse(brush, 5f * u, 5f * u, 38f * u, 38f * u);

                // The 16-unit slider glyph, 22 units wide, in the middle of the badge.
                GraphicsState state = g.Save();
                float glyph = 22f * u;
                g.TranslateTransform((size - glyph) / 2f, (size - glyph) / 2f);
                Sliders(g, glyph / 16f, white, white, color);
                g.Restore(state);
            }

            return bmp;
        }

        /// <summary>Brown of the "Doe um café" button.</summary>
        public static readonly Color Coffee = Color.FromArgb(128, 74, 34);

        /// <summary>A cup of coffee with steam, on its saucer.</summary>
        public static Bitmap CoffeeCup(int size, Color cup, Color steam)
        {
            return Draw(size, (g, s) => Cup(g, s, cup, steam, Color.Empty));
        }

        /// <summary>Round coffee badge with a white cup, for the donation dialog.</summary>
        public static Bitmap CoffeeBadge(int size)
        {
            var bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                float u = size / 48f;
                bool contrast = System.Windows.Forms.SystemInformation.HighContrast;
                Color color = contrast ? System.Drawing.SystemColors.WindowText : Coffee;
                Color white = contrast ? System.Drawing.SystemColors.Window : Color.White;
                if (!contrast)
                {
                    using (var halo = new SolidBrush(Color.FromArgb(38, color)))
                        g.FillEllipse(halo, 0f, 0f, 48f * u, 48f * u);
                }

                using (var brush = new SolidBrush(color))
                    g.FillEllipse(brush, 5f * u, 5f * u, 38f * u, 38f * u);

                GraphicsState state = g.Save();
                float glyph = 26f * u;
                g.TranslateTransform((size - glyph) / 2f + 0.6f * u, (size - glyph) / 2f - 0.4f * u);
                Cup(g, glyph / 16f, white, white, color);
                g.Restore(state);
            }

            return bmp;
        }

        /// <param name="coffee">Color of the coffee seen inside the cup; <see cref="Color.Empty"/> for none.</param>
        private static void Cup(Graphics g, float s, Color cup, Color steam, Color coffee)
        {
            using (var brush = new SolidBrush(cup))
            using (var pen = new Pen(cup, 1.5f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var steamPen = new Pen(steam, 1.25f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                // Steam: two soft waves above the cup.
                foreach (float x in new[] { 5.2f, 8.6f })
                {
                    g.DrawBezier(steamPen, x * s, 5.2f * s, (x - 2f) * s, 4f * s, (x + 2f) * s, 2.6f * s, (x - 0.2f) * s, 1f * s);
                }

                // The cup: flat rim, round bottom.
                using (var body = new GraphicsPath())
                {
                    body.AddLine(2.2f * s, 6.6f * s, 11.6f * s, 6.6f * s);
                    body.AddBezier(11.6f * s, 6.6f * s, 11.6f * s, 11.4f * s, 10.2f * s, 12.9f * s, 6.9f * s, 12.9f * s);
                    body.AddBezier(6.9f * s, 12.9f * s, 3.6f * s, 12.9f * s, 2.2f * s, 11.4f * s, 2.2f * s, 6.6f * s);
                    body.CloseFigure();
                    g.FillPath(brush, body);
                }

                if (coffee != Color.Empty)
                {
                    using (var top = new SolidBrush(coffee))
                        g.FillRectangle(top, 3.1f * s, 7.3f * s, 7.6f * s, 0.9f * s);
                }

                // Handle and saucer.
                g.DrawArc(pen, 10.1f * s, 7.4f * s, 4.1f * s, 3.6f * s, -80f, 175f);
                g.DrawLine(pen, 1.2f * s, 14.5f * s, 13.4f * s, 14.5f * s);
            }
        }

        /// <summary>Large illustration for the empty drop area: a fan of PDF pages and a "drop here" badge.</summary>
        public static Bitmap DropIllustration(int size)
        {
            var bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                float u = size / 100f;
                Sheet(g, u, 39f, 47f, -12f, false);
                Sheet(g, u, 59f, 45f, 9f, false);
                Sheet(g, u, 48f, 44f, 0f, true);

                // Blue badge with an arrow pointing down, over the corner of the front page.
                float cx = 73f * u, cy = 74f * u, r = 15f * u, ring = 2.5f * u;
                using (var white = new SolidBrush(Color.White))
                    g.FillEllipse(white, cx - r - ring, cy - r - ring, (r + ring) * 2, (r + ring) * 2);
                using (var brush = new SolidBrush(Blue))
                    g.FillEllipse(brush, cx - r, cy - r, r * 2, r * 2);
                using (var pen = new Pen(Color.White, 3.4f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    g.DrawLine(pen, cx, cy - 7.5f * u, cx, cy + 6.5f * u);
                    g.DrawLines(pen, new[] { new PointF(cx - 6f * u, cy + 0.5f * u), new PointF(cx, cy + 6.8f * u), new PointF(cx + 6f * u, cy + 0.5f * u) });
                }
            }

            return bmp;
        }

        private static void Sheet(Graphics g, float u, float cx, float cy, float angle, bool front)
        {
            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(cx * u, cy * u);
                g.RotateTransform(angle);
                float w = 44f * u, h = 58f * u, fold = 12f * u;
                float x = -w / 2, y = -h / 2;
                Color line = Color.FromArgb(150, 160, 176);
                float width = Math.Max(1f, 1.5f * u);

                using (GraphicsPath shadow = PagePath(x + 1.2f * u, y + 2.4f * u, w, h, fold))
                using (var brush = new SolidBrush(Color.FromArgb(28, 20, 40, 90)))
                    g.FillPath(brush, shadow);

                using (GraphicsPath page = PagePath(x, y, w, h, fold))
                using (var fill = new SolidBrush(front ? Color.White : Color.FromArgb(234, 240, 250)))
                using (var pen = new Pen(line, width) { LineJoin = LineJoin.Round })
                {
                    g.FillPath(fill, page);
                    g.DrawPath(pen, page);
                }

                using (var corner = new GraphicsPath())
                using (var fill = new SolidBrush(Color.FromArgb(214, 222, 234)))
                using (var pen = new Pen(line, width) { LineJoin = LineJoin.Round })
                {
                    corner.AddPolygon(new[] { new PointF(x + w - fold, y), new PointF(x + w - fold, y + fold), new PointF(x + w, y + fold) });
                    g.FillPath(fill, corner);
                    g.DrawPath(pen, corner);
                }

                if (!front)
                    return;

                var label = new RectangleF(x + 6f * u, y + 17f * u, w - 12f * u, 14f * u);
                using (GraphicsPath tag = RoundRect(label.X, label.Y, label.Width, label.Height, 2.5f * u))
                using (var red = new SolidBrush(PdfRed))
                    g.FillPath(red, tag);
                using (var text = new GraphicsPath())
                using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var white = new SolidBrush(Color.White))
                {
                    text.AddString("PDF", Ui.BaseFont.FontFamily, (int)FontStyle.Bold, 10.5f * u, label, format);
                    g.FillPath(white, text);
                }

                using (var pen = new Pen(Color.FromArgb(200, 207, 218), 2.4f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(pen, x + 7f * u, y + 39f * u, x + w - 7f * u, y + 39f * u);
                    g.DrawLine(pen, x + 7f * u, y + 45f * u, x + w - 7f * u, y + 45f * u);
                    g.DrawLine(pen, x + 7f * u, y + 51f * u, x + w - 16f * u, y + 51f * u);
                }
            }
            finally
            {
                g.Restore(state);
            }
        }

        private static GraphicsPath PagePath(float x, float y, float w, float h, float fold)
        {
            var path = new GraphicsPath();
            path.AddLines(new[] { new PointF(x, y), new PointF(x + w - fold, y), new PointF(x + w, y + fold), new PointF(x + w, y + h), new PointF(x, y + h) });
            path.CloseFigure();
            return path;
        }

        /// <summary>The shield of Windows: the action asks for the administrator rights.</summary>
        public static Bitmap Shield(int size)
        {
            var bitmap = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawIcon(SystemIcons.Shield, new Rectangle(0, 0, size, size));
            }

            return bitmap;
        }

        /// <summary>A new version: a blue circle with a white arrow pointing down.</summary>
        public static Bitmap Download(int size)
        {
            return Draw(size, (g, s) =>
            {
                bool contrast = System.Windows.Forms.SystemInformation.HighContrast;
                using (var brush = new SolidBrush(contrast ? System.Drawing.SystemColors.WindowText : Blue))
                    g.FillEllipse(brush, 0.6f * s, 0.6f * s, 14.8f * s, 14.8f * s);
                Color glyph = contrast ? System.Drawing.SystemColors.Window : Color.White;
                using (var pen = new Pen(glyph, 1.7f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    g.DrawLine(pen, 8f * s, 4f * s, 8f * s, 10.6f * s);
                    g.DrawLines(pen, new[] { new PointF(5.1f * s, 7.9f * s), new PointF(8f * s, 10.8f * s), new PointF(10.9f * s, 7.9f * s) });
                    g.DrawLine(pen, 5f * s, 12.6f * s, 11f * s, 12.6f * s);
                }
            });
        }

        /// <summary>Round blue badge with a white printer, for the print confirmation.</summary>
        public static Bitmap PrintBadge(int size)
        {
            var bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                float u = size / 48f;
                bool contrast = System.Windows.Forms.SystemInformation.HighContrast;
                Color color = contrast ? System.Drawing.SystemColors.WindowText : Blue;

                if (!contrast)
                {
                    using (var halo = new SolidBrush(Color.FromArgb(38, color)))
                        g.FillEllipse(halo, 0f, 0f, 48f * u, 48f * u);
                }

                using (var brush = new SolidBrush(color))
                    g.FillEllipse(brush, 5f * u, 5f * u, 38f * u, 38f * u);

                int glyph = (int)Math.Round(22f * u);
                Color body = contrast ? System.Drawing.SystemColors.Window : Color.White;
                using (Bitmap printer = Printer(glyph, body, color))
                    g.DrawImage(printer, (size - glyph) / 2, (size - glyph) / 2, glyph, glyph);
            }

            return bmp;
        }

        /// <summary>Color of the status badge at the end of printing.</summary>
        public static Color BadgeColor(CompletionKind kind)
        {
            switch (kind)
            {
                case CompletionKind.Success: return Color.FromArgb(16, 137, 62);
                case CompletionKind.Warning: return Color.FromArgb(226, 140, 0);
                case CompletionKind.Failed: return Color.FromArgb(209, 52, 56);
                default: return Color.FromArgb(112, 120, 132);
            }
        }

        /// <summary>
        /// Round badge for the end of printing, on a soft halo: a check (all sent), an exclamation mark (some
        /// problems), a cross (nothing printed) or a stop square (canceled).
        /// </summary>
        public static Bitmap StatusBadge(int size, CompletionKind kind)
        {
            var bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                float u = size / 48f;
                bool contrast = System.Windows.Forms.SystemInformation.HighContrast;
                Color color = contrast ? System.Drawing.SystemColors.WindowText : BadgeColor(kind);
                Color glyph = contrast ? System.Drawing.SystemColors.Window : Color.White;

                if (!contrast)
                {
                    using (var halo = new SolidBrush(Color.FromArgb(38, color)))
                        g.FillEllipse(halo, 0f, 0f, 48f * u, 48f * u);
                }

                using (var brush = new SolidBrush(color))
                    g.FillEllipse(brush, 5f * u, 5f * u, 38f * u, 38f * u);

                using (var pen = new Pen(glyph, 4.2f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                using (var fill = new SolidBrush(glyph))
                {
                    switch (kind)
                    {
                        case CompletionKind.Success:
                            g.DrawLines(pen, new[] { new PointF(15.5f * u, 24.8f * u), new PointF(21.4f * u, 30.6f * u), new PointF(32.8f * u, 18.6f * u) });
                            break;
                        case CompletionKind.Warning:
                            g.DrawLine(pen, 24f * u, 14.6f * u, 24f * u, 26.4f * u);
                            g.FillEllipse(fill, 21.3f * u, 30.6f * u, 5.4f * u, 5.4f * u);
                            break;
                        case CompletionKind.Failed:
                            g.DrawLine(pen, 17.6f * u, 17.6f * u, 30.4f * u, 30.4f * u);
                            g.DrawLine(pen, 30.4f * u, 17.6f * u, 17.6f * u, 30.4f * u);
                            break;
                        default:
                            using (GraphicsPath square = RoundRect(17.8f * u, 17.8f * u, 12.4f * u, 12.4f * u, 2.4f * u))
                                g.FillPath(fill, square);
                            break;
                    }
                }
            }

            return bmp;
        }
    }
}
