using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using MultiPrint.Shell;

namespace MultiPrint.SmokeTest
{
    /// <summary>
    /// Ways of serving a drop target from a local COM server, to see which ones Windows activates
    /// (tools/tests/com-experimento.ps1 registers <see cref="Clsid"/> with each mode in turn).
    ///   --com-server mode log: the server (started by COM with -Embedding appended)
    ///     manual: MultiPrint's DropServer (hand-made COM objects) on the main STA thread, then a window
    ///     manual-as32: the same, registered with CLSCTX_ACTIVATE_32_BIT_SERVER (an AnyCPU exe is a 32-bit image
    ///       that runs as a 64-bit process: does DCOM wait for a 32-bit server?)
    ///     sta: a .NET class factory on the main STA thread, then a window and its message loop (MultiPrint up to 1.1.0)
    ///     sta-suspended: the same, with REGCLS_SUSPENDED and CoResumeClassObjects
    ///     sta-noform: registered on the main STA thread, message loop without a window
    ///     mta: registered on a separate MTA thread; the main thread runs the window
    ///   --com-client seconds file...: creates the drop target (giving up after the seconds) and drops the files
    ///   --com-client-multiprint seconds file...: the same with MultiPrint's own drop target
    /// </summary>
    internal static class ComServerExperiment
    {
        public static readonly Guid Clsid = new Guid("6B1E6F0E-5A47-4C3B-9C1D-2E1F4A9B7C10");

        private const uint CLSCTX_LOCAL_SERVER = 4;
        private const uint CLSCTX_ACTIVATE_32_BIT_SERVER = 0x40000;
        private const uint REGCLS_MULTIPLEUSE = 1;
        private const uint REGCLS_SUSPENDED = 4;
        private const uint COINIT_MULTITHREADED = 0;

        [DllImport("ole32.dll")]
        private static extern int CoRegisterClassObject([In] ref Guid clsid, [MarshalAs(UnmanagedType.IUnknown)] object unknown,
            uint context, uint flags, out uint cookie);

        [DllImport("ole32.dll")]
        private static extern int CoResumeClassObjects();

        [DllImport("ole32.dll")]
        private static extern int CoInitializeEx(IntPtr reserved, uint init);

        [DllImport("ole32.dll")]
        private static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, out IntPtr result);

        private static string _log;
        private static DropServer _manual; // its native entry points must outlive the message loop
        private static readonly object LogSync = new object();
        private static readonly DateTime Started = DateTime.Now;

        internal static void Write(string message)
        {
            try
            {
                string line = string.Format("{0:HH:mm:ss.fff} +{1:0.0}s [{2} {3}] {4}", DateTime.Now, (DateTime.Now - Started).TotalSeconds,
                    Thread.CurrentThread.ManagedThreadId, Thread.CurrentThread.GetApartmentState(), message);
                lock (LogSync)
                    File.AppendAllText(_log, line + Environment.NewLine);
            }
            catch (Exception)
            {
            }
        }

        public static int RunServer(string mode, string log)
        {
            _log = log;
            Write("servidor " + mode + " (processo de " + (IntPtr.Size * 8) + " bits), argumentos: " + string.Join(" ", Environment.GetCommandLineArgs()));
            var form = new Form { Text = "Servidor COM de teste (" + mode + ")", Width = 420, Height = 160 };
            try
            {
                switch (mode)
                {
                    case "manual":
                    case "manual-as32":
                        _manual = new DropServer(Clsid, Write, files => Write("Drop: " + files.Length + " arquivo(s): " + string.Join(" | ", files)));
                        uint context = CLSCTX_LOCAL_SERVER | (mode == "manual-as32" ? CLSCTX_ACTIVATE_32_BIT_SERVER : 0);
                        Write("CoRegisterClassObject 0x" + context.ToString("X") + ": 0x" + _manual.Register(context).ToString("X8"));
                        Application.Run(form);
                        break;
                    case "sta":
                        Register(REGCLS_MULTIPLEUSE);
                        Application.Run(form);
                        break;
                    case "sta-suspended":
                        Register(REGCLS_MULTIPLEUSE | REGCLS_SUSPENDED);
                        Write("CoResumeClassObjects: 0x" + CoResumeClassObjects().ToString("X8"));
                        Application.Run(form);
                        break;
                    case "sta-noform":
                        Register(REGCLS_MULTIPLEUSE);
                        var timer = new System.Windows.Forms.Timer { Interval = 60000 };
                        timer.Tick += (s, e) => Application.ExitThread();
                        timer.Start();
                        Application.Run();
                        break;
                    case "mta":
                        var registered = new ManualResetEvent(false);
                        var thread = new Thread(() =>
                        {
                            Write("CoInitializeEx(MTA): 0x" + CoInitializeEx(IntPtr.Zero, COINIT_MULTITHREADED).ToString("X8"));
                            Register(REGCLS_MULTIPLEUSE);
                            registered.Set();
                            Thread.Sleep(Timeout.Infinite);
                        }) { IsBackground = true };
                        thread.SetApartmentState(ApartmentState.MTA);
                        thread.Start();
                        registered.WaitOne(10000, false);
                        Application.Run(form);
                        break;
                    default:
                        Write("modo desconhecido");
                        return 2;
                }
            }
            catch (Exception ex)
            {
                Write("erro: " + ex);
            }

            Write("fim");
            return 0;
        }

        private static void Register(uint flags)
        {
            Guid clsid = Clsid;
            uint cookie;
            int hr = CoRegisterClassObject(ref clsid, new ExperimentFactory(), CLSCTX_LOCAL_SERVER, flags, out cookie);
            Write("CoRegisterClassObject: 0x" + hr.ToString("X8"));
        }

        public static int RunClient(Guid server, int seconds, string[] files)
        {
            int result = 1;
            var thread = new Thread(() =>
            {
                Guid clsid = server;
                Guid iid = typeof(IOleDropTarget).GUID;
                DateTime start = DateTime.Now;
                IntPtr pointer;
                int hr = CoCreateInstance(ref clsid, IntPtr.Zero, CLSCTX_LOCAL_SERVER, ref iid, out pointer);
                Console.WriteLine("cliente: CoCreateInstance 0x" + hr.ToString("X8") + " em " + (DateTime.Now - start).TotalSeconds.ToString("0.0") + " s");
                if (hr < 0)
                    return;
                object instance = Marshal.GetObjectForIUnknown(pointer);
                Marshal.Release(pointer);
                var target = (IOleDropTarget)instance;
                var data = new FileDropDataObject(files);
                var point = new POINTL();
                int effect = 7;
                hr = target.DragEnter(data, 0, point, ref effect);
                Console.WriteLine("cliente: DragEnter 0x" + hr.ToString("X8") + ", efeito " + effect);
                effect = 7;
                hr = target.Drop(data, 0, point, ref effect);
                Console.WriteLine("cliente: Drop 0x" + hr.ToString("X8"));
                Marshal.ReleaseComObject(instance);
                result = hr == 0 ? 0 : 1;
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!thread.Join(seconds * 1000))
                Console.WriteLine("cliente: sem resposta em " + seconds + " s");
            return result;
        }
    }

    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    internal sealed class ExperimentFactory : IClassFactory
    {
        public int CreateInstance(IntPtr outer, ref Guid riid, out IntPtr result)
        {
            ComServerExperiment.Write("CreateInstance " + riid.ToString("B"));
            result = IntPtr.Zero;
            IntPtr unknown = Marshal.GetIUnknownForObject(new ExperimentDropTarget());
            try
            {
                return Marshal.QueryInterface(unknown, ref riid, out result);
            }
            finally
            {
                Marshal.Release(unknown);
            }
        }

        public int LockServer(bool locked)
        {
            ComServerExperiment.Write("LockServer " + locked);
            return 0;
        }
    }

    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    internal sealed class ExperimentDropTarget : IOleDropTarget
    {
        public int DragEnter(System.Runtime.InteropServices.ComTypes.IDataObject data, int keys, POINTL pt, ref int effect)
        {
            ComServerExperiment.Write("DragEnter efeito " + effect);
            return 0;
        }

        public int DragOver(int keys, POINTL pt, ref int effect)
        {
            return 0;
        }

        public int DragLeave()
        {
            ComServerExperiment.Write("DragLeave");
            return 0;
        }

        public int Drop(System.Runtime.InteropServices.ComTypes.IDataObject data, int keys, POINTL pt, ref int effect)
        {
            string[] paths = ComServer.GetPaths(data);
            ComServerExperiment.Write("Drop: " + paths.Length + " arquivo(s): " + string.Join(" | ", paths));
            effect = 0;
            return 0;
        }
    }
}
