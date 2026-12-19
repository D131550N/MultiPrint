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
    ///    implemented with the DropTarget verb method + a COM local server, MultiPrint.Menu.exe (see <see cref="ComServer"/>),
    ///    so the whole selection arrives at once, with no 15-item limit and no command-line length limit;
    ///  - the same command in the first menu of Windows 11, for the current user, when turned on in Opções (see
    ///    <see cref="Windows11Menu"/>); the classic verb is then hidden (ProgrammaticAccessOnly), since the command
    ///    shows in "Mostrar mais opções" too;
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

        /// <summary>A verb with this value is left out of the menus, and still runs when invoked by name.</summary>
        private const string HiddenValue = "ProgrammaticAccessOnly";

        /// <summary>The verb on each file type: SystemFileAssociations works whatever program opens the files.</summary>
        private static IEnumerable<string> FileVerbPaths
        {
            get
            {
                foreach (string extension in FileTypes.AllExtensions)
                    yield return @"SystemFileAssociations\" + extension.ToLowerInvariant() + @"\shell\" + VerbName;
            }
        }

        /// <summary>The verbs on files and on folders.</summary>
        private static IEnumerable<string> AllVerbPaths
        {
            get
            {
                foreach (string path in FileVerbPaths)
                    yield return path;
                yield return FolderVerbPath;
            }
        }

        private static string ClsidString { get { return ComServer.DropTargetClsid.ToString("B").ToUpperInvariant(); } }

        public static string ExecutablePath
        {
            get { return Path.GetFullPath(System.Windows.Forms.Application.ExecutablePath); }
        }

        /// <summary>
        /// The COM server to register: MultiPrint.Menu.exe next to MultiPrint.exe. Without it (only MultiPrint.exe was
        /// copied) MultiPrint.exe itself, which serves the menu only where it runs as a 32-bit process.
        /// </summary>
        public static string ServerPath
        {
            get
            {
                string server = ComServer.ServerPathFor(ExecutablePath);
                if (File.Exists(server))
                    return server;
                Log.Info(ComServer.FileName + " não está ao lado do MultiPrint.exe; o menu do botão direito pode não funcionar");
                return ExecutablePath;
            }
        }

        private static RegistryKey OpenClassesRoot(bool allUsers, bool writable)
        {
            RegistryKey hive = allUsers ? Registry.LocalMachine : Registry.CurrentUser;
            return writable ? hive.CreateSubKey(@"Software\Classes") : hive.OpenSubKey(@"Software\Classes");
        }

        // ------------------------------------------------------------------ queries (merged HKCR view)

        /// <summary>Path of the exe registered as COM server (the user's registration, else the computer's), or null.</summary>
        public static string GetRegisteredServerPath()
        {
            try
            {
                return ParseExecutable(RegistryView.Bits32.GetString(NativeMethods.HKEY_CURRENT_USER, ComServerKeyPath + @"\LocalServer32", null)) ??
                       GetMachineServerPath();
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
            string server = ServerPath;
            DeleteOldComServers(allUsers || IsElevated, exe);
            using (RegistryKey classes = OpenClassesRoot(allUsers, true))
            {
                if (pdf || folder)
                    WriteComServer(classes, allUsers, server);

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
                    DeleteComServer(classes, allUsers);
            }

            if (!allUsers)
            {
                UpdateMachineComServer(server, exe, pdf || folder);
                if (sendTo)
                    CreateSendTo(exe);
                else
                    DeleteSendTo();
            }

            Log.Info("Integração " + (allUsers ? "(todos os usuários)" : "(usuário)") + ": pdf=" + pdf + " pasta=" + folder + " enviar-para=" + sendTo +
                     " exe=" + exe + " servidor=" + server);
            // Verbs written again stay hidden while the first menu of Windows 11 has the command (see Windows11Menu).
            if (!allUsers)
                SetClassicVerbsHidden(Windows11Menu.IsActive(exe));
            NotifyShell();
        }

        public static void RemoveAll(bool allUsers)
        {
            DeleteOldComServers(allUsers || IsElevated, ExecutablePath);
            using (RegistryKey classes = OpenClassesRoot(allUsers, true))
            {
                foreach (string path in FileVerbPaths)
                    DeleteTree(classes, path);
                DeleteTree(classes, FolderVerbPath);
                DeleteComServer(classes, allUsers);
            }

            if (allUsers)
            {
                DeleteTree(Registry.LocalMachine, MachineDefaultsPath);
            }
            else
            {
                UpdateMachineComServer(ComServer.ServerPathFor(ExecutablePath), ExecutablePath, false);
                DeleteSendTo();
            }

            NotifyShell();
            Log.Info("Integração removida " + (allUsers ? "(todos os usuários)" : "(usuário)"));
            Windows11Menu.Unregister(allUsers);
        }

        /// <summary>
        /// Called at startup: (re)creates the per-user registration when it is missing or points to an exe that
        /// no longer exists (e.g. the portable folder was moved). Never overrides another existing installation.
        /// The first menu of Windows 11 (<paramref name="windows11"/>, the option of Opções) follows: see
        /// <see cref="Windows11Menu.EnsureRegistered"/>, whose result goes to <paramref name="menu"/> (the classic
        /// menu alone makes the return value).
        /// </summary>
        public static bool EnsureRegistered(bool pdf, bool folder, bool sendTo, bool windows11, out Windows11Menu.Result menu)
        {
            menu = Windows11Menu.Result.Unchanged;
            bool changed = false;
            string exe = ExecutablePath;
            string server = GetRegisteredServerPath();
            bool serverMissing = server == null || !File.Exists(server);
            bool serverIsUs = SamePath(server, ComServer.ServerPathFor(exe)) || SamePath(server, exe);

            // With UAC turned off, Explorer only finds the COM server registered per machine.
            string machineServer = IsElevated ? GetMachineServerPath() : null;
            bool repair = serverMissing || (IsElevated && (machineServer == null || !File.Exists(machineServer))) ||
                          HasOldComServer(IsElevated, exe) || (SamePath(server, exe) && File.Exists(ComServer.ServerPathFor(exe)));

            // After an update, the new file types and the new name of the folder item are added too.
            bool filesMissing = pdf && (!IsFileVerbRegisteredForAll() || !VerbTextIs(PdfVerbPath, PdfVerbText));
            bool folderMissing = folder && (!IsFolderVerbRegistered() || !VerbTextIs(FolderVerbPath, FolderVerbText));
            if ((pdf || folder) && (filesMissing || folderMissing || repair))
            {
                if (serverMissing || serverIsUs)
                {
                    Apply(pdf, folder, sendTo, false);
                    changed = true;
                    serverIsUs = true;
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

            // The first menu of Windows 11 belongs to the installation of the classic menu (or to none, when both
            // menus are off: then the package goes).
            bool classic = pdf || folder;
            if (serverIsUs || !classic)
                menu = Windows11Menu.EnsureRegistered(exe, windows11 && classic);

            return changed;
        }

        /// <summary>
        /// Hides the classic verbs of the current user from the menus while the first menu of Windows 11 has the
        /// command, which "Mostrar mais opções" shows as well (else it would be there twice), or shows them again.
        /// </summary>
        public static void SetClassicVerbsHidden(bool hidden)
        {
            try
            {
                int changed = 0;
                using (RegistryKey classes = Registry.CurrentUser.OpenSubKey(@"Software\Classes", true))
                {
                    if (classes == null)
                        return;
                    foreach (string path in AllVerbPaths)
                    {
                        using (RegistryKey verb = classes.OpenSubKey(path, true))
                        {
                            if (verb == null || (verb.GetValue(HiddenValue) != null) == hidden)
                                continue;
                            if (hidden)
                                verb.SetValue(HiddenValue, string.Empty);
                            else
                                verb.DeleteValue(HiddenValue, false);
                            changed++;
                        }
                    }
                }

                if (changed > 0)
                {
                    NotifyShell();
                    Log.Info("Menu clássico: " + changed + " item(ns) " + (hidden ? "escondido(s), pois o primeiro menu do Windows 11 tem o comando" : "visível(is) de novo"));
                }
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao mudar o menu clássico", ex);
            }
        }

        // ------------------------------------------------------------------ COM server of MultiPrint 1.1.0 and older

        private static string ComServerKeyPath { get { return @"Software\Classes\CLSID\" + ClsidString; } }

        /// <summary>Written with the COM server since 1.1.1; the 64-bit registration of 1.1.0 and older lacks it.</summary>
        private const string BitsValue = "Bits";
        private const string BitsOfThisServer = "32";

        /// <summary>
        /// The 64-bit view holds an old registration: present, and not ours (where the two views share the key, as in
        /// Wine, the 64-bit view shows our own registration, with <see cref="BitsValue"/>).
        /// </summary>
        private static bool IsOldComServer(IntPtr hive)
        {
            return RegistryView.Bits64.KeyExists(hive, ComServerKeyPath) &&
                   RegistryView.Bits64.GetString(hive, ComServerKeyPath, BitsValue) != BitsOfThisServer;
        }

        /// <summary>
        /// MultiPrint up to 1.1.0 registered MultiPrint.exe, a 64-bit process, as its COM server in the 64-bit registry
        /// view, and Windows never accepted that server (see <see cref="ComServer"/>). The server is now
        /// MultiPrint.Menu.exe, a 32-bit process registered in the 32-bit view (WOW6432Node), and the old registration
        /// goes, so that Explorer only finds the new one: the user's always, the computer's (<paramref name="machine"/>)
        /// when it belongs to this exe or to one that no longer exists.
        /// </summary>
        private static void DeleteOldComServers(bool machine, string exe)
        {
            if (!RegistryView.Separate)
                return;
            try
            {
                if (IsOldComServer(NativeMethods.HKEY_CURRENT_USER))
                {
                    RegistryView.Bits64.DeleteTree(NativeMethods.HKEY_CURRENT_USER, ComServerKeyPath);
                    Log.Info("Removido o registro de 64 bits do servidor COM (MultiPrint 1.1.0 ou anterior), do usuário");
                }

                if (machine && OldMachineComServerIsRemovable(exe))
                {
                    RegistryView.Bits64.DeleteTree(NativeMethods.HKEY_LOCAL_MACHINE, ComServerKeyPath);
                    Log.Info("Removido o registro de 64 bits do servidor COM (MultiPrint 1.1.0 ou anterior), do computador");
                }
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao remover o registro de 64 bits do servidor COM", ex);
            }
        }

        private static bool HasOldComServer(bool machine, string exe)
        {
            if (!RegistryView.Separate)
                return false;
            try
            {
                return IsOldComServer(NativeMethods.HKEY_CURRENT_USER) || (machine && OldMachineComServerIsRemovable(exe));
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool OldMachineComServerIsRemovable(string exe)
        {
            if (!IsOldComServer(NativeMethods.HKEY_LOCAL_MACHINE))
                return false;
            string server = ParseExecutable(RegistryView.Bits64.GetString(NativeMethods.HKEY_LOCAL_MACHINE, ComServerKeyPath + @"\LocalServer32", null));
            return server == null || !File.Exists(server) || SamePath(server, exe);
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
                return ParseExecutable(RegistryView.Bits32.GetString(NativeMethods.HKEY_LOCAL_MACHINE, ComServerKeyPath + @"\LocalServer32", null));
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
        private static void UpdateMachineComServer(string server, string exe, bool register)
        {
            if (!IsElevated)
                return;
            try
            {
                string current = GetMachineServerPath();
                bool ours = SamePath(current, server) || SamePath(current, exe);
                bool free = current == null || !File.Exists(current);
                if (register ? !(ours || free) : !ours)
                    return;
                using (RegistryKey classes = OpenClassesRoot(true, true))
                {
                    if (register)
                        WriteComServer(classes, true, server);
                    else
                        DeleteComServer(classes, true);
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

        /// <summary>
        /// The class goes to the 32-bit registry view (WOW6432Node on 64-bit Windows), the one Windows reads for a
        /// 32-bit server; AppID is shared by both views. <paramref name="classes"/> is Software\Classes of the hive.
        /// </summary>
        private static void WriteComServer(RegistryKey classes, bool machine, string server)
        {
            IntPtr hive = machine ? NativeMethods.HKEY_LOCAL_MACHINE : NativeMethods.HKEY_CURRENT_USER;
            RegistryView.Bits32.SetString(hive, ComServerKeyPath, null, "MultiPrint");
            RegistryView.Bits32.SetString(hive, ComServerKeyPath, "AppID", ClsidString);
            RegistryView.Bits32.SetString(hive, ComServerKeyPath, BitsValue, BitsOfThisServer); // tells it from the 64-bit one of 1.1.0
            RegistryView.Bits32.SetString(hive, ComServerKeyPath + @"\LocalServer32", null, "\"" + server + "\"");

            using (RegistryKey appId = classes.CreateSubKey(@"AppID\" + ClsidString))
                appId.SetValue(null, "MultiPrint");
        }

        /// <summary>The class in both registry views (MultiPrint 1.1.0 wrote it to the 64-bit one), and its AppID.</summary>
        private static void DeleteComServer(RegistryKey classes, bool machine)
        {
            RegistryView.Bits32.DeleteTree(machine ? NativeMethods.HKEY_LOCAL_MACHINE : NativeMethods.HKEY_CURRENT_USER, ComServerKeyPath);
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
