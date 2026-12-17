using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using MultiPrint.Shell;

namespace MultiPrint.SmokeTest
{
    /// <summary>
    /// Does what Explorer does for "Imprimir com MultiPrint": creates the registered drop target through COM
    /// (starting MultiPrint.exe -Embedding when it is not running) and drops the files on it.
    /// Usage: MultiPrint.SmokeTest.exe --com-drop file1.pdf [file2.pdf ...]
    /// </summary>
    internal static class ComDropTest
    {
        private const int CLSCTX_LOCAL_SERVER = 4;

        [DllImport("ole32.dll")]
        private static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, int context, ref Guid iid, out IntPtr result);

        public static int Run(string[] files)
        {
            Guid clsid = ComServer.DropTargetClsid;
            Guid iid = typeof(IOleDropTarget).GUID;
            DateTime start = DateTime.Now;
            IntPtr pointer;
            int created = CoCreateInstance(ref clsid, IntPtr.Zero, CLSCTX_LOCAL_SERVER, ref iid, out pointer);
            Console.WriteLine("COM: CoCreateInstance 0x" + created.ToString("X8") + " em " + (DateTime.Now - start).TotalSeconds.ToString("0.0") + " s");
            if (created < 0)
                return 1;
            object instance = Marshal.GetObjectForIUnknown(pointer);
            Marshal.Release(pointer);
            try
            {
                var target = (IOleDropTarget)instance;
                var data = new FileDropDataObject(files);
                var point = new POINTL();
                int effect = 1; // DROPEFFECT_COPY
                int hr = target.DragEnter(data, 0, point, ref effect);
                Console.WriteLine("DragEnter: 0x" + hr.ToString("X8") + ", efeito " + effect);
                effect = 1;
                hr = target.Drop(data, 0, point, ref effect);
                Console.WriteLine("Drop: 0x" + hr.ToString("X8") + ", efeito " + effect + ", " + files.Length + " arquivo(s)");
                return hr == 0 ? 0 : 1;
            }
            finally
            {
                Marshal.ReleaseComObject(instance);
            }
        }
    }

    /// <summary>Minimal data object offering CF_HDROP, like the one Explorer passes to drop targets.</summary>
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    public sealed class FileDropDataObject : IDataObject
    {
        private const short CF_HDROP = 15;
        private const int DV_E_FORMATETC = unchecked((int)0x80040064);
        private const int OLE_E_ADVISENOTSUPPORTED = unchecked((int)0x80040003);
        private readonly string[] _files;

        public FileDropDataObject(string[] files)
        {
            _files = files;
        }

        public void GetData(ref FORMATETC format, out STGMEDIUM medium)
        {
            if (format.cfFormat != CF_HDROP || (format.tymed & TYMED.TYMED_HGLOBAL) == 0)
                throw new COMException("formato não oferecido", DV_E_FORMATETC);
            medium = new STGMEDIUM { tymed = TYMED.TYMED_HGLOBAL, unionmember = CreateHDrop(_files), pUnkForRelease = null };
        }

        public int QueryGetData(ref FORMATETC format)
        {
            return format.cfFormat == CF_HDROP && (format.tymed & TYMED.TYMED_HGLOBAL) != 0 ? 0 : DV_E_FORMATETC;
        }

        public IEnumFORMATETC EnumFormatEtc(DATADIR direction)
        {
            throw new NotImplementedException();
        }

        public void GetDataHere(ref FORMATETC format, ref STGMEDIUM medium)
        {
            throw new NotImplementedException();
        }

        public int GetCanonicalFormatEtc(ref FORMATETC formatIn, out FORMATETC formatOut)
        {
            formatOut = formatIn;
            return unchecked((int)0x80004001); // E_NOTIMPL
        }

        public void SetData(ref FORMATETC formatIn, ref STGMEDIUM medium, bool release)
        {
            throw new NotImplementedException();
        }

        public int DAdvise(ref FORMATETC format, ADVF advf, IAdviseSink sink, out int connection)
        {
            connection = 0;
            return OLE_E_ADVISENOTSUPPORTED;
        }

        public void DUnadvise(int connection)
        {
            throw new COMException("sem suporte", OLE_E_ADVISENOTSUPPORTED);
        }

        public int EnumDAdvise(out IEnumSTATDATA enumAdvise)
        {
            enumAdvise = null;
            return OLE_E_ADVISENOTSUPPORTED;
        }

        private static IntPtr CreateHDrop(string[] files)
        {
            var text = new StringBuilder();
            foreach (string file in files)
                text.Append(file).Append('\0');
            text.Append('\0');
            byte[] chars = Encoding.Unicode.GetBytes(text.ToString());

            IntPtr memory = Marshal.AllocHGlobal(20 + chars.Length);
            Marshal.WriteInt32(memory, 0, 20); // DROPFILES.pFiles
            Marshal.WriteInt32(memory, 4, 0);  // pt.x
            Marshal.WriteInt32(memory, 8, 0);  // pt.y
            Marshal.WriteInt32(memory, 12, 0); // fNC
            Marshal.WriteInt32(memory, 16, 1); // fWide
            Marshal.Copy(chars, 0, new IntPtr(memory.ToInt64() + 20), chars.Length);
            return memory;
        }
    }
}
