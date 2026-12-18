using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using MultiPrint.Core;
using MultiPrint.Native;
using MultiPrint.Pdf;

namespace MultiPrint.Printing
{
    internal enum RenderMode
    {
        /// <summary>PDFium draws on the printer DC: sharp text and lines, small spool files.</summary>
        Vector = 0,
        /// <summary>Each page is rasterized (in bands) and sent as an image: for printers that misprint vector output.</summary>
        Raster = 1,
    }

    internal sealed class PrintJobItem
    {
        /// <summary>The file to print: the original, or the PDF a document was converted to.</summary>
        public string Path;
        public string Password;
        public string DisplayName;
        /// <summary>How <see cref="Path"/> is read (a converted document is a PDF).</summary>
        public FileKind Kind = FileKind.Pdf;
        /// <summary>Orientation of this file; null uses the request's (<see cref="PrintRequest.AutoRotate"/> and the DEVMODE).</summary>
        public OrientationMode? Orientation;
        /// <summary>Size on the sheet for this file; null uses <see cref="PrintRequest.Scale"/>.</summary>
        public ScaleMode? Scale;
        /// <summary>Copies of this file; null uses <see cref="PrintRequest.Copies"/>.</summary>
        public int? Copies;
    }

    internal sealed class PrintRequest
    {
        public string PrinterName;
        /// <summary>Driver settings already containing orientation, duplex, color, paper and tray.</summary>
        public DevMode DevMode;
        public PrinterCapabilities Capabilities;
        public List<PrintJobItem> Items = new List<PrintJobItem>();
        public PageRange Range = PageRange.All;
        public ScaleMode Scale = ScaleMode.Fit;
        public bool AutoRotate = true;
        /// <summary>Choose the paper for each page from its size.</summary>
        public bool AutoPaper;
        public bool SingleJob;
        public RenderMode Mode = RenderMode.Vector;
        public int RasterDpi = 300;
        public bool Annotations = true;
        public bool Grayscale;
        public int Copies = 1;
        public bool Collate = true;
        /// <summary>Optional: write the spool output to this file instead of the printer (used by tests).</summary>
        public string OutputFile;
    }

    internal interface IPrintObserver
    {
        void ItemStarted(int item);
        void PageProgress(int item, int done, int total);
        void ItemFinished(int item, int pagesPrinted, string error, bool canceled);
    }

    /// <summary>
    /// Prints PDFs, pictures, text files and converted documents with GDI on a dedicated STA thread (some drivers
    /// show dialogs, e.g. "Save as").
    /// </summary>
    internal sealed class PrintEngine
    {
        private const long ChunkBytes = 32L * 1024 * 1024;
        private const int ERROR_CANCELLED = 1223;

        private readonly PrintRequest _request;
        private readonly IPrintObserver _observer;
        private volatile bool _cancel;

        private IntPtr _hdc;
        private IntPtr _printer;
        private DevMode _currentDevMode;
        private DevMode _baseMode;
        /// <summary>Settings the current job started with: the base ones, or those with the copies of the file.</summary>
        private DevMode _jobMode;
        private readonly Dictionary<long, DevMode> _modes = new Dictionary<long, DevMode>();
        private DeviceMetrics _metrics;
        private bool _inDocument;
        private int _pagesInDocument;

        public PrintEngine(PrintRequest request, IPrintObserver observer)
        {
            _request = request;
            _observer = observer;
        }

        public bool CancelRequested { get { return _cancel; } }

        public void Cancel() { _cancel = true; }

        /// <summary>Number of copies the driver makes; the rest are produced by repeating pages.</summary>
        public static void SplitCopies(int copies, bool collate, PrinterCapabilities caps, out int driverCopies, out int appCopies)
        {
            copies = Math.Max(1, copies);
            bool driverCanDo = caps != null && caps.MaxCopies >= copies && (!collate || caps.CanCollate);
            driverCopies = copies > 1 && driverCanDo ? copies : 1;
            appCopies = driverCopies > 1 ? 1 : copies;
        }

        public void Run()
        {
            int driverCopies, appCopies;
            SplitCopies(_request.Copies, _request.Collate, _request.Capabilities, out driverCopies, out appCopies);
            if (_request.SingleJob && HasOwnCopies())
            {
                driverCopies = 1; // the driver copies whole jobs: MultiPrint repeats the pages of each file instead
                appCopies = 1;
            }

            DevMode baseMode = _request.DevMode.Clone();
            baseMode.Copies = (short)driverCopies;
            if (driverCopies > 1)
                baseMode.Collate = _request.Collate ? DevMode.DMCOLLATE_TRUE : DevMode.DMCOLLATE_FALSE;

            bool duplex = baseMode.Has(DevMode.DM_DUPLEX) && baseMode.Duplex != DevMode.DMDUP_SIMPLEX && baseMode.Duplex != 0;

            try
            {
                NativeMethods.OpenPrinterW(_request.PrinterName, out _printer, IntPtr.Zero);
                if (_printer != IntPtr.Zero)
                {
                    try { baseMode = PrinterService.Merge(_printer, _request.PrinterName, baseMode) ?? baseMode; }
                    catch (Exception ex) { Log.Error("DocumentProperties (merge) falhou", ex); }
                }

                _baseMode = baseMode;
                _jobMode = baseMode;
                if (!CreateDC(baseMode))
                {
                    string message = "Não foi possível abrir a impressora \"" + _request.PrinterName + "\" (erro " + Marshal.GetLastWin32Error() + ").";
                    for (int i = 0; i < _request.Items.Count; i++)
                        _observer.ItemFinished(i, 0, message, false);
                    return;
                }

                if (_request.SingleJob)
                    RunSingleJob(baseMode, duplex, appCopies);
                else
                    RunJobPerFile(baseMode, duplex, appCopies);
            }
            finally
            {
                if (_hdc != IntPtr.Zero)
                {
                    if (_inDocument)
                        NativeMethods.AbortDoc(_hdc);
                    NativeMethods.DeleteDC(_hdc);
                    _hdc = IntPtr.Zero;
                }

                if (_printer != IntPtr.Zero)
                {
                    NativeMethods.ClosePrinter(_printer);
                    _printer = IntPtr.Zero;
                }
            }
        }

        private void RunJobPerFile(DevMode baseMode, bool duplex, int appCopies)
        {
            int consecutivePrinterErrors = 0;
            for (int i = 0; i < _request.Items.Count; i++)
            {
                if (_cancel)
                {
                    _observer.ItemFinished(i, 0, null, true);
                    continue;
                }

                PrintJobItem item = _request.Items[i];
                _observer.ItemStarted(i);
                int printed = 0;
                var skipped = new List<int>();
                PrintableDocument doc = null;
                try
                {
                    doc = PrintableDocument.Open(item.Path, item.Kind, item.Password);
                    List<int> pages = _request.Range.GetPageIndexes(doc.PageCount);
                    if (pages.Count == 0)
                    {
                        _observer.ItemFinished(i, 0, doc.PageCount == 0 ? "o arquivo não tem páginas" : "nenhuma página no intervalo escolhido", false);
                        continue;
                    }

                    int fileCopies = appCopies;
                    _jobMode = baseMode;
                    if (item.Copies.HasValue)
                    {
                        int driverCopies;
                        SplitCopies(CopiesOf(item), _request.Collate, _request.Capabilities, out driverCopies, out fileCopies);
                        _jobMode = JobModeFor(driverCopies);
                    }

                    if (!ResetTo(_jobMode))
                        throw new PrinterException("a impressora recusou as configurações");
                    StartDocument(item.DisplayName);

                    int total = pages.Count * fileCopies;
                    if (_request.Collate || fileCopies == 1)
                    {
                        for (int c = 0; c < fileCopies && !_cancel; c++)
                        {
                            if (c > 0 && duplex && (_pagesInDocument % 2) == 1)
                                PrintBlankPage();
                            foreach (int index in pages)
                            {
                                if (_cancel) break;
                                if (TryPrintPage(doc, index, item, skipped))
                                    printed++;
                                _observer.PageProgress(i, printed + skipped.Count, total);
                            }
                        }
                    }
                    else
                    {
                        foreach (int index in pages)
                        {
                            for (int c = 0; c < fileCopies && !_cancel; c++)
                            {
                                if (TryPrintPage(doc, index, item, skipped))
                                    printed++;
                                _observer.PageProgress(i, printed + skipped.Count, total);
                            }

                            if (_cancel) break;
                        }
                    }

                    if (_cancel)
                    {
                        AbortDocument();
                        _observer.ItemFinished(i, 0, null, true);
                    }
                    else if (printed == 0)
                    {
                        AbortDocument();
                        _observer.ItemFinished(i, 0, DescribeSkipped(skipped), false);
                    }
                    else
                    {
                        EndDocument();
                        consecutivePrinterErrors = 0;
                        _observer.ItemFinished(i, printed, skipped.Count > 0 ? DescribeSkipped(skipped) : null, false);
                    }
                }
                catch (DocumentException ex)
                {
                    AbortDocument();
                    _observer.ItemFinished(i, 0, ex.Message, false);
                }
                catch (PrinterException ex)
                {
                    AbortDocument();
                    bool userCanceled = ex.Win32Error == ERROR_CANCELLED;
                    _observer.ItemFinished(i, 0, userCanceled ? "impressão cancelada na janela do driver" : ex.Message, userCanceled);
                    if (!userCanceled && ++consecutivePrinterErrors >= 3)
                    {
                        Log.Info("Três erros seguidos da impressora; interrompendo.");
                        for (int j = i + 1; j < _request.Items.Count; j++)
                            _observer.ItemFinished(j, 0, "não impresso: a impressora apresentou erros seguidos", false);
                        return;
                    }
                }
                catch (Exception ex)
                {
                    Log.Error("Erro ao imprimir " + item.Path, ex);
                    AbortDocument();
                    _observer.ItemFinished(i, 0, ex.Message, false);
                }
                finally
                {
                    if (doc != null)
                        doc.Dispose();
                }
            }
        }

        private void RunSingleJob(DevMode baseMode, bool duplex, int appCopies)
        {
            var printedPerItem = new int[_request.Items.Count];
            var errors = new string[_request.Items.Count];
            var finished = new bool[_request.Items.Count];
            var skippedPerItem = new List<int>[_request.Items.Count];
            for (int i = 0; i < skippedPerItem.Length; i++)
                skippedPerItem[i] = new List<int>();

            try
            {
                if (!ResetTo(baseMode))
                    throw new PrinterException("a impressora recusou as configurações");
                StartDocument(_request.Items.Count == 1
                    ? _request.Items[0].DisplayName
                    : "MultiPrint - " + _request.Items.Count + " arquivos");

                // Without copies per file, collated copies repeat the whole set of files (like a printer does).
                // With them, the copies of each file come out together: A, A, B, B, B...
                bool perFile = HasOwnCopies();
                bool collated = _request.Collate || appCopies == 1;
                int passes = perFile ? 1 : collated ? appCopies : 1;

                for (int pass = 0; pass < passes && !_cancel; pass++)
                {
                    for (int i = 0; i < _request.Items.Count && !_cancel; i++)
                    {
                        if (errors[i] != null)
                            continue;

                        PrintJobItem item = _request.Items[i];
                        _observer.ItemStarted(i);
                        PrintableDocument doc = null;
                        try
                        {
                            doc = PrintableDocument.Open(item.Path, item.Kind, item.Password);
                            List<int> pages = _request.Range.GetPageIndexes(doc.PageCount);
                            if (pages.Count == 0)
                            {
                                errors[i] = doc.PageCount == 0 ? "o arquivo não tem páginas" : "nenhuma página no intervalo escolhido";
                                continue;
                            }

                            int copies = perFile ? CopiesOf(item) : collated ? 1 : appCopies;
                            int runs = perFile && _request.Collate ? copies : 1;
                            int repeatEachPage = runs > 1 ? 1 : copies;
                            int total = pages.Count * runs * repeatEachPage;
                            int done = 0;
                            for (int run = 0; run < runs && !_cancel; run++)
                            {
                                // In duplex, every file (and every copy) starts on a new sheet.
                                if (duplex && (_pagesInDocument % 2) == 1)
                                    PrintBlankPage();

                                foreach (int index in pages)
                                {
                                    for (int r = 0; r < repeatEachPage && !_cancel; r++)
                                    {
                                        if (TryPrintPage(doc, index, item, skippedPerItem[i]))
                                            printedPerItem[i]++;
                                        done++;
                                        _observer.PageProgress(i, done, total);
                                    }

                                    if (_cancel) break;
                                }
                            }
                        }
                        catch (DocumentException ex)
                        {
                            errors[i] = ex.Message;
                        }
                        finally
                        {
                            if (doc != null)
                                doc.Dispose();
                        }
                    }
                }

                if (_cancel)
                {
                    AbortDocument();
                    for (int i = 0; i < _request.Items.Count; i++)
                    {
                        _observer.ItemFinished(i, 0, null, true);
                        finished[i] = true;
                    }

                    return;
                }

                if (_pagesInDocument == 0)
                    AbortDocument(); // nothing to print: do not send an empty job
                else
                    EndDocument();
                for (int i = 0; i < _request.Items.Count; i++)
                {
                    string message = errors[i] ?? (skippedPerItem[i].Count > 0 ? DescribeSkipped(skippedPerItem[i]) : null);
                    _observer.ItemFinished(i, printedPerItem[i], message, false);
                    finished[i] = true;
                }
            }
            catch (Exception ex)
            {
                if (!(ex is PrinterException))
                    Log.Error("Erro no trabalho único", ex);
                bool userCanceled = ex is PrinterException && ((PrinterException)ex).Win32Error == ERROR_CANCELLED;
                AbortDocument();
                for (int i = 0; i < _request.Items.Count; i++)
                {
                    if (!finished[i])
                        _observer.ItemFinished(i, 0, userCanceled ? null : (errors[i] ?? ex.Message), userCanceled);
                }
            }
        }

        // ------------------------------------------------------------------ device context

        private bool CreateDC(DevMode mode)
        {
            IntPtr dm = mode.ToHGlobal();
            try
            {
                _hdc = NativeMethods.CreateDCW("WINSPOOL", _request.PrinterName, null, dm);
            }
            finally
            {
                Marshal.FreeHGlobal(dm);
            }

            if (_hdc == IntPtr.Zero)
                return false;
            _currentDevMode = mode;
            ReadMetrics();
            return true;
        }

        private bool ResetTo(DevMode mode)
        {
            if (ReferenceEquals(mode, _currentDevMode))
                return true;

            IntPtr dm = mode.ToHGlobal();
            try
            {
                if (NativeMethods.ResetDCW(_hdc, dm) == IntPtr.Zero)
                {
                    Log.Info("ResetDC falhou (erro " + Marshal.GetLastWin32Error() + ")");
                    return false;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(dm);
            }

            _currentDevMode = mode;
            ReadMetrics();
            return true;
        }

        private void ReadMetrics()
        {
            _metrics = new DeviceMetrics
            {
                DpiX = NativeMethods.GetDeviceCaps(_hdc, NativeMethods.LOGPIXELSX),
                DpiY = NativeMethods.GetDeviceCaps(_hdc, NativeMethods.LOGPIXELSY),
                PrintableWidth = NativeMethods.GetDeviceCaps(_hdc, NativeMethods.HORZRES),
                PrintableHeight = NativeMethods.GetDeviceCaps(_hdc, NativeMethods.VERTRES),
                PhysicalWidth = NativeMethods.GetDeviceCaps(_hdc, NativeMethods.PHYSICALWIDTH),
                PhysicalHeight = NativeMethods.GetDeviceCaps(_hdc, NativeMethods.PHYSICALHEIGHT),
                OffsetX = NativeMethods.GetDeviceCaps(_hdc, NativeMethods.PHYSICALOFFSETX),
                OffsetY = NativeMethods.GetDeviceCaps(_hdc, NativeMethods.PHYSICALOFFSETY),
            };
        }

        private void StartDocument(string name)
        {
            var info = new NativeMethods.DOCINFOW
            {
                cbSize = Marshal.SizeOf(typeof(NativeMethods.DOCINFOW)),
                lpszDocName = string.IsNullOrEmpty(name) ? "MultiPrint" : name,
                lpszOutput = _request.OutputFile,
            };

            int job = NativeMethods.StartDocW(_hdc, ref info);
            if (job <= 0)
            {
                int error = Marshal.GetLastWin32Error();
                throw new PrinterException("a impressora não aceitou o trabalho (erro " + error + ")", error);
            }

            _inDocument = true;
            _pagesInDocument = 0;
        }

        private void EndDocument()
        {
            if (!_inDocument)
                return;
            _inDocument = false;
            if (NativeMethods.EndDoc(_hdc) <= 0)
            {
                int error = Marshal.GetLastWin32Error();
                throw new PrinterException("falha ao concluir o trabalho de impressão (erro " + error + ")", error);
            }
        }

        private void AbortDocument()
        {
            if (!_inDocument)
                return;
            _inDocument = false;
            NativeMethods.AbortDoc(_hdc);
        }

        private void PrintBlankPage()
        {
            if (NativeMethods.StartPage(_hdc) <= 0)
                throw new PrinterException("falha ao iniciar página (erro " + Marshal.GetLastWin32Error() + ")", Marshal.GetLastWin32Error());
            NativeMethods.EndPage(_hdc);
            _pagesInDocument++;
        }

        // ------------------------------------------------------------------ pages

        private int RenderFlags
        {
            get
            {
                int flags = Pdfium.FPDF_PRINTING | Pdfium.FPDF_NO_NATIVETEXT;
                if (_request.Annotations)
                    flags |= Pdfium.FPDF_ANNOT;
                if (_request.Grayscale)
                    flags |= Pdfium.FPDF_GRAYSCALE;
                return flags;
            }
        }

        /// <summary>Prints one page; a page that cannot be loaded is skipped (and reported) instead of failing the file.</summary>
        private bool TryPrintPage(PrintableDocument doc, int index, PrintJobItem item, List<int> skipped)
        {
            PrintablePage page;
            try
            {
                page = doc.LoadPage(index);
            }
            catch (DocumentException ex)
            {
                Log.Info(doc.FilePath + ": " + ex.Message);
                if (!skipped.Contains(index))
                    skipped.Add(index);
                return false;
            }

            using (page)
                PrintPage(page, item);
            return true;
        }

        /// <summary>Copies of a file: its own number, or the one of the whole print.</summary>
        private int CopiesOf(PrintJobItem item)
        {
            return Math.Max(1, item.Copies ?? _request.Copies);
        }

        /// <summary>Whether some file has a number of copies different from the one of the whole print.</summary>
        private bool HasOwnCopies()
        {
            foreach (PrintJobItem item in _request.Items)
            {
                if (item.Copies.HasValue && Math.Max(1, item.Copies.Value) != Math.Max(1, _request.Copies))
                    return true;
            }

            return false;
        }

        /// <summary>The base settings with the copies the driver makes of one file (job per file).</summary>
        private DevMode JobModeFor(int driverCopies)
        {
            if (driverCopies == _baseMode.Copies)
                return _baseMode;

            long key = -driverCopies;
            DevMode mode;
            if (!_modes.TryGetValue(key, out mode))
            {
                mode = _baseMode.Clone();
                mode.Copies = (short)driverCopies;
                if (driverCopies > 1)
                    mode.Collate = _request.Collate ? DevMode.DMCOLLATE_TRUE : DevMode.DMCOLLATE_FALSE;
                mode = Merged(mode, "cópias " + driverCopies);
                _modes[key] = mode;
            }

            return mode;
        }

        private DevMode Merged(DevMode mode, string what)
        {
            if (_printer == IntPtr.Zero)
                return mode;
            try
            {
                return PrinterService.Merge(_printer, _request.PrinterName, mode) ?? mode;
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao preparar as configurações (" + what + ")", ex);
                return mode;
            }
        }

        /// <summary>The orientation of a file: its own, or the one of the whole print.</summary>
        private OrientationMode OrientationOf(PrintJobItem item)
        {
            if (item.Orientation.HasValue)
                return item.Orientation.Value;
            if (_request.AutoRotate)
                return OrientationMode.Auto;
            return _baseMode.Orientation == DevMode.DMORIENT_LANDSCAPE ? OrientationMode.Landscape : OrientationMode.Portrait;
        }

        private static string DescribeSkipped(List<int> skipped)
        {
            if (skipped == null || skipped.Count == 0)
                return "nenhuma página pôde ser lida";
            var numbers = new List<string>();
            for (int i = 0; i < skipped.Count && i < 10; i++)
                numbers.Add((skipped[i] + 1).ToString());
            return (skipped.Count == 1 ? "a página " : "as páginas ") + string.Join(", ", numbers.ToArray()) +
                   (skipped.Count > 10 ? "..." : string.Empty) + (skipped.Count == 1 ? " não pôde ser lida" : " não puderam ser lidas");
        }

        private void PrintPage(PrintablePage page, PrintJobItem item)
        {
            OrientationMode orientation = OrientationOf(item);
            SelectModeFor(page, orientation);

            if (NativeMethods.StartPage(_hdc) <= 0)
            {
                int error = Marshal.GetLastWin32Error();
                throw new PrinterException("falha ao iniciar a página (erro " + error + ")", error);
            }

            _pagesInDocument++;
            DeviceMetrics device = _metrics;
            if (!device.IsValid)
            {
                ReadMetrics();
                device = _metrics;
            }

            Placement place = PageLayout.Compute(page.Width, page.Height, device, item.Scale ?? _request.Scale, orientation == OrientationMode.Auto);
            var pdf = page as PdfPrintablePage;
            if (pdf == null)
            {
                // Pictures and text: drawn by GDI+.
                int state = NativeMethods.SaveDC(_hdc);
                try
                {
                    page.Draw(_hdc, place, device, _request.Grayscale);
                }
                finally
                {
                    NativeMethods.RestoreDC(_hdc, state);
                }

                EndPrinterPage();
                return;
            }

            PdfPage pdfPage = pdf.Page;
            bool raster = _request.Mode == RenderMode.Raster;
            if (!raster && pdfPage.HasTransparency)
            {
                // PDFium flattens transparent pages into one bitmap at device resolution.
                // Above ~200 MB use our banded raster path instead, which never runs out of memory.
                long bytes = (long)place.Width * place.Height * 4;
                if (bytes > 200L * 1024 * 1024)
                    raster = true;
            }

            int saved = NativeMethods.SaveDC(_hdc);
            try
            {
                if (raster)
                    RenderRaster(pdfPage, place, device);
                else
                    pdfPage.RenderToDC(_hdc, place.X, place.Y, place.Width, place.Height, place.Rotate, RenderFlags);
            }
            finally
            {
                NativeMethods.RestoreDC(_hdc, saved);
            }

            EndPrinterPage();
        }

        private void EndPrinterPage()
        {
            if (NativeMethods.EndPage(_hdc) <= 0)
            {
                int error = Marshal.GetLastWin32Error();
                throw new PrinterException("falha ao enviar a página (erro " + error + ")", error);
            }
        }

        /// <summary>
        /// Prints the page as an image, in horizontal bands of at most 32 MB, so huge pages never run out of memory.
        /// Bands are 24-bit bottom-up DIBs: the format every printer driver has supported since Windows 3.x.
        /// </summary>
        private void RenderRaster(PdfPage page, Placement place, DeviceMetrics device)
        {
            int deviceDpi = Math.Max(device.DpiX, device.DpiY);
            int dpi = Math.Max(72, Math.Min(_request.RasterDpi, deviceDpi));
            int bitmapW = Math.Max(1, (int)Math.Round(place.Width * (double)dpi / device.DpiX));
            int bitmapH = Math.Max(1, (int)Math.Round(place.Height * (double)dpi / device.DpiY));
            int stride = (bitmapW * 3 + 3) & ~3; // DIB rows are 4-byte aligned
            int bandH = (int)Math.Max(1, Math.Min(bitmapH, ChunkBytes / stride));

            NativeMethods.SetStretchBltMode(_hdc, NativeMethods.HALFTONE);
            NativeMethods.SetBrushOrgEx(_hdc, 0, 0, IntPtr.Zero);

            IntPtr buffer = Marshal.AllocHGlobal(new IntPtr((long)stride * bandH));
            var rowA = new byte[stride];
            var rowB = new byte[stride];
            try
            {
                for (int top = 0; top < bitmapH && !_cancel; top += bandH)
                {
                    int height = Math.Min(bandH, bitmapH - top);
                    lock (Pdfium.Sync)
                    {
                        IntPtr bitmap = Pdfium.FPDFBitmap_CreateEx(bitmapW, height, Pdfium.FPDFBitmap_BGR, buffer, stride);
                        if (bitmap == IntPtr.Zero)
                            throw new OutOfMemoryException("memória insuficiente para gerar a imagem da página");
                        try
                        {
                            Pdfium.FPDFBitmap_FillRect(bitmap, 0, 0, bitmapW, height, 0xFFFFFFFF);
                            page.RenderToBitmap(bitmap, 0, -top, bitmapW, bitmapH, place.Rotate, RenderFlags);
                        }
                        finally
                        {
                            Pdfium.FPDFBitmap_Destroy(bitmap); // the buffer is ours and stays allocated
                        }
                    }

                    FlipRows(buffer, stride, height, rowA, rowB);
                    var header = new NativeMethods.BITMAPINFOHEADER
                    {
                        biSize = Marshal.SizeOf(typeof(NativeMethods.BITMAPINFOHEADER)),
                        biWidth = bitmapW,
                        biHeight = height, // positive: bottom-up
                        biPlanes = 1,
                        biBitCount = 24,
                        biCompression = NativeMethods.BI_RGB,
                        biSizeImage = stride * height,
                    };

                    int y0 = place.Y + (int)((long)top * place.Height / bitmapH);
                    int y1 = place.Y + (int)((long)(top + height) * place.Height / bitmapH);
                    if (y1 > y0 &&
                        NativeMethods.StretchDIBits(_hdc, place.X, y0, place.Width, y1 - y0, 0, 0, bitmapW, height, buffer, ref header,
                            NativeMethods.DIB_RGB_COLORS, NativeMethods.SRCCOPY) == 0)
                    {
                        Log.Info("StretchDIBits falhou (erro " + Marshal.GetLastWin32Error() + ")");
                    }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static void FlipRows(IntPtr buffer, int stride, int height, byte[] rowA, byte[] rowB)
        {
            long start = buffer.ToInt64();
            for (int i = 0, j = height - 1; i < j; i++, j--)
            {
                var a = new IntPtr(start + (long)i * stride);
                var b = new IntPtr(start + (long)j * stride);
                Marshal.Copy(a, rowA, 0, stride);
                Marshal.Copy(b, rowB, 0, stride);
                Marshal.Copy(rowB, 0, a, stride);
                Marshal.Copy(rowA, 0, b, stride);
            }
        }

        /// <summary>
        /// Paper and orientation of the next page. Automatic paper switches to the printer paper of the same size as
        /// the page (e.g. A3 pages on A3 paper in a document that also has A4 pages); pages with no matching paper
        /// use the paper chosen in the settings. A file with its own orientation gets the paper turned that way.
        /// </summary>
        private void SelectModeFor(PrintablePage page, OrientationMode orientation)
        {
            short paper = _jobMode.PaperSize;
            if (_request.AutoPaper && _request.Capabilities != null)
            {
                PaperInfo match = PrinterService.FindMatchingPaper(_request.Capabilities.Papers, page.Width, page.Height, paper);
                if (match != null)
                    paper = match.Id;
            }

            short turn = orientation == OrientationMode.Landscape ? DevMode.DMORIENT_LANDSCAPE : DevMode.DMORIENT_PORTRAIT;
            if (!ResetTo(ModeFor(paper, turn)))
                Log.Info("Não foi possível trocar o papel ou a orientação (papel " + paper + ", orientação " + turn + ")");
        }

        private DevMode ModeFor(short paper, short orientation)
        {
            DevMode job = _jobMode;
            if (paper == job.PaperSize && (orientation == job.Orientation || !job.Has(DevMode.DM_ORIENTATION) && orientation == DevMode.DMORIENT_PORTRAIT))
                return job;

            long key = ((long)job.Copies << 24) | ((long)(ushort)paper << 4) | (ushort)orientation;
            DevMode mode;
            if (!_modes.TryGetValue(key, out mode))
            {
                mode = job.Clone();
                if (paper != job.PaperSize)
                    mode.SetPaperSize(paper);
                mode.Orientation = orientation;
                mode = Merged(mode, "papel " + paper + ", orientação " + orientation);
                _modes[key] = mode;
            }

            return mode;
        }
    }

    internal sealed class PrinterException : Exception
    {
        public PrinterException(string message) : base(message) { }

        public PrinterException(string message, int win32Error) : base(message) { Win32Error = win32Error; }

        public int Win32Error { get; private set; }
    }
}
