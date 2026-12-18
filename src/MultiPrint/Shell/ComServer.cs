using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using MultiPrint.Core;
using MultiPrint.Native;

namespace MultiPrint.Shell
{
    [ComImport]
    [Guid("00000001-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IClassFactory
    {
        [PreserveSig]
        int CreateInstance(IntPtr pUnkOuter, ref Guid riid, out IntPtr ppvObject);

        [PreserveSig]
        int LockServer([MarshalAs(UnmanagedType.Bool)] bool fLock);
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct POINTL
    {
        public int x;
        public int y;
    }

    /// <summary>OLE IDropTarget (the WinForms one is internal).</summary>
    [ComImport]
    [Guid("00000122-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IOleDropTarget
    {
        [PreserveSig]
        int DragEnter([In, MarshalAs(UnmanagedType.Interface)] IDataObject pDataObj, int grfKeyState, POINTL pt, ref int pdwEffect);

        [PreserveSig]
        int DragOver(int grfKeyState, POINTL pt, ref int pdwEffect);

        [PreserveSig]
        int DragLeave();

        [PreserveSig]
        int Drop([In, MarshalAs(UnmanagedType.Interface)] IDataObject pDataObj, int grfKeyState, POINTL pt, ref int pdwEffect);
    }

    /// <summary>
    /// Out-of-process COM server behind the Explorer context-menu verb ("DropTarget" verb method).
    /// Explorer creates our drop target and calls Drop once with a data object holding EVERY selected item,
    /// so any number of files arrives in a single, already running MultiPrint window.
    /// </summary>
    internal static class ComServer
    {
        public static readonly Guid DropTargetClsid = new Guid("EFF368F1-A3B1-468B-9BAF-F7EF89B413C7");

        private static uint _cookie;
        private static DropTargetFactory _factory;
        private static Action<string[]> _receiver;
        private static readonly List<string[]> Waiting = new List<string[]>();

        public static bool IsRegistered { get { return _cookie != 0; } }

        /// <summary>
        /// Who gets the dropped paths, on the UI thread (the STA that registered the class object). Files that
        /// arrived before (the server is registered before the window exists) are handed over at once.
        /// </summary>
        public static void SetReceiver(Action<string[]> receiver)
        {
            _receiver = receiver;
            if (receiver == null || Waiting.Count == 0)
                return;
            string[][] waiting = Waiting.ToArray();
            Waiting.Clear();
            foreach (string[] files in waiting)
                receiver(files);
        }

        public static void Register()
        {
            if (_cookie != 0)
                return;
            try
            {
                _factory = new DropTargetFactory();
                Guid clsid = DropTargetClsid;
                int hr = NativeMethods.CoRegisterClassObject(ref clsid, _factory, NativeMethods.CLSCTX_LOCAL_SERVER,
                    NativeMethods.REGCLS_MULTIPLEUSE, out _cookie);
                if (hr < 0)
                {
                    _cookie = 0;
                    Log.Info("CoRegisterClassObject falhou: 0x" + hr.ToString("X8"));
                }
                else
                {
                    Log.Info("Servidor do menu de contexto pronto " + SinceStart() + " depois do início");
                }
            }
            catch (Exception ex)
            {
                _cookie = 0;
                Log.Error("Falha ao registrar o servidor COM", ex);
            }
        }

        /// <summary>"1,2 s": time since this process started, for the log.</summary>
        internal static string SinceStart()
        {
            try
            {
                TimeSpan elapsed = DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime;
                return elapsed.TotalSeconds.ToString("0.0") + " s";
            }
            catch (Exception)
            {
                return "?";
            }
        }

        public static void Revoke()
        {
            if (_cookie == 0)
                return;
            NativeMethods.CoRevokeClassObject(_cookie);
            _cookie = 0;
        }

        internal static void RaiseFilesReceived(string[] files)
        {
            if (files == null || files.Length == 0)
                return;
            Action<string[]> receiver = _receiver;
            if (receiver != null)
                receiver(files);
            else
                Waiting.Add(files);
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

    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    internal sealed class DropTargetFactory : IClassFactory
    {
        private const int CLASS_E_NOAGGREGATION = unchecked((int)0x80040110);

        public int CreateInstance(IntPtr pUnkOuter, ref Guid riid, out IntPtr ppvObject)
        {
            ppvObject = IntPtr.Zero;
            if (pUnkOuter != IntPtr.Zero)
                return CLASS_E_NOAGGREGATION;

            var target = new ShellDropTarget();
            IntPtr unknown = Marshal.GetIUnknownForObject(target);
            try
            {
                int hr = Marshal.QueryInterface(unknown, ref riid, out ppvObject);
                Log.Info("Menu de contexto: o Explorador pediu " + riid.ToString("B").ToUpperInvariant() + " (0x" + hr.ToString("X8") + ")");
                return hr;
            }
            finally
            {
                Marshal.Release(unknown);
            }
        }

        public int LockServer(bool fLock)
        {
            return 0;
        }
    }

    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    internal sealed class ShellDropTarget : IOleDropTarget
    {
        private const int S_OK = 0;
        private const int DROPEFFECT_NONE = 0;

        public int DragEnter(IDataObject pDataObj, int grfKeyState, POINTL pt, ref int pdwEffect)
        {
            // Leave pdwEffect unchanged: the verb accepts whatever Explorer asks for.
            Log.Info("Menu de contexto: DragEnter (efeito " + pdwEffect + ", teclas " + grfKeyState + ")");
            return S_OK;
        }

        public int DragOver(int grfKeyState, POINTL pt, ref int pdwEffect)
        {
            return S_OK;
        }

        public int DragLeave()
        {
            Log.Info("Menu de contexto: DragLeave (o Explorador desistiu de entregar os arquivos)");
            return S_OK;
        }

        public int Drop(IDataObject pDataObj, int grfKeyState, POINTL pt, ref int pdwEffect)
        {
            try
            {
                string[] paths = ComServer.GetPaths(pDataObj);
                Log.Info("Menu de contexto: " + paths.Length + " item(ns) recebido(s)");
                ComServer.RaiseFilesReceived(paths);
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao receber os arquivos do Explorer", ex);
            }

            pdwEffect = DROPEFFECT_NONE; // nothing was moved or copied
            return S_OK;
        }
    }
}
