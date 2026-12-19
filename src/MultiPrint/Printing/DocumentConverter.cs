using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using MultiPrint.Core;
using MultiPrint.Native;

namespace MultiPrint.Printing
{
    /// <summary>
    /// Turns Word, Excel, PowerPoint and OpenDocument files into PDFs, so they print with every MultiPrint option
    /// (pages, copies, two-sided, one job). Uses Microsoft Office when it is installed (OpenDocument files prefer
    /// LibreOffice), otherwise LibreOffice. One instance lives on one STA thread and keeps the Office programs it
    /// started open between files; <see cref="Dispose"/> closes them. An Office program that was already open
    /// (PowerPoint shares it) is never closed.
    /// </summary>
    internal sealed class DocumentConverter : IDisposable
    {
        private const int TimeoutMilliseconds = 180000;
        private const string NoPassword = "MultiPrint-sem-senha"; // a wrong password makes protected files fail instead of asking

        private readonly string _workFolder;
        private readonly Dictionary<DocumentApp, OfficeApp> _apps = new Dictionary<DocumentApp, OfficeApp>();
        private volatile Process _libreOfficeRunning;

        public DocumentConverter(string workFolder)
        {
            _workFolder = workFolder;
            Directory.CreateDirectory(workFolder);
        }

        /// <summary>Whether this computer can convert documents of this kind.</summary>
        public static bool CanConvert(string path)
        {
            string progId = OfficeProgId(FileTypes.AppOf(path));
            return (progId != null && IsInstalled(progId)) || FindLibreOffice() != null;
        }

        /// <summary>
        /// Call once on the converting STA thread: makes calls that Office rejects while busy (starting up, showing
        /// something) be retried for up to a minute instead of failing with "Call was rejected by callee".
        /// </summary>
        public static void RegisterMessageFilter()
        {
            try
            {
                IOleMessageFilter previous;
                CoRegisterMessageFilter(new RetryMessageFilter(), out previous);
            }
            catch (Exception ex)
            {
                Log.Error("CoRegisterMessageFilter falhou", ex);
            }
        }

        [DllImport("ole32.dll")]
        private static extern int CoRegisterMessageFilter(IOleMessageFilter newFilter, out IOleMessageFilter oldFilter);

        [ComImport, Guid("00000016-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IOleMessageFilter
        {
            [PreserveSig]
            int HandleInComingCall(int dwCallType, IntPtr hTaskCaller, int dwTickCount, IntPtr lpInterfaceInfo);

            [PreserveSig]
            int RetryRejectedCall(IntPtr hTaskCallee, int dwTickCount, int dwRejectType);

            [PreserveSig]
            int MessagePending(IntPtr hTaskCallee, int dwTickCount, int dwPendingType);
        }

        private sealed class RetryMessageFilter : IOleMessageFilter
        {
            public int HandleInComingCall(int dwCallType, IntPtr hTaskCaller, int dwTickCount, IntPtr lpInterfaceInfo)
            {
                return 0; // SERVERCALL_ISHANDLED
            }

            public int RetryRejectedCall(IntPtr hTaskCallee, int dwTickCount, int dwRejectType)
            {
                const int SERVERCALL_RETRYLATER = 2;
                return dwRejectType == SERVERCALL_RETRYLATER && dwTickCount < 60000 ? 250 : -1; // retry in 250 ms, or give up
            }

            public int MessagePending(IntPtr hTaskCallee, int dwTickCount, int dwPendingType)
            {
                return 2; // PENDINGMSG_WAITDEFPROCESS
            }
        }

        /// <summary>What converts documents on this computer, for the About window.</summary>
        public static string ConverterDescription()
        {
            var office = new List<string>();
            foreach (DocumentApp app in new[] { DocumentApp.Word, DocumentApp.Excel, DocumentApp.PowerPoint })
            {
                if (IsInstalled(OfficeProgId(app)))
                    office.Add(app.ToString());
            }

            var found = new List<string>();
            if (office.Count > 0)
                found.Add("Microsoft Office (" + string.Join(", ", office.ToArray()) + ")");
            if (FindLibreOffice() != null)
                found.Add("LibreOffice");
            return found.Count > 0
                ? string.Join(" e ", found.ToArray())
                : "nenhum conversor: instale o Microsoft Office ou o LibreOffice para imprimir Word, Excel e PowerPoint";
        }

        /// <summary>The message for a document that cannot be converted on this computer.</summary>
        public const string NoConverterMessage = "para imprimir este tipo de arquivo, instale o Microsoft Office ou o LibreOffice (gratuito)";

        /// <summary>Converts the file and returns the path of the PDF; throws <see cref="DocumentException"/> with the reason.</summary>
        public string Convert(string path)
        {
            if (!File.Exists(path))
                throw new DocumentException("arquivo não encontrado");

            DocumentApp app = FileTypes.AppOf(path);
            string progId = OfficeProgId(app);
            bool office = progId != null && IsInstalled(progId);
            string libre = FindLibreOffice();
            if (!office && libre == null)
                throw new DocumentException(NoConverterMessage);

            string output = Path.Combine(_workFolder, Guid.NewGuid().ToString("N") + ".pdf");
            bool preferLibre = FileTypes.IsOpenDocument(path) && libre != null;
            Exception first = null;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                bool useLibre = attempt == 0 ? (preferLibre || !office) : !(preferLibre || !office);
                if (useLibre && libre == null)
                    continue;
                if (!useLibre && !office)
                    continue;
                try
                {
                    DateTime start = DateTime.Now;
                    if (useLibre)
                        ConvertWithLibreOffice(libre, path, output);
                    else
                        ConvertWithOffice(app, path, output);
                    if (!File.Exists(output) || new FileInfo(output).Length == 0)
                        throw new DocumentException("a conversão para PDF não gerou o arquivo");
                    Log.Info("Convertido com " + (useLibre ? "LibreOffice" : progId) + " em " + (DateTime.Now - start).TotalSeconds.ToString("0.0") + " s: " + path);
                    return output;
                }
                catch (Exception ex)
                {
                    Log.Error("Falha ao converter com " + (useLibre ? "LibreOffice" : progId) + ": " + path, ex);
                    if (first == null)
                        first = ex;
                    TryDelete(output);
                }
            }

            throw first is DocumentException ? (DocumentException)first : new DocumentException(Describe(first), first);
        }

        public void Dispose()
        {
            OfficeApp[] apps;
            lock (_apps)
            {
                apps = new List<OfficeApp>(_apps.Values).ToArray();
                _apps.Clear();
            }

            foreach (OfficeApp app in apps)
                app.Close();
        }

        /// <summary>
        /// From any thread, when MultiPrint closes in the middle of a conversion: ends at once the programs this
        /// converter started, so that no invisible Word, Excel or LibreOffice is left running.
        /// </summary>
        public void Abort()
        {
            OfficeApp[] apps;
            lock (_apps)
                apps = new List<OfficeApp>(_apps.Values).ToArray();
            foreach (OfficeApp app in apps)
                app.Kill();

            Process running = _libreOfficeRunning;
            if (running != null)
            {
                try { running.Kill(); }
                catch (Exception) { }
            }
        }

        // ------------------------------------------------------------------ Microsoft Office (COM automation)

        private static string OfficeProgId(DocumentApp app)
        {
            switch (app)
            {
                case DocumentApp.Word: return "Word.Application";
                case DocumentApp.Excel: return "Excel.Application";
                case DocumentApp.PowerPoint: return "PowerPoint.Application";
                default: return null;
            }
        }

        private static bool IsInstalled(string progId)
        {
            try
            {
                return Type.GetTypeFromProgID(progId, false) != null;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void ConvertWithOffice(DocumentApp kind, string path, string output)
        {
            OfficeApp app;
            lock (_apps)
                _apps.TryGetValue(kind, out app);
            if (app == null || !app.IsAlive)
            {
                if (app != null)
                    app.Close();
                app = OfficeApp.Start(kind, OfficeProgId(kind));
                lock (_apps)
                    _apps[kind] = app;
            }

            // A program that stops answering (a hidden dialog, a damaged file) is closed after the time limit,
            // which makes the call below fail instead of hanging forever.
            using (var watchdog = new Timer(state => app.Kill(), null, TimeoutMilliseconds, Timeout.Infinite))
            {
                try
                {
                    switch (kind)
                    {
                        case DocumentApp.Word: app.ExportWord(path, output); break;
                        case DocumentApp.Excel: app.ExportExcel(path, output); break;
                        default: app.ExportPowerPoint(path, output); break;
                    }
                }
                catch (Exception)
                {
                    if (app.Killed)
                        throw new DocumentException("o " + app.Name + " não respondeu a tempo");
                    throw;
                }
            }
        }

        /// <summary>One running Office program, driven by late binding (no Office reference needed to build).</summary>
        private sealed class OfficeApp
        {
            private object _app;
            private int _processId;
            private bool _ownProcess;

            private OfficeApp(string name)
            {
                Name = name;
            }

            public string Name { get; private set; }

            public bool Killed { get; private set; }

            public bool IsAlive
            {
                get
                {
                    if (_app == null || Killed)
                        return false;
                    try
                    {
                        Get(_app, "Name");
                        return true;
                    }
                    catch (Exception)
                    {
                        return false;
                    }
                }
            }

            public static OfficeApp Start(DocumentApp kind, string progId)
            {
                string processName = kind == DocumentApp.Word ? "WINWORD" : kind == DocumentApp.Excel ? "EXCEL" : "POWERPNT";
                var app = new OfficeApp(kind == DocumentApp.Word ? "Word" : kind == DocumentApp.Excel ? "Excel" : "PowerPoint");
                var before = new HashSet<int>(ProcessIds(processName));
                Type type = Type.GetTypeFromProgID(progId, true);
                app._app = Activator.CreateInstance(type);
                foreach (int id in ProcessIds(processName))
                {
                    if (!before.Contains(id))
                    {
                        app._processId = id;
                        app._ownProcess = true;
                    }
                }

                TrySet(app._app, "DisplayAlerts", kind == DocumentApp.Excel ? (object)false : kind == DocumentApp.Word ? (object)0 : (object)1);
                TrySet(app._app, "AutomationSecurity", 3); // msoAutomationSecurityForceDisable: no macros
                if (kind != DocumentApp.PowerPoint)
                    TrySet(app._app, "Visible", false); // PowerPoint refuses to hide its main window
                if (kind == DocumentApp.Excel)
                {
                    TrySet(app._app, "ScreenUpdating", false);
                    TrySet(app._app, "AskToUpdateLinks", false);
                }

                return app;
            }

            public void ExportWord(string path, string output)
            {
                object documents = Get(_app, "Documents");
                object doc = null;
                try
                {
                    doc = Call(documents, "Open",
                        new[] { "FileName", "ConfirmConversions", "ReadOnly", "AddToRecentFiles", "PasswordDocument", "Revert", "Visible", "NoEncodingDialog" },
                        new object[] { path, false, true, false, NoPassword, false, false, true });
                    // ExportAsFixedFormat(OutputFileName, wdExportFormatPDF = 17, OpenAfterExport, wdExportOptimizeForPrint = 0, ...).
                    Call(doc, "ExportAsFixedFormat",
                        new[] { "OutputFileName", "ExportFormat", "OpenAfterExport", "OptimizeFor", "Range", "Item", "IncludeDocProps", "KeepIRM", "CreateBookmarks", "DocStructureTags", "BitmapMissingFonts", "UseISO19005_1" },
                        new object[] { output, 17, false, 0, 0, 0, true, true, 0, false, true, false });
                }
                finally
                {
                    if (doc != null)
                    {
                        TryCall(doc, "Close", new[] { "SaveChanges" }, new object[] { 0 });
                        Release(doc);
                    }

                    Release(documents);
                }
            }

            public void ExportExcel(string path, string output)
            {
                object books = Get(_app, "Workbooks");
                object book = null;
                try
                {
                    book = Call(books, "Open",
                        new[] { "Filename", "UpdateLinks", "ReadOnly", "Password", "IgnoreReadOnlyRecommended", "Notify", "AddToMru" },
                        new object[] { path, 0, true, NoPassword, true, false, false });
                    FitWideTables(book);
                    // ExportAsFixedFormat(xlTypePDF = 0, Filename, xlQualityStandard = 0, IncludeDocProperties, IgnorePrintAreas, ...).
                    Call(book, "ExportAsFixedFormat",
                        new[] { "Type", "Filename", "Quality", "IncludeDocProperties", "IgnorePrintAreas", "OpenAfterPublish" },
                        new object[] { 0, output, 0, true, false, false });
                }
                finally
                {
                    if (book != null)
                    {
                        TryCall(book, "Close", new[] { "SaveChanges" }, new object[] { false });
                        Release(book);
                    }

                    Release(books);
                }
            }

            public void ExportPowerPoint(string path, string output)
            {
                object presentations = Get(_app, "Presentations");
                object presentation = null;
                try
                {
                    // ReadOnly = msoTrue (-1), Untitled = msoFalse, WithWindow = msoFalse: nothing appears on the screen.
                    presentation = Call(presentations, "Open", new[] { "FileName", "ReadOnly", "Untitled", "WithWindow" }, new object[] { path, -1, 0, 0 });
                    Call(presentation, "SaveAs", new[] { "FileName", "FileFormat" }, new object[] { output, 32 }); // ppSaveAsPDF
                }
                finally
                {
                    if (presentation != null)
                    {
                        TryCall(presentation, "Close", new string[0], new object[0]);
                        Release(presentation);
                    }

                    Release(presentations);
                }
            }

            /// <summary>
            /// Wide tables: a sheet printed at Excel's normal size (100%) whose columns do not fit across the page
            /// would come out cut into extra pages. It is turned to landscape and, when the columns still do not fit,
            /// shrunk to the width of the page (the rows keep flowing onto as many pages as needed). Sheets with
            /// their own scaling are left as they are. The workbook is open read-only and is never saved.
            /// </summary>
            private static void FitWideTables(object book)
            {
                object sheets = null;
                try
                {
                    sheets = Get(book, "Worksheets");
                    int count = System.Convert.ToInt32(Get(sheets, "Count"), CultureInfo.InvariantCulture);
                    for (int i = 1; i <= count; i++)
                    {
                        object sheet = null;
                        try
                        {
                            sheet = GetItem(sheets, i);
                            FitWideTable(sheet);
                        }
                        catch (Exception ex)
                        {
                            Log.Info("Excel: ajuste de tabela larga ignorado na planilha " + i + " (" + ex.GetBaseException().Message + ")");
                        }
                        finally
                        {
                            Release(sheet);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Info("Excel: ajuste de tabelas largas ignorado (" + ex.GetBaseException().Message + ")");
                }
                finally
                {
                    Release(sheets);
                }
            }

            private static void FitWideTable(object sheet)
            {
                const int xlSheetVisible = -1, xlLandscape = 2;
                if (System.Convert.ToInt32(Get(sheet, "Visible"), CultureInfo.InvariantCulture) != xlSheetVisible)
                    return; // hidden sheets are not printed

                object setup = Get(sheet, "PageSetup");
                object range = null;
                try
                {
                    object zoom = Get(setup, "Zoom");
                    if (zoom is bool || Number(zoom, 100) != 100)
                        return; // "fit to pages" or a scale chosen in the spreadsheet

                    string area = Get(setup, "PrintArea") as string;
                    range = string.IsNullOrEmpty(area) ? Get(sheet, "UsedRange") : GetItem(sheet, "Range", area);
                    double width = Number(Get(range, "Width"), 0);
                    if (width <= 0)
                        return;

                    double portrait, landscape;
                    PrintableWidths(setup, out portrait, out landscape);
                    bool isLandscape = System.Convert.ToInt32(Get(setup, "Orientation"), CultureInfo.InvariantCulture) == xlLandscape;
                    const double tolerance = 1.02; // Excel keeps columns that overflow by a hair on the page
                    if (width <= (isLandscape ? landscape : portrait) * tolerance)
                        return; // the columns fit

                    string name = Get(sheet, "Name") as string;
                    if (!isLandscape)
                        TrySet(setup, "Orientation", xlLandscape);
                    if (width <= landscape * tolerance)
                    {
                        Log.Info("Excel: tabela larga em \"" + name + "\": impressa em paisagem");
                        return;
                    }

                    TrySet(setup, "Zoom", false);
                    TrySet(setup, "FitToPagesWide", 1);
                    TrySet(setup, "FitToPagesTall", false);
                    Log.Info("Excel: tabela larga em \"" + name + "\": paisagem, colunas na largura da página");
                }
                finally
                {
                    Release(range);
                    Release(setup);
                }
            }

            /// <summary>Width available for the columns, in points, with the paper portrait and landscape.</summary>
            private static void PrintableWidths(object setup, out double portrait, out double landscape)
            {
                double paperWidth = 595.3, paperHeight = 841.9; // A4
                try
                {
                    switch (System.Convert.ToInt32(Get(setup, "PaperSize"), CultureInfo.InvariantCulture))
                    {
                        case 1: paperWidth = 612; paperHeight = 792; break; // Letter
                        case 5: paperWidth = 612; paperHeight = 1008; break; // Legal
                        case 8: paperWidth = 841.9; paperHeight = 1190.6; break; // A3
                        case 11: paperWidth = 419.5; paperHeight = 595.3; break; // A5
                    }
                }
                catch (Exception)
                {
                    // No printer to ask: A4.
                }

                double margins = Number(Get(setup, "LeftMargin"), 50) + Number(Get(setup, "RightMargin"), 50);
                portrait = paperWidth - margins;
                landscape = paperHeight - margins;
            }

            private static double Number(object value, double fallback)
            {
                try
                {
                    return value == null || value is bool ? fallback : System.Convert.ToDouble(value, CultureInfo.InvariantCulture);
                }
                catch (Exception)
                {
                    return fallback;
                }
            }

            /// <summary>Quits the program if MultiPrint started it.</summary>
            public void Close()
            {
                if (_app == null)
                    return;
                if (_ownProcess && !Killed)
                {
                    if (Name == "Word")
                        TryCall(_app, "Quit", new[] { "SaveChanges" }, new object[] { 0 });
                    else
                        TryCall(_app, "Quit", new string[0], new object[0]);
                }

                Release(_app);
                _app = null;
            }

            /// <summary>Ends a program that stopped answering (only one started by MultiPrint).</summary>
            public void Kill()
            {
                if (!_ownProcess || _processId == 0)
                    return;
                try
                {
                    using (Process process = Process.GetProcessById(_processId))
                    {
                        Killed = true;
                        Log.Info(Name + " não respondeu em " + TimeoutMilliseconds / 1000 + " s; encerrando o processo " + _processId);
                        process.Kill();
                    }
                }
                catch (Exception ex)
                {
                    Log.Error("Não foi possível encerrar o " + Name, ex);
                }
            }

            private static IEnumerable<int> ProcessIds(string name)
            {
                var ids = new List<int>();
                try
                {
                    foreach (Process process in Process.GetProcessesByName(name))
                    {
                        ids.Add(process.Id);
                        process.Dispose();
                    }
                }
                catch (Exception)
                {
                    // No list: the program will just not be closed at the end.
                }

                return ids;
            }
        }

        private static object Get(object target, string name)
        {
            return target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, null, CultureInfo.InvariantCulture);
        }

        /// <summary>A member of a collection (Item(1)) or a property with an argument (Range("A1:C3")).</summary>
        private static object GetItem(object target, object index)
        {
            return GetItem(target, "Item", index);
        }

        private static object GetItem(object target, string name, object argument)
        {
            try
            {
                return target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, new[] { argument }, CultureInfo.InvariantCulture);
            }
            catch (TargetInvocationException ex)
            {
                throw ex.InnerException ?? ex;
            }
        }

        private static void TrySet(object target, string name, object value)
        {
            try
            {
                target.GetType().InvokeMember(name, BindingFlags.SetProperty, null, target, new[] { value }, CultureInfo.InvariantCulture);
            }
            catch (Exception ex)
            {
                Log.Info("Office: " + name + " = " + value + " não aceito (" + ex.GetBaseException().Message + ")");
            }
        }

        private static object Call(object target, string name, string[] names, object[] args)
        {
            try
            {
                return target.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, target, args, null, CultureInfo.InvariantCulture, names);
            }
            catch (TargetInvocationException ex)
            {
                throw ex.InnerException ?? ex;
            }
        }

        private static void TryCall(object target, string name, string[] names, object[] args)
        {
            try
            {
                Call(target, name, names, args);
            }
            catch (Exception ex)
            {
                Log.Info("Office: " + name + " falhou (" + ex.GetBaseException().Message + ")");
            }
        }

        private static void Release(object com)
        {
            try
            {
                if (com != null && Marshal.IsComObject(com))
                    Marshal.ReleaseComObject(com);
            }
            catch (Exception)
            {
                // Already gone.
            }
        }

        // ------------------------------------------------------------------ LibreOffice (command line)

        private static string _libreOffice;
        private static bool _libreOfficeSearched;

        /// <summary>soffice.com (or soffice.exe) of an installed LibreOffice, or null.</summary>
        public static string FindLibreOffice()
        {
            if (_libreOfficeSearched)
                return _libreOffice;

            var folders = new List<string>();

            // A 64-bit LibreOffice registers in the 64-bit view, which a 32-bit process does not see by itself.
            try
            {
                string native = RegistryView.Bits64.GetString(NativeMethods.HKEY_LOCAL_MACHINE, @"SOFTWARE\LibreOffice\UNO\InstallPath", null);
                if (!string.IsNullOrEmpty(native))
                    folders.Add(native);
            }
            catch (Exception)
            {
                // Not readable: try the other places.
            }

            foreach (string key in new[] { @"SOFTWARE\LibreOffice\UNO\InstallPath", @"SOFTWARE\WOW6432Node\LibreOffice\UNO\InstallPath" })
            {
                try
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(key))
                    {
                        string value = k != null ? k.GetValue(null) as string : null;
                        if (!string.IsNullOrEmpty(value))
                            folders.Add(value);
                    }
                }
                catch (Exception)
                {
                    // Not readable: try the usual folders.
                }
            }

            foreach (string variable in new[] { "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)" })
            {
                string root = Environment.GetEnvironmentVariable(variable);
                if (!string.IsNullOrEmpty(root))
                    folders.Add(Path.Combine(Path.Combine(root, "LibreOffice"), "program"));
            }

            foreach (string folder in folders)
            {
                foreach (string file in new[] { "soffice.com", "soffice.exe" })
                {
                    try
                    {
                        string candidate = Path.Combine(folder, file);
                        if (File.Exists(candidate))
                        {
                            _libreOffice = candidate;
                            _libreOfficeSearched = true;
                            return candidate;
                        }
                    }
                    catch (ArgumentException)
                    {
                        // Odd registry value.
                    }
                }
            }

            _libreOfficeSearched = true;
            return null;
        }

        private void ConvertWithLibreOffice(string soffice, string path, string output)
        {
            // Its own profile, so that a LibreOffice window the user has open does not get in the way.
            string profile = new Uri(Path.Combine(Path.GetDirectoryName(_workFolder.TrimEnd('\\')), "libreoffice-perfil")).AbsoluteUri;
            string folder = Path.Combine(_workFolder, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var info = new ProcessStartInfo(soffice)
                {
                    Arguments = "-env:UserInstallation=" + profile + " --headless --invisible --nologo --norestore --nolockcheck --nodefault" +
                                " --convert-to pdf --outdir \"" + folder + "\" \"" + path + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };

                using (Process process = Process.Start(info))
                {
                    _libreOfficeRunning = process;
                    try
                    {
                        // Read the output in the background so that a full pipe never blocks LibreOffice.
                        process.OutputDataReceived += (s, e) => { };
                        process.ErrorDataReceived += (s, e) => { };
                        process.BeginOutputReadLine();
                        process.BeginErrorReadLine();
                        if (!process.WaitForExit(TimeoutMilliseconds))
                        {
                            try { process.Kill(); } catch (Exception) { }
                            throw new DocumentException("o LibreOffice não respondeu a tempo");
                        }
                    }
                    finally
                    {
                        _libreOfficeRunning = null;
                    }
                }

                string[] produced = Directory.GetFiles(folder, "*.pdf");
                if (produced.Length == 0)
                    throw new DocumentException("o LibreOffice não conseguiu converter o arquivo (protegido por senha ou danificado?)");
                File.Move(produced[0], output);
            }
            finally
            {
                try { Directory.Delete(folder, true); } catch (Exception) { }
            }
        }

        // ------------------------------------------------------------------ messages

        private static string Describe(Exception ex)
        {
            if (ex == null)
                return "a conversão para PDF falhou";
            var com = ex as COMException;
            string message = ex.GetBaseException().Message ?? string.Empty;
            if (message.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0 || message.IndexOf("senha", StringComparison.OrdinalIgnoreCase) >= 0)
                return "o documento está protegido por senha (abra-o e salve sem senha para imprimir)";
            if (com != null)
                return "o Office não conseguiu converter o arquivo: " + message.Trim();
            return "a conversão para PDF falhou: " + message.Trim();
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception)
            {
                // Removed with the work folder at exit.
            }
        }
    }
}
