using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text;

namespace MultiPrint.Native
{
    /// <summary>
    /// One of the two registry views of 64-bit Windows, whatever the bitness of this process: the 64-bit view, and the
    /// 32-bit view (WOW6432Node), which is what 32-bit processes see in Software\Classes\CLSID and HKLM\Software.
    /// .NET 3.5 has no RegistryView. On 32-bit Windows there is only one view, and both objects use it.
    /// </summary>
    internal sealed class RegistryView
    {
        private const int ERROR_SUCCESS = 0;

        /// <summary>The 64-bit view: the one MultiPrint.exe sees as a 64-bit process.</summary>
        public static readonly RegistryView Bits64 = new RegistryView(NativeMethods.KEY_WOW64_64KEY);

        /// <summary>The 32-bit view: where Windows looks for the COM server of MultiPrint.Menu.exe, a 32-bit process.</summary>
        public static readonly RegistryView Bits32 = new RegistryView(NativeMethods.KEY_WOW64_32KEY);

        private readonly int _view;

        private RegistryView(int view)
        {
            _view = view;
        }

        /// <summary>True on 64-bit Windows, where the two views differ (for the keys that are redirected).</summary>
        public static bool Separate
        {
            get { return MultiPrint.Core.SystemInfo.Is64BitWindows; }
        }

        public bool KeyExists(IntPtr hive, string path)
        {
            IntPtr key;
            if (NativeMethods.RegOpenKeyExW(hive, path, 0, NativeMethods.KEY_QUERY_VALUE | _view, out key) != ERROR_SUCCESS)
                return false;
            NativeMethods.RegCloseKey(key);
            return true;
        }

        /// <summary>A text value (REG_SZ, or REG_EXPAND_SZ expanded), or null. A null name reads the default value.</summary>
        public string GetString(IntPtr hive, string path, string name)
        {
            return GetValue(hive, path, name) as string;
        }

        /// <summary>A REG_SZ or REG_EXPAND_SZ value as a string, a REG_DWORD as an int, otherwise null.</summary>
        public object GetValue(IntPtr hive, string path, string name)
        {
            IntPtr key;
            if (NativeMethods.RegOpenKeyExW(hive, path, 0, NativeMethods.KEY_QUERY_VALUE | _view, out key) != ERROR_SUCCESS)
                return null;
            try
            {
                int type, size = 0;
                if (NativeMethods.RegQueryValueExW(key, name, IntPtr.Zero, out type, null, ref size) != ERROR_SUCCESS || size <= 0)
                    return null;
                var data = new byte[size];
                if (NativeMethods.RegQueryValueExW(key, name, IntPtr.Zero, out type, data, ref size) != ERROR_SUCCESS)
                    return null;
                size = Math.Min(size, data.Length);
                if (type == NativeMethods.REG_DWORD && size >= 4)
                    return BitConverter.ToInt32(data, 0);
                if (type != NativeMethods.REG_SZ && type != NativeMethods.REG_EXPAND_SZ)
                    return null;
                string text = Encoding.Unicode.GetString(data, 0, size).TrimEnd('\0');
                return type == NativeMethods.REG_EXPAND_SZ ? Environment.ExpandEnvironmentVariables(text) : text;
            }
            finally
            {
                NativeMethods.RegCloseKey(key);
            }
        }

        /// <summary>Writes a REG_SZ value, creating the key when needed. A null name writes the default value.</summary>
        public void SetString(IntPtr hive, string path, string name, string value)
        {
            IntPtr key;
            int disposition;
            int error = NativeMethods.RegCreateKeyExW(hive, path, 0, null, 0,
                NativeMethods.KEY_QUERY_VALUE | NativeMethods.KEY_SET_VALUE | NativeMethods.KEY_CREATE_SUB_KEY | _view,
                IntPtr.Zero, out key, out disposition);
            if (error != ERROR_SUCCESS)
                throw new Win32Exception(error);
            try
            {
                byte[] data = Encoding.Unicode.GetBytes((value ?? string.Empty) + "\0");
                error = NativeMethods.RegSetValueExW(key, name, 0, NativeMethods.REG_SZ, data, data.Length);
                if (error != ERROR_SUCCESS)
                    throw new Win32Exception(error);
            }
            finally
            {
                NativeMethods.RegCloseKey(key);
            }
        }

        /// <summary>
        /// Deletes the key with its subkeys. Not in the 64-bit view of 32-bit Windows: there it is the one and only
        /// view, and only the 32-bit view (the same keys) may be cleaned.
        /// </summary>
        public void DeleteTree(IntPtr hive, string path)
        {
            if (_view == NativeMethods.KEY_WOW64_64KEY && !Separate)
                return;

            var children = new List<string>();
            IntPtr key;
            if (NativeMethods.RegOpenKeyExW(hive, path, 0, NativeMethods.KEY_ENUMERATE_SUB_KEYS | _view, out key) != ERROR_SUCCESS)
                return;
            try
            {
                for (int i = 0; ; i++)
                {
                    var name = new StringBuilder(256);
                    int length = name.Capacity;
                    if (NativeMethods.RegEnumKeyExW(key, i, name, ref length, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) != ERROR_SUCCESS)
                        break;
                    children.Add(name.ToString());
                }
            }
            finally
            {
                NativeMethods.RegCloseKey(key);
            }

            foreach (string child in children)
                DeleteTree(hive, path + @"\" + child);
            NativeMethods.RegDeleteKeyExW(hive, path, _view, 0);
        }
    }
}
