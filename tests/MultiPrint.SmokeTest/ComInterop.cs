using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace MultiPrint.SmokeTest
{
    // What ComDropTest calls on MultiPrint's drop target, as Explorer does.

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
}
