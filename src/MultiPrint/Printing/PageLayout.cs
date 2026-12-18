using System;

namespace MultiPrint.Printing
{
    internal enum ScaleMode
    {
        /// <summary>Enlarge or reduce the page to fill the printable area.</summary>
        Fit = 0,
        /// <summary>Reduce pages that do not fit; print the others at 100%.</summary>
        ShrinkOversized = 1,
        /// <summary>100%, centered on the sheet (may be cut by the printer margins).</summary>
        ActualSize = 2,
        /// <summary>Enlarge or reduce the page to cover the whole printable area; what overflows is cut (photos).</summary>
        Fill = 3,
    }

    internal enum OrientationMode
    {
        /// <summary>Paper in the driver orientation, each page rotated to match the paper.</summary>
        Auto = 0,
        Portrait = 1,
        Landscape = 2,
    }

    /// <summary>Geometry of the current printer page, in device pixels (GetDeviceCaps).</summary>
    internal struct DeviceMetrics
    {
        public int DpiX;
        public int DpiY;
        public int PrintableWidth;
        public int PrintableHeight;
        public int PhysicalWidth;
        public int PhysicalHeight;
        public int OffsetX;
        public int OffsetY;

        public bool IsValid
        {
            get { return DpiX > 0 && DpiY > 0 && PrintableWidth > 0 && PrintableHeight > 0; }
        }
    }

    /// <summary>Where and how to draw one PDF page, in device pixels relative to the printable area.</summary>
    internal struct Placement
    {
        public int X;
        public int Y;
        public int Width;
        public int Height;
        /// <summary>PDFium rotation: 0 = none, 1 = 90° clockwise, 3 = 90° counter-clockwise.</summary>
        public int Rotate;
        public double Scale;
    }

    internal static class PageLayout
    {
        /// <summary>
        /// Computes the placement of a page (size in points, with /Rotate applied) on the device.
        /// With autoRotate, a landscape page on portrait paper (or the opposite) is turned 90°
        /// counter-clockwise, like the printer's own landscape mode.
        /// </summary>
        public static Placement Compute(float pageWidthPt, float pageHeightPt, DeviceMetrics device, ScaleMode scaleMode, bool autoRotate)
        {
            if (pageWidthPt <= 0 || pageHeightPt <= 0)
            {
                pageWidthPt = 612;
                pageHeightPt = 792;
            }

            double availableW = device.PrintableWidth / (double)device.DpiX; // inches
            double availableH = device.PrintableHeight / (double)device.DpiY;
            double paperW = device.PhysicalWidth > 0 ? device.PhysicalWidth / (double)device.DpiX : availableW;
            double paperH = device.PhysicalHeight > 0 ? device.PhysicalHeight / (double)device.DpiY : availableH;

            var placement = new Placement();
            bool pageLandscape = pageWidthPt > pageHeightPt * 1.01f;
            bool pagePortrait = pageHeightPt > pageWidthPt * 1.01f;
            bool paperLandscape = paperW > paperH;
            if (autoRotate && ((pageLandscape && !paperLandscape) || (pagePortrait && paperLandscape)))
                placement.Rotate = 3;

            bool rotated = placement.Rotate == 1 || placement.Rotate == 3;
            double contentW = (rotated ? pageHeightPt : pageWidthPt) / 72.0;
            double contentH = (rotated ? pageWidthPt : pageHeightPt) / 72.0;

            double fit = Math.Min(availableW / contentW, availableH / contentH);
            double scale;
            switch (scaleMode)
            {
                case ScaleMode.ActualSize: scale = 1.0; break;
                case ScaleMode.ShrinkOversized: scale = Math.Min(1.0, fit); break;
                case ScaleMode.Fill: scale = Math.Max(availableW / contentW, availableH / contentH); break;
                default: scale = fit; break;
            }

            placement.Scale = scale;
            placement.Width = Math.Max(1, (int)Math.Round(contentW * scale * device.DpiX));
            placement.Height = Math.Max(1, (int)Math.Round(contentH * scale * device.DpiY));

            bool centerOnSheet = scaleMode == ScaleMode.ActualSize || (scaleMode == ScaleMode.ShrinkOversized && fit >= 1.0);
            if (centerOnSheet && device.PhysicalWidth > 0 && device.PhysicalHeight > 0)
            {
                // Same position as on the original sheet; kept inside the printable area when it fits.
                placement.X = (device.PhysicalWidth - placement.Width) / 2 - device.OffsetX;
                placement.Y = (device.PhysicalHeight - placement.Height) / 2 - device.OffsetY;
                if (placement.Width <= device.PrintableWidth)
                    placement.X = Clamp(placement.X, 0, device.PrintableWidth - placement.Width);
                if (placement.Height <= device.PrintableHeight)
                    placement.Y = Clamp(placement.Y, 0, device.PrintableHeight - placement.Height);
            }
            else
            {
                placement.X = (device.PrintableWidth - placement.Width) / 2;
                placement.Y = (device.PrintableHeight - placement.Height) / 2;
            }

            return placement;
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
