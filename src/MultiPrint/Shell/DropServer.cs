using System;
using System.Runtime.InteropServices;
using MultiPrint.Native;

namespace MultiPrint.Shell
{
    /// <summary>
    /// The local COM server behind "Imprimir com MultiPrint" (the "DropTarget" verb method): Explorer creates the
    /// drop target through the class factory and calls Drop once, with a data object holding EVERY selected item.
    /// Both objects are <see cref="NativeComObject"/>s. They serve the apartment of the thread that calls
    /// <see cref="Register"/>: on the UI thread, Explorer's calls arrive through its message loop, one at a time,
    /// and so do the paths handed to the receiver.
    /// Windows only accepts this server from a 32-bit process: it runs in MultiPrint.Menu.exe (see <see cref="ComServer"/>).
    /// </summary>
    internal sealed class DropServer
    {
        private const int S_OK = 0;
        private const int E_POINTER = unchecked((int)0x80004003);
        private const int CLASS_E_NOAGGREGATION = unchecked((int)0x80040110);
        private static readonly Guid IID_IClassFactory = new Guid("00000001-0000-0000-C000-000000000046");
        private static readonly Guid IID_IDropTarget = new Guid("00000122-0000-0000-C000-000000000046");

        // IClassFactory, after IUnknown
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateInstanceMethod(IntPtr self, IntPtr outer, IntPtr iid, IntPtr result);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int LockServerMethod(IntPtr self, int doLock);

        // IDropTarget, after IUnknown. POINTL travels by value: 8 bytes, x in the low half (like WinForms' long pt).
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int DataMethod(IntPtr self, IntPtr data, int keys, long point, IntPtr effect); // DragEnter, Drop

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int DragOverMethod(IntPtr self, int keys, long point, IntPtr effect);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int DragLeaveMethod(IntPtr self);

        private readonly Guid _clsid;
        private readonly Action<string> _log;
        private readonly Action<string[]> _received;
        private readonly NativeComObject _factory;
        private readonly NativeComObject _target;
        private uint _cookie;

        /// <param name="clsid">The class Explorer creates (DropTarget\Clsid of the verb).</param>
        /// <param name="log">Where to write what Explorer does.</param>
        /// <param name="received">Gets the paths of each drop, on the thread that registered.</param>
        public DropServer(Guid clsid, Action<string> log, Action<string[]> received)
        {
            _clsid = clsid;
            _log = log;
            _received = received;
            _target = new NativeComObject(IID_IDropTarget,
                new DataMethod(DragEnter), new DragOverMethod(DragOver), new DragLeaveMethod(DragLeave), new DataMethod(Drop));
            _factory = new NativeComObject(IID_IClassFactory,
                new CreateInstanceMethod(CreateInstance), new LockServerMethod(LockServer));
        }

        /// <summary>
        /// Offers the class to COM (CLSCTX_LOCAL_SERVER, REGCLS_SINGLEUSE: once Explorer has it, the next click starts a
        /// new server). Returns the HRESULT.
        /// </summary>
        public int Register()
        {
            if (_cookie != 0)
                return S_OK;
            Guid clsid = _clsid;
            uint cookie;
            int hr = NativeMethods.CoRegisterClassObject(ref clsid, _factory.Pointer, NativeMethods.CLSCTX_LOCAL_SERVER,
                NativeMethods.REGCLS_SINGLEUSE, out cookie);
            if (hr >= 0)
                _cookie = cookie;
            return hr;
        }

        public void Revoke()
        {
            if (_cookie == 0)
                return;
            NativeMethods.CoRevokeClassObject(_cookie);
            _cookie = 0;
        }

        private void Write(string message)
        {
            try
            {
                _log(message);
            }
            catch (Exception)
            {
            }
        }

        // ------------------------------------------------------------------ IClassFactory

        private int CreateInstance(IntPtr self, IntPtr outer, IntPtr iid, IntPtr result)
        {
            try
            {
                if (result == IntPtr.Zero)
                    return E_POINTER;
                Marshal.WriteIntPtr(result, IntPtr.Zero);
                if (outer != IntPtr.Zero)
                    return CLASS_E_NOAGGREGATION;
                int hr = _target.QueryInterface(iid, result);
                Write("Menu de contexto: o Explorador pediu " + (iid == IntPtr.Zero ? "?" : NativeComObject.ReadGuid(iid).ToString("B").ToUpperInvariant()) +
                      " (0x" + hr.ToString("X8") + ")");
                return hr;
            }
            catch (Exception ex)
            {
                Write("Menu de contexto: falha ao criar o alvo: " + ex);
                return Marshal.GetHRForException(ex);
            }
        }

        private int LockServer(IntPtr self, int doLock)
        {
            return S_OK;
        }

        // ------------------------------------------------------------------ IDropTarget

        private int DragEnter(IntPtr self, IntPtr data, int keys, long point, IntPtr effect)
        {
            // pdwEffect stays as Explorer sent it: the verb accepts the drop, and an effect of none would make
            // Explorer call DragLeave instead of Drop.
            try
            {
                Write("Menu de contexto: DragEnter (efeito " + (effect == IntPtr.Zero ? "?" : Marshal.ReadInt32(effect).ToString()) +
                      ", teclas " + keys + ")");
            }
            catch (Exception)
            {
            }

            return S_OK;
        }

        private int DragOver(IntPtr self, int keys, long point, IntPtr effect)
        {
            return S_OK;
        }

        private int DragLeave(IntPtr self)
        {
            Write("Menu de contexto: DragLeave (o Explorador desistiu de entregar os arquivos)");
            return S_OK;
        }

        private int Drop(IntPtr self, IntPtr data, int keys, long point, IntPtr effect)
        {
            try
            {
                string[] paths = ReadPaths(data);
                Write("Menu de contexto: " + paths.Length + " item(ns) recebido(s)");
                if (paths.Length > 0)
                    _received(paths);
            }
            catch (Exception ex)
            {
                Write("Menu de contexto: falha ao receber os arquivos: " + ex);
            }

            try
            {
                if (effect != IntPtr.Zero)
                    Marshal.WriteInt32(effect, 0); // DROPEFFECT_NONE: nothing was moved or copied
            }
            catch (Exception)
            {
            }

            return S_OK;
        }

        /// <summary>The paths in Explorer's data object (a proxy to Explorer's own object).</summary>
        private static string[] ReadPaths(IntPtr data)
        {
            if (data == IntPtr.Zero)
                return new string[0];
            object wrapper = Marshal.GetObjectForIUnknown(data);
            try
            {
                return ComServer.GetPaths(wrapper as System.Runtime.InteropServices.ComTypes.IDataObject);
            }
            finally
            {
                Marshal.ReleaseComObject(wrapper);
            }
        }
    }
}
