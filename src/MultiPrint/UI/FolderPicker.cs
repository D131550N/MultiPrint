using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MultiPrint.Core;

namespace MultiPrint.UI
{
    /// <summary>
    /// Folder picker with multi-selection (Windows Vista+ "Common Item Dialog");
    /// falls back to the classic FolderBrowserDialog when that dialog is not available.
    /// </summary>
    internal static class FolderPicker
    {
        private const uint FOS_NOCHANGEDIR = 0x00000008;
        private const uint FOS_PICKFOLDERS = 0x00000020;
        private const uint FOS_FORCEFILESYSTEM = 0x00000040;
        private const uint FOS_ALLOWMULTISELECT = 0x00000200;
        private const uint FOS_PATHMUSTEXIST = 0x00000800;
        private const uint SIGDN_FILESYSPATH = 0x80058000;
        private const int ERROR_CANCELLED_HRESULT = unchecked((int)0x800704C7);

        /// <summary>Returns the chosen folders, or null when the user cancels.</summary>
        public static string[] Pick(IWin32Window owner, string title, string initialFolder)
        {
            try
            {
                return PickModern(owner, title, initialFolder);
            }
            catch (Exception ex)
            {
                Log.Error("Seletor de pastas moderno indisponível; usando o clássico", ex);
            }

            using (var dialog = new FolderBrowserDialog { Description = title, ShowNewFolderButton = false })
            {
                if (!string.IsNullOrEmpty(initialFolder) && Directory.Exists(initialFolder))
                    dialog.SelectedPath = initialFolder;
                return dialog.ShowDialog(owner) == DialogResult.OK && !string.IsNullOrEmpty(dialog.SelectedPath)
                    ? new[] { dialog.SelectedPath }
                    : null;
            }
        }

        private static string[] PickModern(IWin32Window owner, string title, string initialFolder)
        {
            var dialog = (IFileOpenDialog)new FileOpenDialogRcw();
            try
            {
                uint options;
                dialog.GetOptions(out options);
                dialog.SetOptions(options | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_ALLOWMULTISELECT | FOS_PATHMUSTEXIST | FOS_NOCHANGEDIR);
                dialog.SetTitle(title);
                dialog.SetOkButtonLabel("Adicionar");

                if (!string.IsNullOrEmpty(initialFolder) && Directory.Exists(initialFolder))
                {
                    try
                    {
                        Guid iid = typeof(IShellItem).GUID;
                        IShellItem folder;
                        SHCreateItemFromParsingName(initialFolder, IntPtr.Zero, ref iid, out folder);
                        if (folder != null)
                        {
                            dialog.SetFolder(folder);
                            Marshal.ReleaseComObject(folder);
                        }
                    }
                    catch (Exception)
                    {
                        // Starting folder is only a convenience.
                    }
                }

                int hr = dialog.Show(owner != null ? owner.Handle : IntPtr.Zero);
                if (hr == ERROR_CANCELLED_HRESULT)
                    return null;
                if (hr < 0)
                    Marshal.ThrowExceptionForHR(hr);

                IShellItemArray results;
                dialog.GetResults(out results);
                var paths = new List<string>();
                try
                {
                    uint count;
                    results.GetCount(out count);
                    for (uint i = 0; i < count; i++)
                    {
                        IShellItem item;
                        results.GetItemAt(i, out item);
                        try
                        {
                            IntPtr name;
                            item.GetDisplayName(SIGDN_FILESYSPATH, out name);
                            try
                            {
                                string path = Marshal.PtrToStringUni(name);
                                if (!string.IsNullOrEmpty(path))
                                    paths.Add(path);
                            }
                            finally
                            {
                                Marshal.FreeCoTaskMem(name);
                            }
                        }
                        catch (Exception ex)
                        {
                            Log.Error("Item do seletor de pastas sem caminho", ex);
                        }
                        finally
                        {
                            Marshal.ReleaseComObject(item);
                        }
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(results);
                }

                return paths.Count > 0 ? paths.ToArray() : null;
            }
            finally
            {
                Marshal.ReleaseComObject(dialog);
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

        [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
        private class FileOpenDialogRcw
        {
        }

        [ComImport, Guid("D57C7288-D4AD-4768-BE02-9D969532D960"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOpenDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint count, IntPtr filterSpec);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr events, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(IShellItem item);
            void SetFolder(IShellItem item);
            void GetFolder(out IShellItem item);
            void GetCurrentSelection(out IShellItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem item);
            void AddPlace(IShellItem item, int place);
            void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
            void Close(int hr);
            void SetClientGuid(ref Guid guid);
            void ClearClientData();
            void SetFilter(IntPtr filter);
            void GetResults(out IShellItemArray items);
            void GetSelectedItems(out IShellItemArray items);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr bindContext, ref Guid handler, ref Guid riid, out IntPtr result);
            void GetParent(out IShellItem parent);
            void GetDisplayName(uint type, out IntPtr name);
            void GetAttributes(uint mask, out uint attributes);
            void Compare(IShellItem other, uint hint, out int order);
        }

        [ComImport, Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemArray
        {
            void BindToHandler(IntPtr bindContext, ref Guid handler, ref Guid riid, out IntPtr result);
            void GetPropertyStore(int flags, ref Guid riid, out IntPtr result);
            void GetPropertyDescriptionList(IntPtr keyType, ref Guid riid, out IntPtr result);
            void GetAttributes(int flags, uint mask, out uint attributes);
            void GetCount(out uint count);
            void GetItemAt(uint index, out IShellItem item);
            void EnumItems(out IntPtr enumerator);
        }
    }
}
