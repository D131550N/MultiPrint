using System;
using System.Collections.Generic;
using System.Text;

namespace MultiPrint.Native
{
    /// <summary>
    /// The 64-bit registry view, from MultiPrint's 32-bit process. On 64-bit Windows a 32-bit process that opens
    /// Software\Classes\CLSID or HKLM\Software gets the 32-bit view (WOW6432Node), and .NET 3.5 has no RegistryView.
    /// On 32-bit Windows there is only one view, and these calls read it.
    /// </summary>
    internal static class Registry64
    {
        private const int ERROR_SUCCESS = 0;

        /// <summary>True when this is a 32-bit process on 64-bit Windows, where the two views differ.</summary>
        public static bool IsSeparateView
        {
            get { return IntPtr.Size == 4 && MultiPrint.Core.SystemInfo.Is64BitWindows; }
        }

        public static bool KeyExists(IntPtr hive, string path)
        {
            IntPtr key;
            if (NativeMethods.RegOpenKeyExW(hive, path, 0, NativeMethods.KEY_QUERY_VALUE | NativeMethods.KEY_WOW64_64KEY, out key) != ERROR_SUCCESS)
                return false;
            NativeMethods.RegCloseKey(key);
            return true;
        }

        /// <summary>A text value (REG_SZ, or REG_EXPAND_SZ expanded), or null. A null name reads the default value.</summary>
        public static string GetString(IntPtr hive, string path, string name)
        {
            return GetValue(hive, path, name) as string;
        }

        /// <summary>A REG_SZ or REG_EXPAND_SZ value as a string, a REG_DWORD as an int, otherwise null.</summary>
        public static object GetValue(IntPtr hive, string path, string name)
        {
            IntPtr key;
            if (NativeMethods.RegOpenKeyExW(hive, path, 0, NativeMethods.KEY_QUERY_VALUE | NativeMethods.KEY_WOW64_64KEY, out key) != ERROR_SUCCESS)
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

        /// <summary>
        /// Deletes the key with its subkeys from the 64-bit view. Only when <see cref="IsSeparateView"/>: on 32-bit
        /// Windows it would delete the one and only key.
        /// </summary>
        public static void DeleteTree(IntPtr hive, string path)
        {
            if (!IsSeparateView)
                return;

            var children = new List<string>();
            IntPtr key;
            if (NativeMethods.RegOpenKeyExW(hive, path, 0, NativeMethods.KEY_ENUMERATE_SUB_KEYS | NativeMethods.KEY_WOW64_64KEY, out key) != ERROR_SUCCESS)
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
            NativeMethods.RegDeleteKeyExW(hive, path, NativeMethods.KEY_WOW64_64KEY, 0);
        }
    }
}
