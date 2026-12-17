using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using MultiPrint.Core;
using MultiPrint.Pdf;
using MultiPrint.Printing;

namespace MultiPrint.SmokeTest
{
    /// <summary>
    /// Usage: MultiPrint.SmokeTest.exe pdf-folder output-folder [printer] [--spool | --no-printer]
    ///   pdf-folder: sample PDFs (tests/make-test-pdfs.py)
    ///   output-folder: rendered PNGs and print-to-file outputs are written here
    ///   printer: printer used for the print tests (default printer if omitted)
    ///   --spool: also sends one real job to the printer queue (not only to a file)
    ///   --no-printer: skips the printer tests (build machines without printers)
    ///   --com-drop file...: drops the files on MultiPrint's context-menu COM server
    /// </summary>
    internal static class Program
    {
        private static int _failures;

        private static void Check(bool condition, string what)
        {
            Console.WriteLine((condition ? "  OK    " : "  FALHA ") + what);
            if (!condition)
                _failures++;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length > 1 && args[0] == "--com-drop")
            {
                var files = new string[args.Length - 1];
                Array.Copy(args, 1, files, 0, files.Length);
                for (int i = 0; i < files.Length; i++)
                    files[i] = Path.GetFullPath(files[i]);
                return ComDropTest.Run(files);
            }

            if (args.Length < 2)
            {
                Console.WriteLine("Uso: MultiPrint.SmokeTest pasta-com-pdfs pasta-de-saida [impressora] [--spool | --no-printer]");
                return 2;
            }

            string pdfDir = Path.GetFullPath(args[0]);
            string outDir = Path.GetFullPath(args[1]);
            string printer = args.Length > 2 && !args[2].StartsWith("--") ? args[2] : null;
            bool spool = Array.IndexOf(args, "--spool") >= 0;
            bool noPrinter = Array.IndexOf(args, "--no-printer") >= 0;
            Directory.CreateDirectory(outDir);

            Console.WriteLine("CLR " + Environment.Version + ", " + (IntPtr.Size * 8) + " bits, " + Environment.OSVersion);
            try
            {
                TestPageRange();
                TestFileCollector(pdfDir);
                TestPdfium(pdfDir, outDir);
                if (noPrinter)
                {
                    Console.WriteLine("Impressão: PULADA (--no-printer)");
                }
                else
                {
                    printer = TestPrinters(printer);
                    if (printer != null)
                        TestPrinting(pdfDir, outDir, printer, spool);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("  FALHA exceção inesperada: " + ex);
                _failures++;
            }

            Console.WriteLine(_failures == 0 ? "RESULTADO: TUDO OK" : "RESULTADO: " + _failures + " FALHA(S)");
            return _failures == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------------ page ranges

        private static string Pages(string text, int count)
        {
            PageRange range;
            string error;
            if (!PageRange.TryParse(text, out range, out error))
                return "erro";
            var parts = new List<string>();
            foreach (int i in range.GetPageIndexes(count))
                parts.Add((i + 1).ToString());
            return string.Join(",", parts.ToArray()) + "|" + range.CountPages(count);
        }

        private static void TestPageRange()
        {
            Console.WriteLine("Intervalos de páginas");
            Check(Pages("", 4) == "1,2,3,4|4", "vazio = todas");
            Check(Pages("1-3, 5", 10) == "1,2,3,5|4", "1-3, 5");
            Check(Pages("8-", 10) == "8,9,10|3", "8-");
            Check(Pages("-2", 10) == "1,2|2", "-2");
            Check(Pages("5-3", 10) == "5,4,3|3", "5-3 (invertido)");
            Check(Pages("1 - 3 ; 7", 10) == "1,2,3,7|4", "espaços e ponto e vírgula");
            Check(Pages("2 4", 10) == "2,4|2", "separado por espaço");
            Check(Pages("9-12", 10) == "9,10|2", "além do fim é cortado");
            Check(Pages("1\u20133", 10) == "1,2,3|3", "travessão");
            Check(Pages("abc", 10) == "erro", "texto inválido");
            Check(Pages("0", 10) == "erro", "página zero");
            Check(Pages("1-2-3", 10) == "erro", "dois traços");
        }

        // ------------------------------------------------------------------ files

        private static void TestFileCollector(string pdfDir)
        {
            Console.WriteLine("Coleta de arquivos");
            FileCollector.Result flat = FileCollector.Collect(new[] { pdfDir }, false, true, () => false);
            FileCollector.Result deep = FileCollector.Collect(new[] { pdfDir }, true, true, () => false);
            Check(flat.Files.Count == 9, "pasta sem subpastas: 9 PDFs (achou " + flat.Files.Count + ")");
            Check(deep.Files.Count == 10, "pasta com subpastas: 10 PDFs (achou " + deep.Files.Count + ")");
            Check(Path.GetFileName(deep.Files[0]).StartsWith("01"), "ordem natural começa por 01");

            string single = Path.Combine(pdfDir, "01 - A4 retrato.pdf");
            FileCollector.Result mixed = FileCollector.Collect(new[] { single, Path.Combine(pdfDir, "leia-me.txt"), single }, true, true, () => false);
            Check(mixed.Files.Count == 1 && mixed.Ignored == 1, "arquivo repetido e não-PDF (arquivos=" + mixed.Files.Count + ", ignorados=" + mixed.Ignored + ")");
        }

        // ------------------------------------------------------------------ PDFium

        private static void TestPdfium(string pdfDir, string outDir)
        {
            Console.WriteLine("Leitura de PDF (PDFium)");
            Pdfium.EnsureInitialized();
            Check(Pdfium.LoadedFrom != null, "pdfium carregado de " + Pdfium.LoadedFrom);

            var expected = new Dictionary<string, int>
            {
                { "01 - A4 retrato.pdf", 3 },
                { "02 - A4 paisagem.pdf", 2 },
                { "03 - A3.pdf", 1 },
                { "04 - tamanhos misturados.pdf", 4 },
                { "05 - transparencia.pdf", 1 },
                { "07 - 300 paginas.pdf", 300 },
                { "08 - Relatório de inspeção ção.pdf", 1 },
            };
            foreach (KeyValuePair<string, int> pair in expected)
            {
                using (PdfDocument doc = PdfDocument.Open(Path.Combine(pdfDir, pair.Key), null))
                    Check(doc.PageCount == pair.Value, pair.Key + ": " + doc.PageCount + " páginas");
            }

            string locked = Path.Combine(pdfDir, "06 - com senha.pdf");
            try
            {
                using (PdfDocument.Open(locked, null)) { }
                Check(false, "PDF com senha deveria pedir senha");
            }
            catch (PdfException ex)
            {
                Check(ex.IsPasswordError, "PDF com senha detectado: " + ex.Message);
            }

            try
            {
                using (PdfDocument.Open(locked, "errada")) { }
                Check(false, "senha errada deveria falhar");
            }
            catch (PdfException ex)
            {
                Check(ex.IsPasswordError, "senha errada recusada");
            }

            using (PdfDocument doc = PdfDocument.Open(locked, "1234"))
                Check(doc.PageCount == 1, "PDF aberto com a senha correta");

            try
            {
                using (PdfDocument.Open(Path.Combine(pdfDir, "09 - corrompido.pdf"), null)) { }
                Check(false, "PDF corrompido deveria falhar");
            }
            catch (PdfException ex)
            {
                Check(!ex.IsPasswordError, "PDF corrompido detectado: " + ex.Message);
            }

            using (PdfDocument doc = PdfDocument.Open(Path.Combine(pdfDir, "04 - tamanhos misturados.pdf"), null))
            {
                float w, h;
                Check(doc.TryGetPageSize(2, out w, out h) && Math.Abs(w - 595.3f) < 1 && Math.Abs(h - 419.5f) < 1,
                    "tamanho da página 3 (A5 paisagem): " + w + " x " + h + " pt");
                RenderPng(doc, 0, Path.Combine(outDir, "render-misto-p1.png"));
            }

            using (PdfDocument doc = PdfDocument.Open(Path.Combine(pdfDir, "05 - transparencia.pdf"), null))
            using (PdfPage page = doc.LoadPage(0))
                Check(page.HasTransparency, "transparência detectada");
        }

        private static void RenderPng(PdfDocument doc, int index, string path)
        {
            using (PdfPage page = doc.LoadPage(index))
            {
                int w = (int)(page.Width * 72 / 72), h = (int)(page.Height * 72 / 72);
                using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                {
                    BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                    try
                    {
                        IntPtr pdfBitmap = Pdfium.FPDFBitmap_CreateEx(w, h, Pdfium.FPDFBitmap_BGRA, data.Scan0, data.Stride);
                        Pdfium.FPDFBitmap_FillRect(pdfBitmap, 0, 0, w, h, 0xFFFFFFFF);
                        page.RenderToBitmap(pdfBitmap, 0, 0, w, h, 0, Pdfium.FPDF_ANNOT);
                        Pdfium.FPDFBitmap_Destroy(pdfBitmap);
                    }
                    finally
                    {
                        bmp.UnlockBits(data);
                    }

                    bmp.Save(path, ImageFormat.Png);
                }
            }

            Check(File.Exists(path), "página desenhada em " + Path.GetFileName(path));
        }

        // ------------------------------------------------------------------ printers

        private static string TestPrinters(string printer)
        {
            Console.WriteLine("Impressoras");
            List<string> printers = PrinterService.GetPrinters();
            Console.WriteLine("        instaladas: " + string.Join(" | ", printers.ToArray()));
            string def = PrinterService.GetDefaultPrinter();
            Console.WriteLine("        padrão: " + def);
            if (printer == null)
                printer = def;
            if (printer == null || !printers.Contains(printer))
            {
                Check(false, "impressora \"" + printer + "\" não encontrada");
                return null;
            }

            PrinterCapabilities caps = PrinterService.GetCapabilities(printer);
            Check(caps.Papers.Count > 0, printer + ": " + caps.Papers.Count + " papéis, " + caps.Bins.Count + " bandejas, duplex=" + caps.CanDuplex +
                                         ", cor=" + caps.IsColor + ", cópias até " + caps.MaxCopies + ", agrupa=" + caps.CanCollate);
            foreach (PaperInfo paper in caps.Papers)
            {
                if (paper.Id == 9 || paper.Id == 1 || paper.Id == 8)
                    Console.WriteLine("        papel " + paper.Id + " " + paper.Name + " " + paper.Width + "x" + paper.Height);
            }

            DevMode mode = PrinterService.GetDefaultDevMode(printer);
            Check(mode != null && mode.TotalSize > 0, "DEVMODE padrão (" + (mode != null ? mode.TotalSize : 0) + " bytes, papel " + (mode != null ? mode.PaperSize : 0) + ")");
            if (mode != null)
            {
                DevMode copy = DevMode.FromBase64(mode.ToBase64());
                Check(copy != null && copy.IsCompatibleWith(mode), "DEVMODE salvo/restaurado");
                mode.Orientation = DevMode.DMORIENT_LANDSCAPE;
                DevMode merged = PrinterService.Merge(printer, mode);
                Check(merged != null && merged.Orientation == DevMode.DMORIENT_LANDSCAPE, "driver aceitou orientação paisagem");

                // Wine's PostScript driver keeps the last merged DEVMODE as the default: put portrait back.
                mode.Orientation = DevMode.DMORIENT_PORTRAIT;
                PrinterService.Merge(printer, mode);
            }

            PaperInfo a4 = PrinterService.FindMatchingPaper(caps.Papers, 595f, 842f, 0);
            PaperInfo a3 = PrinterService.FindMatchingPaper(caps.Papers, 842f, 1191f, 0);
            PaperInfo letter = PrinterService.FindMatchingPaper(caps.Papers, 792f, 612f, 0);
            PaperInfo odd = PrinterService.FindMatchingPaper(caps.Papers, 500f, 500f, 0);
            Console.WriteLine("        papel automático para A4: " + (a4 != null ? a4.Name : "-") + "; A3: " + (a3 != null ? a3.Name : "nenhum (usa o padrão)"));
            Check(a4 != null && a4.Id == 9, "papel A4 para página A4");
            Check(letter != null && letter.Id == 1, "papel Carta para página Carta deitada");
            Check(odd == null, "página de tamanho incomum usa o papel padrão");
            return printer;
        }

        // ------------------------------------------------------------------ printing

        private sealed class ConsoleObserver : IPrintObserver
        {
            public readonly List<string> Errors = new List<string>();
            public int Pages;
            public int Finished;

            public void ItemStarted(int item) { }

            public void PageProgress(int item, int done, int total) { }

            public void ItemFinished(int item, int pagesPrinted, string error, bool canceled)
            {
                Pages += pagesPrinted;
                Finished++;
                if (error != null)
                    Errors.Add(item + ": " + error);
            }
        }

        private static PrintRequest NewRequest(string printer, string pdfDir, params string[] files)
        {
            var request = new PrintRequest
            {
                PrinterName = printer,
                DevMode = PrinterService.GetDefaultDevMode(printer),
                Capabilities = PrinterService.GetCapabilities(printer),
            };
            request.DevMode.Orientation = DevMode.DMORIENT_PORTRAIT; // as the main window does ("Automática" = portrait + auto-rotate)
            foreach (string file in files)
                request.Items.Add(new PrintJobItem { Path = Path.Combine(pdfDir, file), DisplayName = file });
            return request;
        }

        private static void RunPrint(string name, PrintRequest request, int expectedPages, string outFile)
        {
            RunPrint(name, request, expectedPages, 0, outFile);
        }

        private static void RunPrint(string name, PrintRequest request, int expectedPages, int expectedErrors, string outFile)
        {
            var observer = new ConsoleObserver();
            request.OutputFile = outFile;
            if (outFile != null && File.Exists(outFile))
                File.Delete(outFile);
            DateTime start = DateTime.Now;
            new PrintEngine(request, observer).Run();
            double seconds = (DateTime.Now - start).TotalSeconds;
            long size = outFile != null && File.Exists(outFile) ? new FileInfo(outFile).Length : -1;
            Check(observer.Pages == expectedPages && observer.Errors.Count == expectedErrors && (outFile == null || size > 0),
                name + ": " + observer.Pages + " páginas em " + seconds.ToString("0.0") + " s" + (outFile != null ? ", arquivo " + size + " bytes" : string.Empty) +
                (observer.Errors.Count > 0 ? " erros: " + string.Join("; ", observer.Errors.ToArray()) : string.Empty));
        }

        [System.Runtime.InteropServices.DllImport("gdi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern bool TextOutW(IntPtr hdc, int x, int y, string text, int length);

        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern bool PatBlt(IntPtr hdc, int x, int y, int w, int h, int rop);

        /// <summary>Plain GDI page (black bar and text at the top left), to tell driver quirks from MultiPrint bugs.</summary>
        private static void GdiReferencePage(string printer, string outFile)
        {
            DevMode mode = PrinterService.GetDefaultDevMode(printer);
            IntPtr dm = mode.ToHGlobal();
            IntPtr hdc = MultiPrint.Native.NativeMethods.CreateDCW("WINSPOOL", printer, null, dm);
            System.Runtime.InteropServices.Marshal.FreeHGlobal(dm);
            int dpi = MultiPrint.Native.NativeMethods.GetDeviceCaps(hdc, MultiPrint.Native.NativeMethods.LOGPIXELSX);
            var info = new MultiPrint.Native.NativeMethods.DOCINFOW
            {
                cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MultiPrint.Native.NativeMethods.DOCINFOW)),
                lpszDocName = "GDI",
                lpszOutput = outFile,
            };
            MultiPrint.Native.NativeMethods.StartDocW(hdc, ref info);
            MultiPrint.Native.NativeMethods.StartPage(hdc);
            PatBlt(hdc, dpi / 2, dpi / 2, dpi * 3, dpi / 2, 0x00000042); // BLACKNESS
            TextOutW(hdc, dpi / 2, dpi * 5 / 4, "TOPO ESQUERDO", 13);
            MultiPrint.Native.NativeMethods.EndPage(hdc);
            MultiPrint.Native.NativeMethods.EndDoc(hdc);
            MultiPrint.Native.NativeMethods.DeleteDC(hdc);
            Check(File.Exists(outFile), "página de referência GDI (" + dpi + " dpi)");
        }

        private static void TestPrinting(string pdfDir, string outDir, string printer, bool spool)
        {
            Console.WriteLine("Impressão (" + printer + ")");
            GdiReferencePage(printer, Path.Combine(outDir, "t0-gdi.ps"));

            // 1. Vector, one job, automatic paper and rotation, mixed sizes.
            PrintRequest r = NewRequest(printer, pdfDir, "01 - A4 retrato.pdf", "02 - A4 paisagem.pdf", "03 - A3.pdf", "04 - tamanhos misturados.pdf", "05 - transparencia.pdf", "08 - Relatório de inspeção ção.pdf");
            r.SingleJob = true;
            r.AutoPaper = true;
            RunPrint("vetorial, papel automático", r, 3 + 2 + 1 + 4 + 1 + 1, Path.Combine(outDir, "t1-vetorial-auto.ps"));

            // 2. Raster at 150 dpi, fixed A4, page range 2- on each file.
            r = NewRequest(printer, pdfDir, "01 - A4 retrato.pdf", "02 - A4 paisagem.pdf", "03 - A3.pdf");
            r.SingleJob = true;
            r.Mode = RenderMode.Raster;
            r.RasterDpi = 150;
            PageRange range;
            string error;
            PageRange.TryParse("2-", out range, out error);
            r.Range = range;
            RunPrint("imagem 150 dpi, páginas 2- (o A3 de 1 página fica de fora)", r, 2 + 1 + 0, 1, Path.Combine(outDir, "t2-imagem-150.ps"));

            // 3. Duplex with 3 collated copies of an odd page count (blank pages between copies).
            r = NewRequest(printer, pdfDir, "03 - A3.pdf", "01 - A4 retrato.pdf");
            r.SingleJob = true;
            r.Copies = 3;
            r.Collate = true;
            if (r.Capabilities.CanDuplex)
                r.DevMode.Duplex = DevMode.DMDUP_VERTICAL;
            r.Capabilities.MaxCopies = 1; // force copies made by MultiPrint
            RunPrint("3 cópias agrupadas, frente e verso", r, 3 * (1 + 3), Path.Combine(outDir, "t3-copias-duplex.ps"));

            // 4. 300 pages, grayscale, one job per file, plus the protected file with its password.
            r = NewRequest(printer, pdfDir, "07 - 300 paginas.pdf");
            r.Items.Add(new PrintJobItem { Path = Path.Combine(pdfDir, "06 - com senha.pdf"), Password = "1234", DisplayName = "senha" });
            r.SingleJob = true;
            r.Grayscale = true;
            RunPrint("300 páginas + PDF com senha", r, 301, Path.Combine(outDir, "t4-300-paginas.ps"));

            // 5. Damaged file inside a batch: the batch continues.
            var observer = new ConsoleObserver();
            r = NewRequest(printer, pdfDir, "09 - corrompido.pdf", "03 - A3.pdf");
            r.SingleJob = true;
            r.OutputFile = Path.Combine(outDir, "t5-corrompido.ps");
            new PrintEngine(r, observer).Run();
            Check(observer.Pages == 1 && observer.Errors.Count == 1, "arquivo corrompido não interrompe o lote (" + string.Join("; ", observer.Errors.ToArray()) + ")");

            if (spool)
            {
                // 6. Real jobs through the print spooler: one job per file.
                r = NewRequest(printer, pdfDir, "01 - A4 retrato.pdf", "02 - A4 paisagem.pdf");
                RunPrint("enviado à fila da impressora (um trabalho por arquivo)", r, 5, null);
            }
        }
    }
}
