using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using MultiPrint.Core;
using MultiPrint.Native;

namespace MultiPrint.Printing
{
    internal sealed class PaperInfo
    {
        public short Id;
        public string Name;
        /// <summary>Portrait width in tenths of a millimetre.</summary>
        public int Width;
        /// <summary>Portrait height in tenths of a millimetre.</summary>
        public int Height;

        public override string ToString() { return Name; }
    }

    internal sealed class BinInfo
    {
        public short Id;
        public string Name;

        public override string ToString() { return Name; }
    }

    internal sealed class PrinterCapabilities
    {
        public List<PaperInfo> Papers = new List<PaperInfo>();
        public List<BinInfo> Bins = new List<BinInfo>();
        public bool CanDuplex;
        public bool IsColor;
        public int MaxCopies = 1;
        public bool CanCollate;
    }

    /// <summary>Printer enumeration, driver settings (DEVMODE) and capabilities through the Win32 spooler API.</summary>
    internal static class PrinterService
    {
        private const short DMBIN_AUTO = 7;
        private const short DMBIN_FORMSOURCE = 15;

        public static List<string> GetPrinters()
        {
            var result = new List<string>();
            int flags = NativeMethods.PRINTER_ENUM_LOCAL | NativeMethods.PRINTER_ENUM_CONNECTIONS;
            int needed, returned;
            NativeMethods.EnumPrintersW(flags, null, 4, IntPtr.Zero, 0, out needed, out returned);
            if (needed <= 0)
                return result;

            IntPtr buffer = Marshal.AllocHGlobal(needed);
            try
            {
                if (!NativeMethods.EnumPrintersW(flags, null, 4, buffer, needed, out needed, out returned))
                    return result;

                int size = Marshal.SizeOf(typeof(NativeMethods.PRINTER_INFO_4));
                for (int i = 0; i < returned; i++)
                {
                    var info = (NativeMethods.PRINTER_INFO_4)Marshal.PtrToStructure(new IntPtr(buffer.ToInt64() + (long)i * size), typeof(NativeMethods.PRINTER_INFO_4));
                    string name = Marshal.PtrToStringUni(info.pPrinterName);
                    if (!string.IsNullOrEmpty(name) && !result.Contains(name))
                        result.Add(name);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }

            result.Sort(StringComparer.CurrentCultureIgnoreCase);
            return result;
        }

        public static string GetDefaultPrinter()
        {
            int size = 0;
            NativeMethods.GetDefaultPrinterW(null, ref size);
            if (size <= 0)
                return null;
            var sb = new StringBuilder(size + 1);
            return NativeMethods.GetDefaultPrinterW(sb, ref size) ? sb.ToString() : null;
        }

        private static IntPtr Open(string printerName)
        {
            IntPtr handle;
            if (!NativeMethods.OpenPrinterW(printerName, out handle, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Não foi possível acessar a impressora \"" + printerName + "\"");
            return handle;
        }

        /// <summary>The driver's default settings for the printer.</summary>
        public static DevMode GetDefaultDevMode(string printerName)
        {
            IntPtr printer = Open(printerName);
            try
            {
                return GetDevMode(IntPtr.Zero, printer, printerName, null, NativeMethods.DM_OUT_BUFFER);
            }
            finally
            {
                NativeMethods.ClosePrinter(printer);
            }
        }

        /// <summary>Lets the driver validate and complete a DEVMODE (DM_IN_BUFFER | DM_OUT_BUFFER).</summary>
        public static DevMode Merge(string printerName, DevMode input)
        {
            IntPtr printer = Open(printerName);
            try
            {
                return Merge(printer, printerName, input);
            }
            finally
            {
                NativeMethods.ClosePrinter(printer);
            }
        }

        public static DevMode Merge(IntPtr printer, string printerName, DevMode input)
        {
            return GetDevMode(IntPtr.Zero, printer, printerName, input, NativeMethods.DM_IN_BUFFER | NativeMethods.DM_OUT_BUFFER);
        }

        /// <summary>Opens the printer driver's own settings dialog. Returns null when the user cancels.</summary>
        public static DevMode ShowPropertiesDialog(IntPtr owner, string printerName, DevMode input)
        {
            IntPtr printer = Open(printerName);
            try
            {
                return GetDevMode(owner, printer, printerName, input,
                    NativeMethods.DM_IN_BUFFER | NativeMethods.DM_IN_PROMPT | NativeMethods.DM_OUT_BUFFER);
            }
            finally
            {
                NativeMethods.ClosePrinter(printer);
            }
        }

        private static DevMode GetDevMode(IntPtr owner, IntPtr printer, string printerName, DevMode input, int mode)
        {
            int size = NativeMethods.DocumentPropertiesW(IntPtr.Zero, printer, printerName, IntPtr.Zero, IntPtr.Zero, 0);
            if (size <= 0)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "O driver da impressora não informou suas configurações");

            IntPtr output = Marshal.AllocHGlobal(Math.Max(size, 4096) * 2);
            IntPtr inputPtr = IntPtr.Zero;
            try
            {
                if (input != null)
                    inputPtr = input.ToHGlobal();
                int result = NativeMethods.DocumentPropertiesW(owner, printer, printerName, output, inputPtr, mode);
                if (result == NativeMethods.IDCANCEL)
                    return null;
                if (result < 0)
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "O driver da impressora recusou as configurações");

                // The returned DEVMODE occupies dmSize + dmDriverExtra bytes.
                int dmSize = (ushort)Marshal.ReadInt16(output, 68);
                int dmExtra = (ushort)Marshal.ReadInt16(output, 70);
                int total = dmSize + dmExtra;
                if (dmSize < 104 || total > Math.Max(size, 4096) * 2)
                    total = size;
                return DevMode.FromPointer(output, total);
            }
            finally
            {
                if (inputPtr != IntPtr.Zero)
                    Marshal.FreeHGlobal(inputPtr);
                Marshal.FreeHGlobal(output);
            }
        }

        public static PrinterCapabilities GetCapabilities(string printerName)
        {
            var caps = new PrinterCapabilities();
            caps.CanDuplex = Capability(printerName, NativeMethods.DC_DUPLEX) == 1;
            caps.IsColor = Capability(printerName, NativeMethods.DC_COLORDEVICE) == 1;
            caps.CanCollate = Capability(printerName, NativeMethods.DC_COLLATE) == 1;
            int copies = Capability(printerName, NativeMethods.DC_COPIES);
            caps.MaxCopies = copies > 0 ? copies : 1;

            // Papers: ids (WORD), names (64 WCHAR) and sizes (POINT, tenths of mm).
            int count = Capability(printerName, NativeMethods.DC_PAPERS);
            if (count > 0 && count < 10000)
            {
                short[] ids = ReadShorts(printerName, NativeMethods.DC_PAPERS, count);
                string[] names = ReadStrings(printerName, NativeMethods.DC_PAPERNAMES, count, 64);
                int[] sizes = ReadInts(printerName, NativeMethods.DC_PAPERSIZE, count * 2);
                for (int i = 0; i < count; i++)
                {
                    var paper = new PaperInfo { Id = ids != null ? ids[i] : (short)0 };
                    paper.Name = names != null && !string.IsNullOrEmpty(names[i]) ? names[i] : "Papel " + paper.Id;
                    if (sizes != null)
                    {
                        paper.Width = sizes[i * 2];
                        paper.Height = sizes[i * 2 + 1];
                    }

                    if (paper.Id != 0)
                        caps.Papers.Add(paper);
                }
            }

            count = Capability(printerName, NativeMethods.DC_BINS);
            if (count > 0 && count < 1000)
            {
                short[] ids = ReadShorts(printerName, NativeMethods.DC_BINS, count);
                string[] names = ReadStrings(printerName, NativeMethods.DC_BINNAMES, count, 24);
                bool autoNamed = false;
                for (int i = 0; i < count; i++)
                {
                    var bin = new BinInfo { Id = ids != null ? ids[i] : (short)0 };
                    bin.Name = names != null && !string.IsNullOrEmpty(names[i]) ? names[i] : "Bandeja " + bin.Id;

                    // Drivers name the automatic tray in the language of Windows ("Automatically Select" on an
                    // English Windows): it is the same choice everywhere, so it gets a Portuguese name.
                    if ((bin.Id == DMBIN_AUTO || bin.Id == DMBIN_FORMSOURCE) && !autoNamed)
                    {
                        bin.Name = "Seleção automática";
                        autoNamed = true;
                    }

                    if (bin.Id != 0)
                        caps.Bins.Add(bin);
                }
            }

            return caps;
        }

        private static int Capability(string printer, ushort capability)
        {
            try
            {
                return NativeMethods.DeviceCapabilitiesW(printer, null, capability, IntPtr.Zero, IntPtr.Zero);
            }
            catch (Exception)
            {
                return -1;
            }
        }

        private static IntPtr Query(string printer, ushort capability, int bytes)
        {
            IntPtr buffer = Marshal.AllocHGlobal(bytes);
            for (int i = 0; i < bytes; i++)
                Marshal.WriteByte(buffer, i, 0);
            int result = NativeMethods.DeviceCapabilitiesW(printer, null, capability, buffer, IntPtr.Zero);
            if (result <= 0)
            {
                Marshal.FreeHGlobal(buffer);
                return IntPtr.Zero;
            }

            return buffer;
        }

        private static short[] ReadShorts(string printer, ushort capability, int count)
        {
            IntPtr buffer = Query(printer, capability, count * 2 + 64);
            if (buffer == IntPtr.Zero)
                return null;
            try
            {
                var values = new short[count];
                Marshal.Copy(buffer, values, 0, count);
                return values;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static int[] ReadInts(string printer, ushort capability, int count)
        {
            IntPtr buffer = Query(printer, capability, count * 4 + 64);
            if (buffer == IntPtr.Zero)
                return null;
            try
            {
                var values = new int[count];
                Marshal.Copy(buffer, values, 0, count);
                return values;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static string[] ReadStrings(string printer, ushort capability, int count, int charsEach)
        {
            IntPtr buffer = Query(printer, capability, count * charsEach * 2 + 64);
            if (buffer == IntPtr.Zero)
                return null;
            try
            {
                var values = new string[count];
                for (int i = 0; i < count; i++)
                {
                    string s = Marshal.PtrToStringUni(new IntPtr(buffer.ToInt64() + (long)i * charsEach * 2), charsEach);
                    int zero = s.IndexOf('\0');
                    values[i] = (zero >= 0 ? s.Substring(0, zero) : s).Trim();
                }

                return values;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        /// <summary>
        /// Printer paper with the same size as a page of the given size in points (either orientation,
        /// 5 mm tolerance), or null when the printer has no such paper. Only exact sizes are used on purpose:
        /// picking a "close" size (Legal, envelopes...) would make the printer stop and ask for paper that is
        /// not loaded. preferredId wins ties (e.g. "A4" and "A4 sem margens").
        /// </summary>
        /// <summary>
        /// Size of the sheet and the margins the printer cannot print on, in points, for these settings (asked to the
        /// driver with an information context, nothing is printed). False when the driver does not answer.
        /// </summary>
        public static bool TryGetSheet(string printerName, DevMode mode, out float width, out float height,
            out float left, out float top, out float right, out float bottom)
        {
            width = height = left = top = right = bottom = 0;
            IntPtr dm = mode.ToHGlobal();
            IntPtr ic = IntPtr.Zero;
            try
            {
                ic = NativeMethods.CreateICW("WINSPOOL", printerName, null, dm);
                if (ic == IntPtr.Zero)
                    return false;
                float dpiX = NativeMethods.GetDeviceCaps(ic, NativeMethods.LOGPIXELSX);
                float dpiY = NativeMethods.GetDeviceCaps(ic, NativeMethods.LOGPIXELSY);
                if (dpiX <= 0 || dpiY <= 0)
                    return false;
                width = NativeMethods.GetDeviceCaps(ic, NativeMethods.PHYSICALWIDTH) * 72f / dpiX;
                height = NativeMethods.GetDeviceCaps(ic, NativeMethods.PHYSICALHEIGHT) * 72f / dpiY;
                left = NativeMethods.GetDeviceCaps(ic, NativeMethods.PHYSICALOFFSETX) * 72f / dpiX;
                top = NativeMethods.GetDeviceCaps(ic, NativeMethods.PHYSICALOFFSETY) * 72f / dpiY;
                right = Math.Max(0, width - left - NativeMethods.GetDeviceCaps(ic, NativeMethods.HORZRES) * 72f / dpiX);
                bottom = Math.Max(0, height - top - NativeMethods.GetDeviceCaps(ic, NativeMethods.VERTRES) * 72f / dpiY);
                return width > 0 && height > 0;
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao medir a folha de " + printerName, ex);
                return false;
            }
            finally
            {
                if (ic != IntPtr.Zero)
                    NativeMethods.DeleteDC(ic);
                Marshal.FreeHGlobal(dm);
            }
        }

        public static PaperInfo FindMatchingPaper(IList<PaperInfo> papers, float widthPt, float heightPt, short preferredId)
        {
            if (papers == null || papers.Count == 0 || widthPt <= 0 || heightPt <= 0)
                return null;

            double pageShort = Math.Min(widthPt, heightPt) * 254.0 / 72.0; // tenths of mm
            double pageLong = Math.Max(widthPt, heightPt) * 254.0 / 72.0;
            const double tolerance = 50; // 5 mm

            PaperInfo best = null;
            double bestDiff = double.MaxValue;
            foreach (PaperInfo paper in papers)
            {
                if (paper.Width <= 0 || paper.Height <= 0)
                    continue;
                double s = Math.Min(paper.Width, paper.Height);
                double l = Math.Max(paper.Width, paper.Height);
                double diff = Math.Max(Math.Abs(s - pageShort), Math.Abs(l - pageLong));
                if (diff > tolerance)
                    continue;

                bool better;
                if (best == null || diff < bestDiff - 5)
                    better = true;
                else if (diff > bestDiff + 5)
                    better = false;
                else if (paper.Id == preferredId || best.Id == preferredId)
                    better = paper.Id == preferredId;
                else
                    better = paper.Id < best.Id; // standard sizes (ids below 256) before driver-specific forms

                if (better)
                {
                    best = paper;
                    bestDiff = diff;
                }
            }

            return best;
        }
    }
}
