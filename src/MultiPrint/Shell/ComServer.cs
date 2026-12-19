using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using MultiPrint.Core;
using MultiPrint.Native;
using IDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace MultiPrint.Shell
{
    /// <summary>
    /// The COM server behind "Imprimir com MultiPrint" (the "DropTarget" verb method). It runs in
    /// MultiPrint.Menu.exe, which Windows starts with -Embedding: Explorer creates our drop target and calls Drop once,
    /// with a data object holding EVERY selected item (see <see cref="DropServer"/>), and the paths go to
    /// MultiPrint.exe, to the window already open or to a new one, with no limit on the number of files.
    ///
    /// Why a separate 32-bit file: MultiPrint.exe is "Any CPU" (a 64-bit process on 64-bit Windows), and Windows never
    /// accepted the class from it: it started MultiPrint.exe -Embedding, logged "did not register with DCOM within the
    /// required timeout" (System event 10010), Explorer gave up after two minutes and MultiPrint 1.1.0 opened with an
    /// empty list. From a 32-bit process, registered in the 32-bit registry view, the class is accepted at once
    /// (.github/workflows/menu-de-contexto.yml, on Windows). MultiPrint.exe itself stays 64-bit: 32-bit programs print
    /// through splwow64.exe, and there "Microsoft Print to PDF" left empty files (.github/workflows/build.yml).
    /// MultiPrint.Menu.exe is MultiPrint.exe marked 32-bit by the build (see MultiPrint.csproj).
    /// </summary>
    internal static class ComServer
    {
        public static readonly Guid DropTargetClsid = new Guid("EFF368F1-A3B1-468B-9BAF-F7EF89B413C7");

        /// <summary>The server's file, next to MultiPrint.exe.</summary>
        public const string FileName = "MultiPrint.Menu.exe";

        private const string MainFileName = "MultiPrint.exe";

        /// <summary>"MultiPrint.exe --lista file": the paths, one per line (see <see cref="WriteList"/>).</summary>
        public const string ListSwitch = "--lista";

        private const string ListPrefix = "MultiPrint-lista-";

        /// <summary>Explorer itself gives up after about two minutes.</summary>
        private const int GiveUpSeconds = 120;

        private static int _drops;
        private static int _delivered;

        /// <summary>MultiPrint.Menu.exe in the folder of <paramref name="exe"/>.</summary>
        public static string ServerPathFor(string exe)
        {
            return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(exe)), FileName);
        }

        /// <summary>MultiPrint.exe in the folder of <paramref name="exe"/>.</summary>
        public static string MainPathFor(string exe)
        {
            return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(exe)), MainFileName);
        }

        /// <summary>True when <paramref name="exe"/> is MultiPrint.Menu.exe.</summary>
        public static bool IsServerFile(string exe)
        {
            return string.Equals(Path.GetFileName(exe), FileName, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The whole life of MultiPrint.Menu.exe -Embedding: offer the class, receive Explorer's drop, hand the paths
        /// over to MultiPrint.exe and leave. A new process serves each click (REGCLS_SINGLEUSE).
        /// </summary>
        public static int Run()
        {
            Log.Info("Iniciado pelo menu de contexto; .NET " + Environment.Version + (IntPtr.Size == 8 ? " 64 bits" : " 32 bits") +
                     "; Windows " + Environment.OSVersion.Version);
            var server = new DropServer(DropTargetClsid, Log.Info, Received);
            int hr = server.Register();
            if (hr < 0)
            {
                Log.Info("CoRegisterClassObject falhou: 0x" + hr.ToString("X8"));
                return 1;
            }

            Log.Info("Servidor do menu de contexto pronto " + SinceStart() + " depois do início");
            DateTime started = DateTime.Now;
            using (var timer = new System.Windows.Forms.Timer { Interval = 100 })
            {
                timer.Tick += delegate
                {
                    int drops = Thread.VolatileRead(ref _drops);
                    bool finished = drops > 0 && Thread.VolatileRead(ref _delivered) == drops;
                    if (finished || (drops == 0 && (DateTime.Now - started).TotalSeconds > GiveUpSeconds))
                    {
                        timer.Stop();
                        Application.ExitThread();
                    }
                };
                timer.Start();
                Application.Run(); // the drop target serves this thread: Explorer's calls come through this loop
            }

            server.Revoke();
            if (_drops == 0)
                Log.Info("Menu de contexto: nenhum arquivo chegou em " + GiveUpSeconds + " s");
            return 0;
        }

        /// <summary>From Drop, on the server's thread: the paths are handed over on another thread, so Drop returns at once.</summary>
        private static void Received(string[] paths)
        {
            Interlocked.Increment(ref _drops);
            var thread = new Thread(delegate()
            {
                try
                {
                    Deliver(paths);
                }
                finally
                {
                    Interlocked.Increment(ref _delivered);
                }
            });
            thread.Name = "Entrega ao MultiPrint";
            thread.Start();
        }

        private static void Deliver(string[] paths)
        {
            // Explorer lets the server come to the front; pass that on to MultiPrint.exe, which shows the files.
            try { NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY); } catch (Exception) { }

            if (SingleInstance.IsRunning())
            {
                if (SingleInstance.SendToRunning(paths, 10000))
                {
                    Log.Info("Menu de contexto: " + paths.Length + " caminho(s) entregue(s) à janela aberta do MultiPrint");
                    return;
                }

                Log.Info("Menu de contexto: a janela aberta do MultiPrint não respondeu; abrindo outra");
            }

            string main = MainPathFor(Application.ExecutablePath);
            try
            {
                string list = WriteList(paths);
                var start = new ProcessStartInfo(main, ListSwitch + " " + Quote(list))
                {
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(main),
                };
                using (Process.Start(start))
                {
                }

                Log.Info("Menu de contexto: MultiPrint aberto com " + paths.Length + " caminho(s)");
            }
            catch (Exception ex)
            {
                Log.Error("Menu de contexto: falha ao abrir " + main, ex);
                MessageBox.Show("Não foi possível abrir o MultiPrint:\n" + ex.Message, "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// MultiPrint.Menu.exe opened by hand (not by Windows): MultiPrint.exe does the work, with the same arguments,
        /// so that printing never runs in the 32-bit copy.
        /// </summary>
        public static int OpenMainProgram(string[] args)
        {
            string main = MainPathFor(Application.ExecutablePath);
            try
            {
                var arguments = new StringBuilder();
                foreach (string arg in args)
                    arguments.Append(arguments.Length > 0 ? " " : string.Empty).Append(Quote(arg));
                var start = new ProcessStartInfo(main, arguments.ToString()) { UseShellExecute = false, WorkingDirectory = Environment.CurrentDirectory };
                using (Process process = Process.Start(start))
                {
                    if (args.Length > 0 && (args[0] == "--register" || args[0] == "--unregister"))
                    {
                        process.WaitForExit();
                        return process.ExitCode;
                    }
                }

                return 0;
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao abrir " + main, ex);
                MessageBox.Show("Não foi possível abrir o MultiPrint:\n" + ex.Message, "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        /// <summary>The paths, one per line, in a new file of the temporary folder: no command line is long enough for them all.</summary>
        internal static string WriteList(string[] paths)
        {
            string file = Path.Combine(Path.GetTempPath(), ListPrefix + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllLines(file, paths, new UTF8Encoding(false));
            return file;
        }

        /// <summary>
        /// The paths of a list file (one per line, as <see cref="WriteList"/> writes them), or null when it cannot be
        /// read. A list written by <see cref="WriteList"/> is deleted once read.
        /// </summary>
        internal static string[] ReadList(string file)
        {
            string[] lines;
            try
            {
                lines = File.ReadAllLines(file, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Log.Info("Lista de arquivos ilegível: " + file + " (" + ex.Message + ")");
                return null;
            }

            string name = Path.GetFileName(file);
            if (name.StartsWith(ListPrefix, StringComparison.OrdinalIgnoreCase) && name.Length == ListPrefix.Length + 32 + 4 &&
                name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(file); } catch (Exception) { }
            }

            var paths = new List<string>(lines.Length);
            foreach (string line in lines)
            {
                string path = line.Trim();
                if (path.Length > 0)
                    paths.Add(path);
            }

            return paths.ToArray();
        }

        /// <summary>One argument for a command line, in quotes (the backslashes before the closing quote doubled).</summary>
        internal static string Quote(string argument)
        {
            int backslashes = 0;
            for (int i = argument.Length - 1; i >= 0 && argument[i] == '\\'; i--)
                backslashes++;
            return "\"" + argument + new string('\\', backslashes) + "\"";
        }

        /// <summary>"1,2 s": time since this process started, for the log.</summary>
        internal static string SinceStart()
        {
            try
            {
                TimeSpan elapsed = DateTime.Now - Process.GetCurrentProcess().StartTime;
                return elapsed.TotalSeconds.ToString("0.0") + " s";
            }
            catch (Exception)
            {
                return "?";
            }
        }

        /// <summary>"0x80004005 Unspecified error": HRESULT and message of a COM failure, for the log.</summary>
        internal static string Describe(Exception ex)
        {
            if (ex == null)
                return "?";
            return "0x" + Marshal.GetHRForException(ex).ToString("X8") + " " + ex.Message;
        }

        /// <summary>Reads CF_HDROP, or the shell ID list when CF_HDROP is not offered.</summary>
        internal static string[] GetPaths(IDataObject data)
        {
            if (data == null)
                return new string[0];

            string[] paths = TryHDrop(data);
            if (paths != null && paths.Length > 0)
                return paths;

            paths = TryShellIdList(data);
            return paths ?? new string[0];
        }

        private static string[] TryHDrop(IDataObject data)
        {
            var format = new FORMATETC
            {
                cfFormat = 15, // CF_HDROP
                ptd = IntPtr.Zero,
                dwAspect = DVASPECT.DVASPECT_CONTENT,
                lindex = -1,
                tymed = TYMED.TYMED_HGLOBAL,
            };

            STGMEDIUM medium;
            try
            {
                data.GetData(ref format, out medium);
            }
            catch (Exception ex)
            {
                Log.Info("Menu de contexto: CF_HDROP indisponível (" + Describe(ex) + ")");
                return null;
            }

            try
            {
                IntPtr hDrop = medium.unionmember;
                if (hDrop == IntPtr.Zero)
                    return null;
                int count = NativeMethods.DragQueryFileW(hDrop, 0xFFFFFFFF, null, 0);
                var result = new List<string>(Math.Max(0, count));
                for (uint i = 0; i < count; i++)
                {
                    int length = NativeMethods.DragQueryFileW(hDrop, i, null, 0);
                    if (length <= 0)
                        continue;
                    var sb = new StringBuilder(length + 1);
                    if (NativeMethods.DragQueryFileW(hDrop, i, sb, sb.Capacity) > 0)
                        result.Add(sb.ToString());
                }

                return result.ToArray();
            }
            finally
            {
                NativeMethods.ReleaseStgMedium(ref medium);
            }
        }

        private static string[] TryShellIdList(IDataObject data)
        {
            short cf = (short)System.Windows.Forms.DataFormats.GetFormat("Shell IDList Array").Id;
            var format = new FORMATETC
            {
                cfFormat = cf,
                ptd = IntPtr.Zero,
                dwAspect = DVASPECT.DVASPECT_CONTENT,
                lindex = -1,
                tymed = TYMED.TYMED_HGLOBAL,
            };

            STGMEDIUM medium;
            try
            {
                data.GetData(ref format, out medium);
            }
            catch (Exception ex)
            {
                Log.Info("Menu de contexto: lista de itens do Explorador indisponível (" + Describe(ex) + ")");
                return null;
            }

            try
            {
                IntPtr cida = NativeMethods.GlobalLock(medium.unionmember);
                if (cida == IntPtr.Zero)
                    return null;
                try
                {
                    // CIDA: UINT cidl; UINT aoffset[cidl + 1]; the first offset is the parent folder.
                    int count = Marshal.ReadInt32(cida);
                    IntPtr parent = new IntPtr(cida.ToInt64() + Marshal.ReadInt32(cida, 4));
                    var result = new List<string>();
                    for (int i = 1; i <= count; i++)
                    {
                        IntPtr child = new IntPtr(cida.ToInt64() + Marshal.ReadInt32(cida, 4 + i * 4));
                        IntPtr full = NativeMethods.ILCombine(parent, child);
                        if (full == IntPtr.Zero)
                            continue;
                        try
                        {
                            var sb = new StringBuilder(1024);
                            if (NativeMethods.SHGetPathFromIDListW(full, sb) && sb.Length > 0)
                                result.Add(sb.ToString());
                        }
                        finally
                        {
                            NativeMethods.ILFree(full);
                        }
                    }

                    return result.ToArray();
                }
                finally
                {
                    NativeMethods.GlobalUnlock(medium.unionmember);
                }
            }
            finally
            {
                NativeMethods.ReleaseStgMedium(ref medium);
            }
        }
    }
}
