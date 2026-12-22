using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using System.Xml;
using MultiPrint.Core;
using MultiPrint.Pdf;
using MultiPrint.Printing;
using MultiPrint.Shell;

namespace MultiPrint.SmokeTest
{
    /// <summary>
    /// Usage: MultiPrint.SmokeTest.exe pdf-folder output-folder [printer] [--spool | --no-printer] [--online]
    ///   pdf-folder: sample PDFs (tests/make-test-pdfs.py)
    ///   output-folder: rendered PNGs and print-to-file outputs are written here
    ///   printer: printer used for the print tests (default printer if omitted)
    ///   --spool: also sends one real job to the printer queue (not only to a file)
    ///   --no-printer: skips the printer tests (build machines without printers)
    ///   --online: also asks the real GitHub for the latest version, as "Procurar atualizações" does
    ///   --com-drop file...: drops the files on MultiPrint's context-menu COM server, as Explorer does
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
                Console.WriteLine("Uso: MultiPrint.SmokeTest pasta-com-pdfs pasta-de-saida [impressora] [--spool | --no-printer] [--online]");
                return 2;
            }

            string pdfDir = Path.GetFullPath(args[0]);
            string outDir = Path.GetFullPath(args[1]);
            string printer = args.Length > 2 && !args[2].StartsWith("--") ? args[2] : null;
            bool spool = Array.IndexOf(args, "--spool") >= 0;
            bool noPrinter = Array.IndexOf(args, "--no-printer") >= 0;
            bool online = Array.IndexOf(args, "--online") >= 0;
            Directory.CreateDirectory(outDir);

            Console.WriteLine("CLR " + Environment.Version + ", " + (IntPtr.Size * 8) + " bits, " + Environment.OSVersion);
            Console.WriteLine("Sobre o MultiPrint: " + MultiPrint.Core.SystemInfo.WindowsDescription() + "; " + MultiPrint.Core.SystemInfo.DotNetDescription());
            try
            {
                TestPageRange();
                TestFileCollector(pdfDir, outDir);
                TestPdfium(pdfDir, outDir);
                string formats = TestFormats(outDir);
                TestLayout();
                TestPix(outDir);
                TestMenuServer(outDir);
                TestWindows11Menu();
                TestUpdateChecker(online);
                if (noPrinter)
                {
                    Console.WriteLine("Impressão: PULADA (--no-printer)");
                }
                else
                {
                    printer = TestPrinters(printer);
                    if (printer != null)
                    {
                        TestPrinting(pdfDir, outDir, printer, spool);
                        TestFormatPrinting(pdfDir, formats, outDir, printer);
                    }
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

        // ------------------------------------------------------------------ new versions

        private static ReleaseInfo FetchFrom(string page, string api, out UpdateCheckException failure)
        {
            failure = null;
            try
            {
                return UpdateChecker.FetchLatest(page, api, 5000);
            }
            catch (UpdateCheckException ex)
            {
                failure = ex;
                return null;
            }
        }

        private static string Describe(ReleaseInfo release, UpdateCheckException failure)
        {
            if (failure != null)
                return "erro " + failure.Failure + ": " + failure.Message + " | " + failure.Detail;
            return release == null ? "nenhuma versão" : release.Version.ToString(3) + " (" + release.Source + ", " + release.PageUrl + ")";
        }

        private static void TestUpdateChecker(bool online)
        {
            Console.WriteLine("Procura de novas versões");
            Check(UpdateChecker.ParseVersion("v1.2.3") == new Version(1, 2, 3), "v1.2.3 é a versão 1.2.3");
            Check(UpdateChecker.ParseVersion("1.2") == new Version(1, 2, 0), "1.2 é a versão 1.2.0");
            Check(UpdateChecker.ParseVersion("nightly") == null, "tag que não é versão");
            ReleaseInfo parsed = UpdateChecker.Parse("{\"url\":\"https://api.github.com/x\",\"tag_name\": \"v1.2.0\",\"name\":\"MultiPrint 1.2.0\"}");
            Check(parsed != null && parsed.Version == new Version(1, 2, 0) && parsed.PageUrl == "https://github.com/D131550N/MultiPrint/releases/tag/v1.2.0",
                "resposta da API: " + Describe(parsed, null));
            ReleaseInfo tag = UpdateChecker.FromTagPage(new Uri("https://github.com/D131550N/MultiPrint/releases/tag/v1.2.0"));
            Check(tag != null && tag.Version == new Version(1, 2, 0) && tag.Source == UpdateChecker.PageSource, "endereço da página da versão: " + Describe(tag, null));
            Check(UpdateChecker.FromTagPage(new Uri("https://github.com/D131550N/MultiPrint/releases")) == null, "lista de versões: sem versão");

            IWebProxy proxy = WebRequest.DefaultWebProxy;
            WebRequest.DefaultWebProxy = null; // straight to the server of the test
            try
            {
                using (var server = new FakeGitHub())
                    TestUpdateCases(server);
            }
            finally
            {
                WebRequest.DefaultWebProxy = proxy;
            }

            if (!online)
            {
                Console.WriteLine("  (GitHub de verdade: pulado; use --online)");
                return;
            }

            Console.WriteLine("Procura de novas versões no GitHub de verdade");
            try
            {
                ReleaseInfo latest = UpdateChecker.FetchLatest();
                Check(latest != null && latest.Source == UpdateChecker.PageSource && latest.Version >= new Version(1, 2, 0) &&
                      latest.PageUrl == "https://github.com/" + UpdateChecker.Repository + "/releases/tag/" + latest.Tag,
                    "github.com: " + Describe(latest, null));
            }
            catch (UpdateCheckException ex)
            {
                Check(false, "github.com: " + Describe(null, ex));
            }

            // The API alone, for information: the build servers of GitHub share their internet addresses, and the 60
            // queries an hour without a login are often used up there, as they were on a network with version 1.1.1.
            try
            {
                Console.WriteLine("  INFO  API do GitHub: " + Describe(UpdateChecker.FromApi(UpdateChecker.LatestApi, 15000), null));
            }
            catch (WebException ex)
            {
                var response = ex.Response as HttpWebResponse;
                Console.WriteLine("  INFO  API do GitHub: " + ex.Message +
                    (response != null ? " (X-RateLimit-Remaining: " + response.Headers["X-RateLimit-Remaining"] + ")" : string.Empty));
                if (response != null)
                    response.Close();
            }
        }

        private static void TestUpdateCases(FakeGitHub server)
        {
            UpdateCheckException failure;
            ReleaseInfo release;
            const string page = FakeGitHub.PagePath, api = FakeGitHub.ApiPath;

            // The release page redirects to the page of the version: its address is enough, nothing else is asked.
            server.Reset();
            server.Redirect(page, 302, server.Base + FakeGitHub.TagPath + "v9.8.7");
            release = FetchFrom(server.PageAddress, server.ApiAddress, out failure);
            Check(release != null && release.Version == new Version(9, 8, 7) && release.Source == UpdateChecker.PageSource &&
                  release.PageUrl == server.Base + FakeGitHub.TagPath + "v9.8.7", "página de versões: " + Describe(release, failure));
            Check(server.Requests == "GET " + page, "uma consulta só, sem seguir o redirecionamento nem usar a API: " + server.Requests);

            // A repository with a new name: the page redirects to its new address first (relative addresses).
            server.Reset();
            server.Redirect(page, 301, "/D131550N/MultiPrint2/releases/latest");
            server.Redirect("/D131550N/MultiPrint2/releases/latest", 302, "/D131550N/MultiPrint2/releases/tag/v9.8.8");
            release = FetchFrom(server.PageAddress, server.ApiAddress, out failure);
            Check(release != null && release.Version == new Version(9, 8, 8) && release.PageUrl == server.Base + "/D131550N/MultiPrint2/releases/tag/v9.8.8",
                "repositório com outro nome: " + Describe(release, failure));

            // The page refuses: the API answers.
            server.Reset();
            server.Answer(page, 403, null, "Forbidden");
            server.Answer(api, 200, "Content-Type: application/json\r\n", "{\"tag_name\":\"v9.8.6\",\"name\":\"MultiPrint 9.8.6\"}");
            release = FetchFrom(server.PageAddress, server.ApiAddress, out failure);
            Check(release != null && release.Version == new Version(9, 8, 6) && release.Source == UpdateChecker.ApiSource,
                "página recusada (403), a API responde: " + Describe(release, failure));

            // A network that sends to its login page is not GitHub answering: the API answers.
            server.Reset();
            server.Redirect(page, 302, "http://login.invalid/portal?url=github.com");
            server.Answer(api, 200, null, "{\"tag_name\":\"v9.8.5\"}");
            release = FetchFrom(server.PageAddress, server.ApiAddress, out failure);
            Check(release != null && release.Version == new Version(9, 8, 5) && release.Source == UpdateChecker.ApiSource &&
                  !server.Requests.Contains("portal"), "redirecionamento para outro site (rede com login): " + Describe(release, failure));

            // The page answers without a redirect: the API tells.
            server.Reset();
            server.Answer(page, 200, "Content-Type: text/html\r\n", "<html>versões</html>");
            server.Answer(api, 200, null, "{\"tag_name\":\"v9.8.4\"}");
            release = FetchFrom(server.PageAddress, server.ApiAddress, out failure);
            Check(release != null && release.Version == new Version(9, 8, 4) && release.Source == UpdateChecker.ApiSource,
                "página sem redirecionamento: " + Describe(release, failure));

            // An error of GitHub on the page: the API answers.
            server.Reset();
            server.Answer(page, 503, null, "Unavailable");
            server.Answer(api, 200, null, "{\"tag_name\":\"v9.8.3\"}");
            release = FetchFrom(server.PageAddress, server.ApiAddress, out failure);
            Check(release != null && release.Version == new Version(9, 8, 3), "página com erro 503: " + Describe(release, failure));

            // Nothing published yet: 404 on both, no version and no error.
            server.Reset();
            release = FetchFrom(server.PageAddress, server.ApiAddress, out failure);
            Check(release == null && failure == null, "nada publicado (404 nas duas): " + Describe(release, failure));

            // Out of queries on both: says so, and when to try again.
            server.Reset();
            long reset = (long)(DateTime.UtcNow.AddMinutes(30) - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            string limit = "X-RateLimit-Limit: 60\r\nX-RateLimit-Remaining: 0\r\nX-RateLimit-Reset: " + reset + "\r\n";
            server.Answer(page, 429, "Retry-After: 1800\r\n", "Too Many Requests");
            server.Answer(api, 403, limit, "{\"message\":\"API rate limit exceeded\"}");
            release = FetchFrom(server.PageAddress, server.ApiAddress, out failure);
            Check(failure != null && failure.Failure == UpdateFailure.Limit && failure.Message.Contains("depois das"), "limite nas duas: " + Describe(release, failure));
            Check(failure != null && failure.Detail.Contains("[HTTP 429]") && failure.Detail.Contains("[HTTP 403]") && failure.Detail.Contains("X-RateLimit-Remaining: 0"),
                "o registro traz as duas respostas");

            // Only the API out of queries, the page not found: the API tells.
            server.Reset();
            server.Answer(api, 403, limit, "{\"message\":\"API rate limit exceeded\"}");
            release = FetchFrom(server.PageAddress, server.ApiAddress, out failure);
            Check(failure != null && failure.Failure == UpdateFailure.Limit, "página não encontrada e a API sem consultas: " + Describe(release, failure));

            // Refused without a limit (a filter of the network): says so.
            server.Reset();
            server.Answer(page, 403, null, "Forbidden");
            server.Answer(api, 403, null, "Forbidden");
            release = FetchFrom(server.PageAddress, server.ApiAddress, out failure);
            Check(failure != null && failure.Failure == UpdateFailure.Refused && failure.Message.Contains("403"), "recusado nas duas: " + Describe(release, failure));

            // No server at all: a problem of connection.
            var closed = new TcpListener(IPAddress.Loopback, 0);
            closed.Start();
            int port = ((IPEndPoint)closed.LocalEndpoint).Port;
            closed.Stop();
            string nowhere = "http://127.0.0.1:" + port;
            release = FetchFrom(nowhere + page, nowhere + api, out failure);
            Check(failure != null && failure.Failure == UpdateFailure.Connection, "sem conexão: " + Describe(release, failure));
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

        private static void TestFileCollector(string pdfDir, string outDir)
        {
            Console.WriteLine("Coleta de arquivos");
            var pdfOnly = new[] { FileKind.Pdf };
            FileCollector.Result flat = FileCollector.Collect(new[] { pdfDir }, false, true, pdfOnly, () => false);
            FileCollector.Result deep = FileCollector.Collect(new[] { pdfDir }, true, true, pdfOnly, () => false);
            FileCollector.Result all = FileCollector.Collect(new[] { pdfDir }, false, true, FileCollector.AllKinds, () => false);
            Check(flat.Files.Count == 9, "pasta sem subpastas: 9 PDFs (achou " + flat.Files.Count + ")");
            Check(deep.Files.Count == 10, "pasta com subpastas: 10 PDFs (achou " + deep.Files.Count + ")");
            Check(all.Files.Count == 10, "pasta com todos os formatos: 9 PDFs + 1 texto (achou " + all.Files.Count + ")");
            Check(Path.GetFileName(deep.Files[0]).StartsWith("01"), "ordem natural começa por 01");

            string odd = Path.Combine(outDir, "desconhecido.xyz");
            File.WriteAllText(odd, "?");
            string single = Path.Combine(pdfDir, "01 - A4 retrato.pdf");
            FileCollector.Result mixed = FileCollector.Collect(new[] { single, Path.Combine(pdfDir, "leia-me.txt"), single, odd }, true, true, pdfOnly, () => false);
            Check(mixed.Files.Count == 2 && mixed.Ignored == 1, "arquivos escolhidos: repetido, texto e formato desconhecido (arquivos=" + mixed.Files.Count + ", ignorados=" + mixed.Ignored + ")");

            // Office keeps "~$name.docx" next to an open document: never a file to print.
            string office = Path.Combine(outDir, "office");
            Directory.CreateDirectory(office);
            File.WriteAllText(Path.Combine(office, "relatorio.docx"), "x");
            File.WriteAllText(Path.Combine(office, "~$relatorio.docx"), "x");
            FileCollector.Result documents = FileCollector.Collect(new[] { office }, false, true, new[] { FileKind.Document }, () => false);
            Check(documents.Files.Count == 1 && Path.GetFileName(documents.Files[0]) == "relatorio.docx", "arquivo de bloqueio do Office (~$) fica de fora");
        }

        // ------------------------------------------------------------------ pictures and text

        /// <summary>Creates sample pictures and text files, checks how they are read and draws previews of them.</summary>
        private static string TestFormats(string outDir)
        {
            Console.WriteLine("Imagens e texto");
            string dir = Path.Combine(outDir, "formatos");
            Directory.CreateDirectory(dir);
            MakeSamples(dir);

            ExpectPages(dir, "foto-exif-6.jpg", FileKind.Image, 1);
            ExpectPages(dir, "retrato-transparente.png", FileKind.Image, 1);
            ExpectPages(dir, "tres-paginas.tif", FileKind.Image, 3);
            ExpectPages(dir, "paisagem.bmp", FileKind.Image, 1);
            ExpectPages(dir, "texto.txt", FileKind.Text, 3);

            // Wine's GDI+ does not read EXIF tags; Windows does.
            bool exif;
            using (Image raw = Image.FromFile(Path.Combine(dir, "foto-exif-6.jpg")))
                exif = Array.IndexOf(raw.PropertyIdList, 0x0112) >= 0;
            using (PrintableDocument doc = PrintableDocument.Open(Path.Combine(dir, "foto-exif-6.jpg"), FileKind.Image, null))
            using (PrintablePage page = doc.LoadPage(0))
            {
                if (exif)
                    Check(page.Width < page.Height, "foto deitada pelo celular (EXIF 6) fica em pé: " + page.Width + " x " + page.Height + " pt");
                else
                    Console.WriteLine("  --    o GDI+ deste sistema não lê EXIF: teste da foto girada ignorado");
            }

            ExpectError(Path.Combine(dir, "vazio.txt"), FileKind.Text);
            ExpectError(Path.Combine(dir, "quebrada.jpg"), FileKind.Image);

            // Previews (the list's "Ajustes do arquivo"): every kind drawn on a bitmap.
            foreach (string name in new[] { "foto-exif-6.jpg", "retrato-transparente.png", "tres-paginas.tif", "texto.txt" })
            {
                FileKind kind = FileTypes.KindOf(name);
                using (PrintableDocument doc = PrintableDocument.Open(Path.Combine(dir, name), kind, null))
                using (PrintablePage page = doc.LoadPage(doc.PageCount - 1))
                using (Bitmap thumbnail = PageThumbnail.Render(page, 300))
                {
                    thumbnail.Save(Path.Combine(outDir, "previa-" + Path.GetFileNameWithoutExtension(name) + ".png"), ImageFormat.Png);
                    Check(Math.Max(thumbnail.Width, thumbnail.Height) == 300, "prévia de " + name + ": " + thumbnail.Width + " x " + thumbnail.Height);
                }
            }

            return dir;
        }

        private static void ExpectPages(string dir, string name, FileKind kind, int pages)
        {
            Check(FileTypes.KindOf(name) == kind, name + ": tipo " + FileTypes.KindOf(name));
            try
            {
                using (PrintableDocument doc = PrintableDocument.Open(Path.Combine(dir, name), kind, null))
                    Check(doc.PageCount == pages, name + ": " + doc.PageCount + " página(s), esperado " + pages);
            }
            catch (Exception ex)
            {
                Check(false, name + ": " + ex.Message);
            }
        }

        private static void ExpectError(string path, FileKind kind)
        {
            try
            {
                using (PrintableDocument.Open(path, kind, null)) { }
                Check(false, Path.GetFileName(path) + " deveria dar erro");
            }
            catch (DocumentException ex)
            {
                Check(true, Path.GetFileName(path) + ": " + ex.Message);
            }
        }

        private static void MakeSamples(string dir)
        {
            // A landscape photo stored lying down, as phones do: EXIF orientation 6 (turn 90° to the right to view).
            using (var photo = new Bitmap(1600, 1200))
            {
                using (Graphics g = Graphics.FromImage(photo))
                {
                    g.Clear(Color.FromArgb(120, 180, 240));
                    g.FillRectangle(Brushes.ForestGreen, 0, 0, 400, 1200); // the ground, on the left of the stored picture
                    g.FillEllipse(Brushes.Gold, 1250, 900, 220, 220);
                    using (var font = new Font(FontFamily.GenericSansSerif, 90, FontStyle.Bold))
                        g.DrawString("EXIF 6", font, Brushes.Black, 700, 500);
                }

                SaveJpegWithOrientation(photo, Path.Combine(dir, "foto-exif-6.jpg"), 6);
            }

            // A transparent picture: the transparent part prints white.
            using (var picture = new Bitmap(600, 900, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(picture))
                {
                    g.Clear(Color.Transparent);
                    g.FillEllipse(Brushes.Crimson, 100, 250, 400, 400);
                }

                picture.Save(Path.Combine(dir, "retrato-transparente.png"), ImageFormat.Png);
            }

            using (var landscape = new Bitmap(1200, 700))
            {
                using (Graphics g = Graphics.FromImage(landscape))
                {
                    g.Clear(Color.White);
                    g.FillRectangle(Brushes.SteelBlue, 0, 0, 1200, 120);
                    g.DrawRectangle(new Pen(Color.Black, 12), 6, 6, 1188, 688);
                }

                landscape.Save(Path.Combine(dir, "paisagem.bmp"), ImageFormat.Bmp);
            }

            SaveTiff(Path.Combine(dir, "tres-paginas.tif"), 3);

            File.WriteAllText(Path.Combine(dir, "texto.txt"),
                "Página um: acentuação ção ã é ü\r\n\tcom tabulação\r\n" + new string('x', 300) + "\r\n\fPágina dois\r\n\fPágina três\r\n",
                new System.Text.UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, "vazio.txt"), string.Empty);
            File.WriteAllBytes(Path.Combine(dir, "quebrada.jpg"), new byte[] { 0xFF, 0xD8, 0xFF, 0x00, 1, 2, 3, 4, 5 });
        }

        /// <summary>Saves a JPEG and adds an EXIF block with the orientation tag (0x0112) right after the JFIF header.</summary>
        private static void SaveJpegWithOrientation(Bitmap bitmap, string path, short orientation)
        {
            byte[] jpeg;
            using (var memory = new MemoryStream())
            {
                bitmap.Save(memory, ImageFormat.Jpeg);
                jpeg = memory.ToArray();
            }

            byte[] exif =
            {
                0xFF, 0xE1, 0x00, 0x22, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
                (byte)'M', (byte)'M', 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08, // big-endian TIFF header, first IFD at 8
                0x00, 0x01, // one entry
                0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, (byte)(orientation >> 8), (byte)orientation, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, // no next IFD
            };
            int at = 2;
            if (jpeg.Length > 6 && jpeg[2] == 0xFF && jpeg[3] == 0xE0)
                at = 4 + ((jpeg[4] << 8) | jpeg[5]); // after the JFIF block
            using (var file = File.Create(path))
            {
                file.Write(jpeg, 0, at);
                file.Write(exif, 0, exif.Length);
                file.Write(jpeg, at, jpeg.Length - at);
            }
        }

        private static void SaveTiff(string path, int pages)
        {
            ImageCodecInfo codec = Array.Find(ImageCodecInfo.GetImageEncoders(), c => c.MimeType == "image/tiff");
            var frames = new List<Bitmap>();
            try
            {
                for (int i = 0; i < pages; i++)
                {
                    var frame = new Bitmap(850, 1100);
                    using (Graphics g = Graphics.FromImage(frame))
                    using (var font = new Font(FontFamily.GenericSansSerif, 200, FontStyle.Bold))
                    {
                        g.Clear(Color.White);
                        g.DrawRectangle(Pens.Black, 10, 10, 830, 1080);
                        g.DrawString((i + 1).ToString(), font, Brushes.DarkBlue, 250, 350);
                    }

                    frames.Add(frame);
                }

                using (var parameters = new EncoderParameters(1))
                {
                    parameters.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
                    frames[0].Save(path, codec, parameters);
                    parameters.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.FrameDimensionPage);
                    for (int i = 1; i < frames.Count; i++)
                        frames[0].SaveAdd(frames[i], parameters);
                    parameters.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.Flush);
                    frames[0].SaveAdd(parameters);
                }
            }
            finally
            {
                foreach (Bitmap frame in frames)
                    frame.Dispose();
            }
        }

        // ------------------------------------------------------------------ "Doe um café"

        private static void TestPix(string outDir)
        {
            Console.WriteLine("Pix do \"Doe um café\"");
            string payload = MultiPrint.UI.PixCode.Payload;
            Check(payload.EndsWith(Crc16(payload.Substring(0, payload.Length - 4))), "código Pix com o CRC certo");

            // Every field is id (2 digits), length (2 digits) and value, up to the CRC.
            var fields = new Dictionary<string, string>();
            int at = 0;
            bool parsed = true;
            while (at < payload.Length)
            {
                int length;
                if (at + 4 > payload.Length || !int.TryParse(payload.Substring(at + 2, 2), out length) || at + 4 + length > payload.Length)
                {
                    parsed = false;
                    break;
                }

                fields[payload.Substring(at, 2)] = payload.Substring(at + 4, length);
                at += 4 + length;
            }

            Check(parsed && fields.ContainsKey("63") && !fields.ContainsKey("54"), "campos do BR Code, sem valor fixo");
            Check(parsed && fields.ContainsKey("26") && fields["26"].Contains("br.gov.bcb.pix") && fields["26"].Contains(MultiPrint.UI.PixCode.Key) &&
                  fields["26"].Contains(MultiPrint.UI.PixCode.Message), "chave e mensagem \"" + MultiPrint.UI.PixCode.Message + "\"");
            Check(MultiPrint.UI.PixCode.Rows.Length == MultiPrint.UI.PixCode.Size, "QR Code com " + MultiPrint.UI.PixCode.Size + " linhas");

            using (var qr = new MultiPrint.UI.QrCodeBox(MultiPrint.UI.PixCode.Rows, MultiPrint.UI.PixCode.Size, 6))
            using (var bitmap = new Bitmap(qr.Width, qr.Height))
            {
                qr.DrawToBitmap(bitmap, new Rectangle(Point.Empty, qr.Size));
                bitmap.Save(Path.Combine(outDir, "pix-qr.png"), ImageFormat.Png);
                // The three finder squares are dark in the middle and light around; the quiet zone is light.
                int size = MultiPrint.UI.PixCode.Size;
                int origin = (qr.Width - (size + 8) * 6) / 2 + 4 * 6;
                Func<int, int, bool> dark = (x, y) => bitmap.GetPixel(origin + x * 6 + 3, origin + y * 6 + 3).GetBrightness() < 0.5f;
                Check(dark(3, 3) && !dark(7, 7) && dark(size - 4, 3) && dark(3, size - 4) && !dark(-2, -2) && !dark(size + 1, size + 1),
                    "QR Code desenhado em pix-qr.png (" + qr.Width + " px)");
            }
        }

        private static string Crc16(string text)
        {
            int crc = 0xFFFF;
            foreach (char c in text)
            {
                crc ^= c << 8;
                for (int i = 0; i < 8; i++)
                    crc = ((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1) & 0xFFFF;
            }

            return crc.ToString("X4");
        }

        // ------------------------------------------------------------------ layout

        // ------------------------------------------------------------------ context menu (MultiPrint.Menu.exe)

        private static void TestMenuServer(string outDir)
        {
            Console.WriteLine("Menu de contexto (MultiPrint.Menu.exe)");
            var paths = new[] { @"C:\Pasta com espaço\Relatório de inspeção.pdf", @"\\servidor\compartilhado\arquivo.pdf", @"D:\foto.png" };
            string list = ComServer.WriteList(paths);
            string[] back = ComServer.ReadList(list);
            Check(back != null && string.Join("|", back) == string.Join("|", paths),
                "lista do menu lida como foi escrita (" + (back != null ? back.Length : 0) + " caminhos)");
            Check(!File.Exists(list), "lista do menu apagada depois de lida");

            string mine = Path.Combine(outDir, "lista-escrita-a-mao.txt");
            File.WriteAllLines(mine, new[] { "  " + paths[0] + "  ", string.Empty, paths[2] });
            back = ComServer.ReadList(mine);
            Check(back != null && back.Length == 2 && back[0] == paths[0] && File.Exists(mine), "lista escrita à mão: sem linhas vazias, arquivo mantido");

            Check(ComServer.Quote(@"C:\pasta com espaço\") == "\"C:\\pasta com espaço\\\\\"", "argumento terminado em barra");
            Check(ComServer.ServerPathFor(@"C:\Programas\MultiPrint\MultiPrint.exe") == @"C:\Programas\MultiPrint\MultiPrint.Menu.exe" &&
                  ComServer.MainPathFor(@"C:\Programas\MultiPrint\MultiPrint.Menu.exe") == @"C:\Programas\MultiPrint\MultiPrint.exe",
                "MultiPrint.Menu.exe e MultiPrint.exe na mesma pasta");
        }

        // ------------------------------------------------------------------ first menu of Windows 11

        private static void TestWindows11Menu()
        {
            Console.WriteLine("Menu do Windows 11 (installer\\menu-windows-11, src\\MultiPrint.Shell)");

            string root = FindRepository();
            if (root == null)
            {
                Console.WriteLine("  Pasta do código-fonte não encontrada: pulado");
                return;
            }

            var manifest = new XmlDocument();
            manifest.Load(Path.Combine(root, @"installer\menu-windows-11\AppxManifest.xml"));
            var ns = new XmlNamespaceManager(manifest.NameTable);
            ns.AddNamespace("m", "http://schemas.microsoft.com/appx/manifest/foundation/windows10");
            ns.AddNamespace("com", "http://schemas.microsoft.com/appx/manifest/com/windows10");
            ns.AddNamespace("desktop5", "http://schemas.microsoft.com/appx/manifest/desktop/windows10/5");

            var identity = (XmlElement)manifest.SelectSingleNode("/m:Package/m:Identity", ns);
            Check(identity != null && identity.GetAttribute("Name") == Windows11Menu.PackageName && identity.GetAttribute("Publisher") == Windows11Menu.Publisher,
                "pacote " + Windows11Menu.PackageName + ", editor " + Windows11Menu.Publisher);

            // Every type MultiPrint opens, and folders; nothing else.
            var expected = new List<string>(FileTypes.AllExtensions);
            expected.Add("Directory");
            var listed = new List<string>();
            int verbs = 0, sameCommand = 0;
            foreach (XmlElement item in manifest.SelectNodes("//desktop5:ItemType", ns))
            {
                listed.Add(item.GetAttribute("Type"));
                foreach (XmlElement verb in item.SelectNodes("desktop5:Verb", ns))
                {
                    verbs++;
                    if (verb.GetAttribute("Clsid") == Windows11Menu.CommandClsid)
                        sameCommand++;
                }
            }

            List<string> missing = expected.FindAll(type => !listed.Contains(type));
            List<string> extra = listed.FindAll(type => !expected.Contains(type));
            Check(missing.Count == 0 && extra.Count == 0 && listed.Count == expected.Count,
                "tipos do menu = os que o MultiPrint abre + pastas (" + listed.Count + "; faltam: " + string.Join(" ", missing.ToArray()) +
                "; sobram: " + string.Join(" ", extra.ToArray()) + ")");
            Check(verbs == listed.Count && sameCommand == verbs, "um comando por tipo, todos com o CLSID " + Windows11Menu.CommandClsid);

            var server = (XmlElement)manifest.SelectSingleNode("//com:SurrogateServer/com:Class", ns);
            Check(server != null && server.GetAttribute("Id") == Windows11Menu.CommandClsid &&
                  server.GetAttribute("Path") == Windows11Menu.FolderName + @"\$(Architecture)\MultiPrint.Shell.dll",
                "servidor COM do pacote: " + (server != null ? server.GetAttribute("Path") : "ausente"));

            // CLSID_MenuCommand = { 0xc59933d7, 0x912d, 0x47a3, { 0x85, 0x17, ... } } in the DLL.
            string cpp = File.ReadAllText(Path.Combine(root, @"src\MultiPrint.Shell\MultiPrintShell.cpp"));
            Match clsid = Regex.Match(cpp, @"CLSID_MenuCommand\s*=\s*\{\s*0x(\w+),\s*0x(\w+),\s*0x(\w+),\s*\{([^}]*)\}");
            Guid inDll = Guid.Empty;
            if (clsid.Success)
            {
                string[] bytes = clsid.Groups[4].Value.Split(',');
                var tail = new byte[bytes.Length];
                for (int i = 0; i < bytes.Length && bytes.Length == 8; i++)
                    tail[i] = Convert.ToByte(bytes[i].Trim(), 16);
                if (bytes.Length == 8)
                    inDll = new Guid(Convert.ToInt32(clsid.Groups[1].Value, 16), Convert.ToInt16(clsid.Groups[2].Value, 16),
                        Convert.ToInt16(clsid.Groups[3].Value, 16), tail);
            }

            Check(inDll == new Guid(Windows11Menu.CommandClsid), "CLSID da DLL: " + inDll.ToString("B").ToUpperInvariant());

            // What build-menu-windows-11.ps1 made, when it ran (build-release.ps1 on Windows).
            string built = Path.Combine(root, @"src\MultiPrint\bin\Release\" + Windows11Menu.FolderName);
            if (!Directory.Exists(built))
            {
                Console.WriteLine("  " + built + " não existe (build-menu-windows-11.ps1 não rodou): arquivos não conferidos");
                return;
            }

            foreach (string arch in new[] { "x64", "arm64" })
            {
                string dll = Path.Combine(Path.Combine(built, arch), "MultiPrint.Shell.dll");
                string package = Path.Combine(built, "MultiPrint-" + arch + ".msix");
                Check(File.Exists(dll) && File.Exists(package), arch + ": MultiPrint.Shell.dll (" + Size(dll) + ") e MultiPrint-" + arch + ".msix (" + Size(package) + ")");
            }

            string cer = Path.Combine(built, "MultiPrint.cer");
            if (File.Exists(cer))
            {
                var certificate = new X509Certificate2(File.ReadAllBytes(cer));
                Check(certificate.Subject == Windows11Menu.Publisher && certificate.Issuer == Windows11Menu.Publisher && !certificate.HasPrivateKey,
                    "certificado " + certificate.Subject + " (só a parte pública), válido até " + certificate.NotAfter.ToString("yyyy-MM-dd"));
            }
            else
            {
                Check(false, "MultiPrint.cer ausente");
            }
        }

        private static string Size(string path)
        {
            return File.Exists(path) ? new FileInfo(path).Length + " bytes" : "ausente";
        }

        /// <summary>The folder with installer\menu-windows-11, above the test (the clone of the repository).</summary>
        private static string FindRepository()
        {
            for (DirectoryInfo dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); dir != null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, @"installer\menu-windows-11\AppxManifest.xml")))
                    return dir.FullName;
            }

            return null;
        }

        private static void TestLayout()
        {
            Console.WriteLine("Posição na folha");
            // A 600 x 800 printable area at 72 dpi (1 pixel = 1 point) with no margins.
            var device = new DeviceMetrics { DpiX = 72, DpiY = 72, PrintableWidth = 600, PrintableHeight = 800, PhysicalWidth = 600, PhysicalHeight = 800 };
            Placement fit = PageLayout.Compute(400, 300, device, ScaleMode.Fit, false);
            Check(fit.Width == 600 && fit.Height == 450 && fit.Y == 175, "ajustar: página deitada ocupa a largura (" + fit.Width + " x " + fit.Height + ")");
            Placement fill = PageLayout.Compute(400, 300, device, ScaleMode.Fill, false);
            Check(fill.Height == 800 && fill.Width > 600 && fill.X < 0, "preencher: cobre a folha e corta as laterais (" + fill.Width + " x " + fill.Height + ", x=" + fill.X + ")");
            Placement turned = PageLayout.Compute(400, 300, device, ScaleMode.Fit, true);
            Check(turned.Rotate == 3 && turned.Height == 800, "automática: página deitada gira na folha em pé");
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

        /// <summary>Pictures, text and a PDF in one print, with orientation, size and copies chosen per file.</summary>
        private static void TestFormatPrinting(string pdfDir, string formats, string outDir, string printer)
        {
            Console.WriteLine("Impressão de imagens e texto, com ajustes por arquivo (" + printer + ")");
            foreach (bool single in new[] { true, false })
            {
                PrintRequest r = NewRequest(printer, formats, "foto-exif-6.jpg", "retrato-transparente.png", "tres-paginas.tif", "texto.txt", "paisagem.bmp");
                r.Items.Add(new PrintJobItem { Path = Path.Combine(pdfDir, "01 - A4 retrato.pdf"), DisplayName = "pdf", Orientation = OrientationMode.Landscape });
                foreach (PrintJobItem item in r.Items)
                {
                    if (item.Kind == FileKind.Pdf && item.DisplayName != "pdf")
                        item.Kind = FileTypes.KindOf(item.Path);
                }

                r.Items[0].Scale = ScaleMode.Fill;      // photo: fills the sheet
                r.Items[0].Copies = 2;
                r.Items[2].Copies = 3;                  // 3 pages x 3 copies
                r.Items[4].Orientation = OrientationMode.Portrait; // landscape picture on a standing sheet: smaller
                r.SingleJob = single;
                r.Capabilities.MaxCopies = 1;           // copies made by MultiPrint, so they can be counted
                RunPrint(single ? "um trabalho só" : "um trabalho por arquivo", r, 2 + 1 + 9 + 3 + 1 + 3,
                    Path.Combine(outDir, single ? "t6-formatos-unico.ps" : "t7-formatos-por-arquivo.ps"));
            }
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
