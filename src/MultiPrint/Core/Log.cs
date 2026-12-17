using System;
using System.IO;
using System.Text;

namespace MultiPrint.Core
{
    /// <summary>Small diagnostic log in %LOCALAPPDATA%\MultiPrint\MultiPrint.log (rotated at 1 MB).</summary>
    internal static class Log
    {
        private static readonly object Sync = new object();
        private static string _path;

        public static string FilePath
        {
            get
            {
                if (_path == null)
                {
                    string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MultiPrint");
                    _path = Path.Combine(dir, "MultiPrint.log");
                }

                return _path;
            }
        }

        public static void Info(string message) { Write("INFO ", message); }

        public static void Error(string message, Exception ex)
        {
            Write("ERRO ", message + (ex != null ? Environment.NewLine + ex : string.Empty));
        }

        private static void Write(string level, string message)
        {
            try
            {
                lock (Sync)
                {
                    string path = FilePath;
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    var info = new FileInfo(path);
                    if (info.Exists && info.Length > 1024 * 1024)
                    {
                        string old = path + ".old";
                        if (File.Exists(old))
                            File.Delete(old);
                        File.Move(path, old);
                    }

                    File.AppendAllText(path,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " [" + System.Diagnostics.Process.GetCurrentProcess().Id + "] " + level + message + Environment.NewLine,
                        Encoding.UTF8);
                }
            }
            catch
            {
                // Logging must never break the application.
            }
        }
    }
}
