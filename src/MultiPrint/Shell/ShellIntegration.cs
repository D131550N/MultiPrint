using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Principal;
using Microsoft.Win32;
using MultiPrint.Core;
using MultiPrint.Native;

namespace MultiPrint.Shell
{
    /// <summary>
    /// Explorer integration:
    ///  - "Imprimir com MultiPrint" on every file type MultiPrint prints (PDFs, pictures, Office documents, text; with
    ///    any default app) and "Imprimir arquivos com MultiPrint" on folders,
    ///    implemented with the DropTarget verb method + a COM local server (see <see cref="ComServer"/>), so the whole
    ///    selection arrives at once, with no 15-item limit and no command-line length limit;
    ///  - an optional "Send to" shortcut.
    /// Per-user registration (HKCU) needs no administrator rights; --all-users writes to HKLM.
    /// </summary>
    internal static class ShellIntegration
    {
        public const string VerbName = "MultiPrint";
        public const string PdfVerbText = "Imprimir com MultiPrint";
        public const string FolderVerbText = "Imprimir arquivos com MultiPrint";
        public const string SendToFileName = "MultiPrint (imprimir arquivos).lnk";

        /// <summary>Names used by version 1.0, removed when found.</summary>
        private const string OldSendToFileName = "MultiPrint (imprimir PDFs).lnk";

        private const string PdfVerbPath = @"SystemFileAssociations\.pdf\shell\" + VerbName;
        private const string FolderVerbPath = @"Directory\shell\" + VerbName;

        /// <summary>The verb on each file type: SystemFileAssociations works whatever program opens the files.</summary>
        private static IEnumerable<string> FileVerbPaths
        {
            get
            {
                foreach (string extension in FileTypes.AllExtensions)
                    yield return @"SystemFileAssociations\" + extension.ToLowerInvariant() + @"\shell\" + VerbName;
            }
        }

        private static string ClsidString { get { return ComServer.DropTargetClsid.ToString("B").ToUpperInvariant(); } }

        public static string ExecutablePath
        {
            get { return Path.GetFullPath(System.Windows.Forms.Application.ExecutablePath); }
        }

        private static RegistryKey OpenClassesRoot(bool allUsers, bool writable)
        {
            RegistryKey hive = allUsers ? Registry.LocalMachine : Registry.CurrentUser;
            return writable ? hive.CreateSubKey(@"Software\Classes") : hive.OpenSubKey(@"Software\Classes");
        }

        // ------------------------------------------------------------------ queries (merged HKCR view)

        /// <summary>Path of the exe registered as COM server, or null.</summary>
        public static string GetRegisteredServerPath()
        {
            try
            {
                using (RegistryKey key = Registry.ClassesRoot.OpenSubKey(@"CLSID\" + ClsidString + @"\LocalServer32"))
                {
                    string value = key != null ? key.GetValue(null) as string : null;
                    return ParseExecutable(value);
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static bool IsPdfVerbRegistered() { return VerbExists(PdfVerbPath); }

        /// <summary>The verb is on every file type of this version (a 1.0 registration only has PDFs).</summary>
        public static bool IsFileVerbRegisteredForAll()
        {
            foreach (string path in FileVerbPaths)
            {
                if (!VerbExists(path))
                    return false;
            }

            return true;
        }

        private static bool VerbTextIs(string path, string text)
        {
            try
            {
                using (RegistryKey key = Registry.ClassesRoot.OpenSubKey(path))
                    return key != null && string.Equals(key.GetValue("MUIVerb") as string, text, StringComparison.Ordinal);
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool IsFolderVerbRegistered() { return VerbExists(FolderVerbPath); }

        private static bool VerbExists(string path)
        {
            try
            {
                using (RegistryKey key = Registry.ClassesRoot.OpenSubKey(path + @"\DropTarget"))
                {
                    return key != null && string.Equals(key.GetValue("CLSID") as string, ClsidString, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static string SendToPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), SendToFileName); }
        }

        private static string OldSendToPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), OldSendToFileName); }
        }

        public static bool IsSendToRegistered() { return File.Exists(SendToPath) || File.Exists(OldSendToPath); }

        /// <summary>True when the registration in this hive (not the merged view) exists.</summary>
        public static bool IsRegisteredIn(bool allUsers, string verbPath)
        {
            try
            {
                using (RegistryKey classes = OpenClassesRoot(allUsers, false))
                using (RegistryKey key = classes != null ? classes.OpenSubKey(verbPath) : null)
                    return key != null;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // ------------------------------------------------------------------ choices made by an all-users installation

        private const string MachineDefaultsPath = @"Software\MultiPrint";

        /// <summary>
        /// Records, for every user of the computer, the choices made when MultiPrint was installed for all users
        /// (folder menu, "Send to"). They are the defaults for users who never changed them in the Options dialog.
        /// </summary>
        public static void SaveMachineDefaults(bool folder, bool sendTo)
        {
            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(MachineDefaultsPath))
            {
                key.SetValue("Integration.Folder", folder ? 1 : 0, RegistryValueKind.DWord);
                key.SetValue("Integration.SendTo", sendTo ? 1 : 0, RegistryValueKind.DWord);
            }
        }

        public static bool GetMachineDefault(string name, bool fallback)
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(MachineDefaultsPath))
                {
                    object value = key != null ? key.GetValue(name) : null;
                    if (value is int)
                        return (int)value != 0;
                }
            }
            catch (Exception)
            {
                // No access: use the fallback.
            }

            return fallback;
        }

        public static bool PdfVerbOnlyForAllUsers { get { return IsRegisteredIn(true, PdfVerbPath) && !IsRegisteredIn(false, PdfVerbPath); } }

        public static bool FolderVerbOnlyForAllUsers { get { return IsRegisteredIn(true, FolderVerbPath) && !IsRegisteredIn(false, FolderVerbPath); } }

        // ------------------------------------------------------------------ changes

        public static void Apply(bool pdf, bool folder, bool sendTo, bool allUsers)
        {
            string exe = ExecutablePath;
            using (RegistryKey classes = OpenClassesRoot(allUsers, true))
            {
                if (pdf || folder)
                    WriteComServer(classes, exe);

                foreach (string path in FileVerbPaths)
                {
                    if (pdf)
                        WriteVerb(classes, path, PdfVerbText, exe);
                    else
                        DeleteTree(classes, path);
                }

                if (folder)
                {
                    EnsureBaseVerbIsNone(classes, @"Directory\shell");
                    WriteVerb(classes, FolderVerbPath, FolderVerbText, exe);
                }
                else
                {
                    DeleteTree(classes, FolderVerbPath);
                }

                if (!pdf && !folder)
                    DeleteComServer(classes);
            }

            if (!allUsers)
            {
                UpdateMachineComServer(exe, pdf || folder);
                if (sendTo)
                    CreateSendTo(exe);
                else
                    DeleteSendTo();
            }

            NotifyShell();
            Log.Info("Integração " + (allUsers ? "(todos os usuários)" : "(usuário)") + ": pdf=" + pdf + " pasta=" + folder + " enviar-para=" + sendTo + " exe=" + exe);
        }

        public static void RemoveAll(bool allUsers)
        {
            using (RegistryKey classes = OpenClassesRoot(allUsers, true))
            {
                foreach (string path in FileVerbPaths)
                    DeleteTree(classes, path);
                DeleteTree(classes, FolderVerbPath);
                DeleteComServer(classes);
            }

            if (allUsers)
            {
                DeleteTree(Registry.LocalMachine, MachineDefaultsPath);
            }
            else
            {
                UpdateMachineComServer(ExecutablePath, false);
                DeleteSendTo();
            }

            NotifyShell();
            Log.Info("Integração removida " + (allUsers ? "(todos os usuários)" : "(usuário)"));
        }

        /// <summary>
        /// Called at startup: (re)creates the per-user registration when it is missing or points to an exe that
        /// no longer exists (e.g. the portable folder was moved). Never overrides another existing installation.
        /// </summary>
        public static bool EnsureRegistered(bool pdf, bool folder, bool sendTo)
        {
            bool changed = false;
            string exe = ExecutablePath;
            string server = GetRegisteredServerPath();
            bool serverMissing = server == null || !File.Exists(server);
            bool serverIsUs = SamePath(server, exe);

            // With UAC turned off, Explorer only finds the COM server registered per machine.
            string machineServer = IsElevated ? GetMachineServerPath() : null;
            bool repair = serverMissing || (IsElevated && (machineServer == null || !File.Exists(machineServer)));

            // After an update, the new file types and the new name of the folder item are added too.
            bool filesMissing = pdf && (!IsFileVerbRegisteredForAll() || !VerbTextIs(PdfVerbPath, PdfVerbText));
            bool folderMissing = folder && (!IsFolderVerbRegistered() || !VerbTextIs(FolderVerbPath, FolderVerbText));
            if ((pdf || folder) && (filesMissing || folderMissing || repair))
            {
                if (serverMissing || serverIsUs)
                {
                    Apply(pdf, folder, sendTo, false);
                    return true;
                }
            }

            if (sendTo)
            {
                string target = File.Exists(SendToPath) ? ShellLink.GetTarget(SendToPath) : null;
                if (target == null || !File.Exists(target) || File.Exists(OldSendToPath))
                {
                    CreateSendTo(exe);
                    changed = true;
                }
            }

            return changed;
        }

        // ------------------------------------------------------------------ elevated Explorer (UAC turned off)

        /// <summary>
        /// True when MultiPrint runs with a full administrator token: UAC turned off, or the built-in Administrator
        /// account. Explorer is then elevated too, and COM in elevated processes reads only per-machine
        /// registrations (HKLM), so a per-user registration also needs the COM server under HKLM.
        /// </summary>
        private static bool IsElevated
        {
            get
            {
                try
                {
                    return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        private static string GetMachineServerPath()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"Software\Classes\CLSID\" + ClsidString + @"\LocalServer32"))
                    return ParseExecutable(key != null ? key.GetValue(null) as string : null);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Per-user registration made with a full administrator token: also registers (or removes) the COM server
        /// per machine, without touching a registration that belongs to another existing MultiPrint installation.
        /// </summary>
        private static void UpdateMachineComServer(string exe, bool register)
        {
            if (!IsElevated)
                return;
            try
            {
                string current = GetMachineServerPath();
                bool ours = SamePath(current, exe);
                bool free = current == null || !File.Exists(current);
                if (register ? !(ours || free) : !ours)
                    return;
                using (RegistryKey classes = OpenClassesRoot(true, true))
                {
                    if (register)
                        WriteComServer(classes, exe);
                    else
                        DeleteComServer(classes);
                }
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao atualizar o registro do servidor COM para todo o computador", ex);
            }
        }

        private static bool SamePath(string a, string b)
        {
            try
            {
                return a != null && b != null && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void WriteComServer(RegistryKey classes, string exe)
        {
            using (RegistryKey clsid = classes.CreateSubKey(@"CLSID\" + ClsidString))
            {
                clsid.SetValue(null, "MultiPrint");
                clsid.SetValue("AppID", ClsidString);
                using (RegistryKey server = clsid.CreateSubKey("LocalServer32"))
                    server.SetValue(null, "\"" + exe + "\"");
            }

            using (RegistryKey appId = classes.CreateSubKey(@"AppID\" + ClsidString))
                appId.SetValue(null, "MultiPrint");
        }

        private static void DeleteComServer(RegistryKey classes)
        {
            DeleteTree(classes, @"CLSID\" + ClsidString);
            DeleteTree(classes, @"AppID\" + ClsidString);
        }

        private static void WriteVerb(RegistryKey classes, string path, string text, string exe)
        {
            using (RegistryKey verb = classes.CreateSubKey(path))
            {
                verb.SetValue(null, text);
                verb.SetValue("MUIVerb", text);
                verb.SetValue("Icon", exe + ",0");
                verb.SetValue("MultiSelectModel", "Player");
                verb.SetValue("NeverDefault", string.Empty);
                using (RegistryKey dropTarget = verb.CreateSubKey("DropTarget"))
                    dropTarget.SetValue("CLSID", ClsidString);
            }
        }

        /// <summary>For base ProgIDs such as Directory, make sure a new verb never becomes the default action.</summary>
        private static void EnsureBaseVerbIsNone(RegistryKey classes, string shellPath)
        {
            using (RegistryKey shell = classes.CreateSubKey(shellPath))
            {
                if (string.IsNullOrEmpty(shell.GetValue(null) as string))
                    shell.SetValue(null, "none");
            }
        }

        private static void DeleteTree(RegistryKey classes, string path)
        {
            try
            {
                classes.DeleteSubKeyTree(path);
            }
            catch (ArgumentException)
            {
                // Key does not exist.
            }
        }

        private static void CreateSendTo(string exe)
        {
            try
            {
                string folder = Path.GetDirectoryName(SendToPath);
                if (!Directory.Exists(folder))
                    return;
                ShellLink.Create(SendToPath, exe, null, "Imprimir os arquivos selecionados com o MultiPrint", exe, 0);
                if (File.Exists(OldSendToPath))
                    File.Delete(OldSendToPath);
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao criar o atalho em Enviar para", ex);
            }
        }

        private static void DeleteSendTo()
        {
            try
            {
                if (File.Exists(SendToPath))
                    File.Delete(SendToPath);
                if (File.Exists(OldSendToPath))
                    File.Delete(OldSendToPath);
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao remover o atalho em Enviar para", ex);
            }
        }

        public static void NotifyShell()
        {
            try
            {
                NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            }
            catch (Exception)
            {
            }
        }

        /// <summary>Extracts the exe path from a LocalServer32 value such as "C:\x\MultiPrint.exe" -Embedding.</summary>
        internal static string ParseExecutable(string commandLine)
        {
            if (string.IsNullOrEmpty(commandLine))
                return null;
            string s = commandLine.Trim();
            if (s.StartsWith("\""))
            {
                int end = s.IndexOf('"', 1);
                return end > 1 ? s.Substring(1, end - 1) : null;
            }

            int exe = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            return exe > 0 ? s.Substring(0, exe + 4) : s;
        }
    }
}
