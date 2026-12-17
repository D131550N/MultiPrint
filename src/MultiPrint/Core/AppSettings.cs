using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace MultiPrint.Core
{
    /// <summary>
    /// User preferences stored as "key=value" lines in %APPDATA%\MultiPrint\MultiPrint.ini.
    /// (No XmlSerializer: it compiles code at run time, which antivirus software sometimes blocks.)
    /// </summary>
    internal sealed class AppSettings
    {
        private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly string _path;

        public AppSettings(string path)
        {
            _path = path;
        }

        public static string DefaultPath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MultiPrint");
                return Path.Combine(dir, "MultiPrint.ini");
            }
        }

        public static AppSettings Load()
        {
            var settings = new AppSettings(DefaultPath);
            try
            {
                if (File.Exists(settings._path))
                {
                    foreach (string line in File.ReadAllLines(settings._path, Encoding.UTF8))
                    {
                        if (line.Length == 0 || line[0] == '#' || line[0] == ';')
                            continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0)
                            continue;
                        settings._values[Unescape(line.Substring(0, eq))] = Unescape(line.Substring(eq + 1));
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao ler as configurações", ex);
            }

            return settings;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                var sb = new StringBuilder();
                sb.AppendLine("# MultiPrint - configurações do usuário");
                var keys = new List<string>(_values.Keys);
                keys.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string key in keys)
                    sb.Append(Escape(key)).Append('=').Append(Escape(_values[key])).AppendLine();

                string temp = _path + ".tmp";
                File.WriteAllText(temp, sb.ToString(), Encoding.UTF8);
                if (File.Exists(_path))
                    File.Delete(_path);
                File.Move(temp, _path);
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao gravar as configurações", ex);
            }
        }

        public string GetString(string key, string defaultValue)
        {
            string value;
            return _values.TryGetValue(key, out value) ? value : defaultValue;
        }

        public void SetString(string key, string value)
        {
            if (value == null)
                _values.Remove(key);
            else
                _values[key] = value;
        }

        public int GetInt(string key, int defaultValue)
        {
            int value;
            return int.TryParse(GetString(key, null), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : defaultValue;
        }

        public void SetInt(string key, int value) { SetString(key, value.ToString(CultureInfo.InvariantCulture)); }

        public bool GetBool(string key, bool defaultValue)
        {
            string value = GetString(key, null);
            if (value == null)
                return defaultValue;
            return value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        public void SetBool(string key, bool value) { SetString(key, value ? "1" : "0"); }

        private static string Escape(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (c == '%' || c == '=' || c == '\r' || c == '\n' || c == '#' || c == ';')
                    sb.Append('%').Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
                else
                    sb.Append(c);
            }

            return sb.ToString();
        }

        private static string Unescape(string s)
        {
            if (s.IndexOf('%') < 0)
                return s;
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                int code;
                if (s[i] == '%' && i + 2 < s.Length &&
                    int.TryParse(s.Substring(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                {
                    sb.Append((char)code);
                    i += 2;
                }
                else
                {
                    sb.Append(s[i]);
                }
            }

            return sb.ToString();
        }
    }
}
