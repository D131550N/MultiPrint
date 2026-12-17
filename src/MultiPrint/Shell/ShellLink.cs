using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace MultiPrint.Shell
{
    /// <summary>Creates .lnk shortcuts through the shell's IShellLinkW.</summary>
    internal static class ShellLink
    {
        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        private class CShellLink
        {
        }

        [ComImport]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            void Resolve(IntPtr hwnd, uint fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        public static void Create(string linkPath, string targetPath, string arguments, string description, string iconPath, int iconIndex)
        {
            object instance = new CShellLink();
            try
            {
                var link = (IShellLinkW)instance;
                link.SetPath(targetPath);
                if (!string.IsNullOrEmpty(arguments))
                    link.SetArguments(arguments);
                link.SetWorkingDirectory(System.IO.Path.GetDirectoryName(targetPath));
                if (!string.IsNullOrEmpty(description))
                    link.SetDescription(description);
                if (!string.IsNullOrEmpty(iconPath))
                    link.SetIconLocation(iconPath, iconIndex);
                ((IPersistFile)instance).Save(linkPath, true);
            }
            finally
            {
                Marshal.ReleaseComObject(instance);
            }
        }

        public static string GetTarget(string linkPath)
        {
            object instance = new CShellLink();
            try
            {
                ((IPersistFile)instance).Load(linkPath, 0);
                var sb = new StringBuilder(1024);
                ((IShellLinkW)instance).GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                return sb.ToString();
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                Marshal.ReleaseComObject(instance);
            }
        }
    }
}
