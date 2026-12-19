using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Win32;
using MultiPrint.Core;
using MultiPrint.Native;

namespace MultiPrint.Shell
{
    /// <summary>
    /// "Imprimir com MultiPrint" in the first File Explorer menu of Windows 11, the one shown before "Mostrar mais
    /// opções": an option of Opções, off until the user turns it on. Windows 11 puts there only commands of programs
    /// with package identity, so MultiPrint registers for the current user a small identity package
    /// (installer\menu-windows-11\AppxManifest.xml) whose external location is the MultiPrint folder. Its command is
    /// menu-windows-11\(processor)\MultiPrint.Shell.dll (src\MultiPrint.Shell): Explorer loads it when the menu opens,
    /// and it hands the selected files to MultiPrint.exe.
    ///
    /// The package is signed with a certificate made for each version by build\build-menu-windows-11.ps1, whose private
    /// key is thrown away after signing: it signs nothing else. Windows installs the package only when that certificate
    /// is trusted for the whole computer (Cert:\LocalMachine\TrustedPeople; trusted for the user alone, it refuses with
    /// 0x800B0109), which takes administrator rights. So turning the option on (<see cref="TurnOn"/>) runs a copy of
    /// MultiPrint.exe as administrator, with <see cref="TrustSwitch"/>, once per version: Windows asks the user. The
    /// installer never does, and registering the package itself needs no rights.
    ///
    /// After an update the package of the previous version stays registered, and keeps working (the DLL it names is the
    /// new one), until the user gives the permission for the new certificate (<see cref="Result.NeedsAdministrator"/>).
    /// While the package of this version is registered, the classic verb (see <see cref="ShellIntegration"/>), the menu
    /// of Windows 7 to 10, is hidden from "Mostrar mais opções", which shows the command of the package as well.
    /// </summary>
    internal static class Windows11Menu
    {
        public const string FolderName = "menu-windows-11";

        /// <summary>The Identity Name of AppxManifest.xml.</summary>
        public const string PackageName = "MultiPrint.MenuDoWindows11";

        /// <summary>The Publisher of AppxManifest.xml: the subject of the certificate.</summary>
        public const string Publisher = "CN=MultiPrint";

        /// <summary>The command of MultiPrint.Shell.dll: CLSID_MenuCommand of MultiPrintShell.cpp, in AppxManifest.xml too.</summary>
        public const string CommandClsid = "C59933D7-912D-47A3-8517-35A3C0E553B3";

        /// <summary>Opções, in MultiPrint.ini: the user wants the command in the first menu.</summary>
        public const string SettingName = "Integration.Windows11Menu";

        /// <summary>The copy of MultiPrint.exe that <see cref="TurnOn"/> runs as administrator: see <see cref="TrustCertificateHere"/>.</summary>
        public const string TrustSwitch = "--trust-menu-certificate";

        /// <summary>Given to the copy of MultiPrint.exe that <see cref="StartOutsidePackage"/> starts.</summary>
        private const string RestartedVariable = "MULTIPRINT_FORA_DO_PACOTE";

        private const string StateKeyPath = @"Software\MultiPrint";

        /// <summary>"version|folder" of the last registration; "falhou|version|folder" when it failed.</summary>
        private const string StateValueName = "MenuDoWindows11";

        private const string FailedPrefix = "falhou|";

        private const int PowerShellTimeoutMs = 120000;

        /// <summary>The start of MultiPrint (in the background) and Opções do not change the package at the same time.</summary>
        private static readonly object Gate = new object();

        public enum Result
        {
            /// <summary>Nothing to do.</summary>
            Unchanged,

            /// <summary>The package was registered or removed.</summary>
            Changed,

            /// <summary>The option is on, but the certificate of this version is not trusted yet: <see cref="TurnOn"/> asks for it.</summary>
            NeedsAdministrator,

            /// <summary>The user did not give the administrator rights.</summary>
            Cancelled,

            Failed,
        }

        /// <summary>The first menu of File Explorer exists from Windows 11 (build 22000) on.</summary>
        public static bool IsWindows11 { get { return SystemInfo.WindowsBuild >= 22000; } }

        public static string FolderFor(string exe)
        {
            return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(exe)), FolderName);
        }

        private static string PackageFor(string exe)
        {
            return Path.Combine(FolderFor(exe), "MultiPrint-" + SystemInfo.NativeArchitecture + ".msix");
        }

        private static string CertificateFor(string exe)
        {
            return Path.Combine(FolderFor(exe), "MultiPrint.cer");
        }

        private static string CommandFor(string exe)
        {
            return Path.Combine(Path.Combine(FolderFor(exe), SystemInfo.NativeArchitecture), "MultiPrint.Shell.dll");
        }

        private static string Version
        {
            get { return typeof(Windows11Menu).Assembly.GetName().Version.ToString(3); }
        }

        private static string StateFor(string exe)
        {
            return Version + "|" + Path.GetDirectoryName(Path.GetFullPath(exe));
        }

        /// <summary>Windows 11, and the files of this processor next to <paramref name="exe"/>.</summary>
        public static bool IsAvailable(string exe)
        {
            return IsWindows11 && File.Exists(PackageFor(exe)) && File.Exists(CertificateFor(exe)) && File.Exists(CommandFor(exe));
        }

        /// <summary>The package of this version is registered for this folder: the command is in the first menu.</summary>
        public static bool IsActive(string exe)
        {
            return IsWindows11 && ReadState() == StateFor(exe) && IsRegistered();
        }

        /// <summary>
        /// At startup and with --register (never asks anything): makes the package follow the option. With the option on,
        /// registers the package when this version or this folder is not the one registered (an update, a portable copy
        /// that moved), if the certificate of this version is trusted already (by an earlier start, or for another user
        /// of the computer); else returns <see cref="Result.NeedsAdministrator"/>. A registration that failed is not
        /// tried again for the same version and folder: Opções tries again. With the option off, removes the package.
        /// </summary>
        public static Result EnsureRegistered(string exe, bool wanted)
        {
            if (!IsWindows11)
                return Result.Unchanged;
            lock (Gate)
            {
                var result = Result.Unchanged;
                if (!wanted)
                {
                    if (RegisteredPackage() != null)
                    {
                        Unregister(false);
                        result = Result.Changed;
                    }
                }
                else if (!IsActive(exe) && IsAvailable(exe) && ReadState() != FailedPrefix + StateFor(exe))
                {
                    string error;
                    if (!IsCertificateTrusted(exe))
                        result = Result.NeedsAdministrator;
                    else
                        result = Register(exe, out error) ? Result.Changed : Result.Failed;
                }

                ShellIntegration.SetClassicVerbsHidden(IsActive(exe));
                return result;
            }
        }

        /// <summary>
        /// Opções (the option turned on), the notice after an update, --register --windows11-menu: trusts the
        /// certificate of this version for the computer when it is not yet, through a copy of MultiPrint.exe run as
        /// administrator (Windows asks the user; <paramref name="owner"/> is the window the question belongs to), then
        /// registers the package. Waits for both: call it outside the thread of the windows.
        /// </summary>
        public static Result TurnOn(string exe, IntPtr owner, out string error)
        {
            error = null;
            if (!IsWindows11)
                return Result.Unchanged;
            lock (Gate)
            {
                if (IsActive(exe))
                {
                    ShellIntegration.SetClassicVerbsHidden(true);
                    return Result.Unchanged;
                }

                if (!IsAvailable(exe))
                {
                    error = "Os arquivos do menu do Windows 11 não estão em " + FolderFor(exe) + ".";
                    Log.Info("Menu do Windows 11: arquivos ausentes em " + FolderFor(exe) + " (processador " + SystemInfo.NativeArchitecture + ")");
                    return Result.Failed;
                }

                if (!IsCertificateTrusted(exe))
                {
                    Result trusted = TrustCertificateElevated(exe, owner, out error);
                    if (trusted != Result.Changed)
                        return trusted;
                }

                bool registered = Register(exe, out error);
                ShellIntegration.SetClassicVerbsHidden(IsActive(exe));
                return registered ? Result.Changed : Result.Failed;
            }
        }

        /// <summary>Opções (the option turned off) and --register --no-windows11-menu: removes the package of the current user.</summary>
        public static void TurnOff(string exe)
        {
            if (!IsWindows11)
                return;
            lock (Gate)
            {
                Unregister(false);
                ShellIntegration.SetClassicVerbsHidden(false);
            }
        }

        /// <summary>True when this version of the package is registered for the current user (no PowerShell needed).</summary>
        public static bool IsRegistered()
        {
            string name = RegisteredPackage();
            return name != null && name.StartsWith(PackageName + "_" + Version + ".0_", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The full name of the package registered for the current user ("MultiPrint.MenuDoWindows11_1.2.0.0_x64__..."), or null.</summary>
        public static string RegisteredPackage()
        {
            try
            {
                var id = new NativeMethods.PACKAGE_ID { name = PackageName, publisher = Publisher };
                uint length = 130;
                var family = new StringBuilder((int)length);
                if (NativeMethods.PackageFamilyNameFromId(ref id, ref length, family) != 0)
                    return null;

                uint count = 0, bufferLength = 0;
                int result = NativeMethods.GetPackagesByPackageFamily(family.ToString(), ref count, null, ref bufferLength, null);
                if (result != NativeMethods.ERROR_INSUFFICIENT_BUFFER || count == 0)
                    return null;
                var names = new IntPtr[count];
                var buffer = new char[bufferLength];
                GCHandle pinned = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                try
                {
                    // The names point into the buffer, which stays pinned while they are read.
                    result = NativeMethods.GetPackagesByPackageFamily(family.ToString(), ref count, names, ref bufferLength, buffer);
                    return result == 0 && count > 0 ? Marshal.PtrToStringUni(names[0]) : null;
                }
                finally
                {
                    pinned.Free();
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// The package this process runs in, or null. The command of the first menu runs in one (in the COM surrogate
        /// of Windows), and so does, at first, the MultiPrint.exe it starts: see <see cref="StartOutsidePackage"/>.
        /// </summary>
        public static string CurrentPackage()
        {
            if (!IsWindows11)
                return null;
            try
            {
                uint length = 0;
                if (NativeMethods.GetCurrentPackageFullName(ref length, null) != NativeMethods.ERROR_INSUFFICIENT_BUFFER)
                    return null;
                var name = new StringBuilder((int)length);
                return NativeMethods.GetCurrentPackageFullName(ref length, name) == 0 ? name.ToString() : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Called first thing by MultiPrint.exe. Started by the command of the first menu, it runs in the package of the
        /// menu (Windows puts there the processes of a packaged process) and would close when the package is removed: the
        /// option turned off, an update, uninstalling. MultiPrint.Shell.dll starts it with a policy that takes the
        /// processes it starts out of the package, so it starts itself again, with the same arguments, and returns
        /// true: this process just leaves. The copy, marked with <see cref="RestartedVariable"/>, never starts another
        /// one: if Windows kept it in the package too, it stays there.
        /// </summary>
        public static bool StartOutsidePackage()
        {
            string package = CurrentPackage();
            if (!IsOwnPackage(package))
                return false;
            if (Environment.GetEnvironmentVariable(RestartedVariable) != null)
            {
                Environment.SetEnvironmentVariable(RestartedVariable, null);
                Log.Info("Menu do Windows 11: o MultiPrint reaberto continua no pacote " + package);
                return false;
            }

            try
            {
                var start = new ProcessStartInfo(ShellIntegration.ExecutablePath, ArgumentsOf(Environment.CommandLine))
                {
                    UseShellExecute = false,
                    WorkingDirectory = Environment.CurrentDirectory,
                };
                start.EnvironmentVariables[RestartedVariable] = "1";
                using (Process copy = Process.Start(start))
                {
                    // The command gave this process the right to come to the front; the copy gets it.
                    NativeMethods.AllowSetForegroundWindow(copy.Id);
                    Log.Info("Menu do Windows 11: MultiPrint aberto no pacote " + package + "; reaberto fora dele (processo " + copy.Id + ")");
                }

                return true;
            }
            catch (Exception ex)
            {
                Log.Error("Menu do Windows 11: falha ao reabrir o MultiPrint fora do pacote", ex);
                return false;
            }
        }

        private static bool IsOwnPackage(string fullName)
        {
            return fullName != null && fullName.StartsWith(PackageName + "_", StringComparison.OrdinalIgnoreCase);
        }

        private static bool InOwnPackage()
        {
            return IsOwnPackage(CurrentPackage());
        }

        /// <summary>
        /// The command line without the program, as Windows splits it: "\"C:\x y\MultiPrint.exe\" --lista \"z\"" gives
        /// "--lista \"z\"" (the name of the program ends at the first blank outside quotes).
        /// </summary>
        internal static string ArgumentsOf(string commandLine)
        {
            string s = commandLine ?? string.Empty;
            bool quoted = false;
            int i = 0;
            for (; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"')
                    quoted = !quoted;
                else if (!quoted && (c == ' ' || c == '\t'))
                    break;
            }

            return s.Substring(i).TrimStart(' ', '\t');
        }

        /// <summary>Registers the package of this version for the current user, from this folder. Waits for it.</summary>
        private static bool Register(string exe, out string error)
        {
            error = null;
            string folder = Path.GetDirectoryName(Path.GetFullPath(exe));
            string package = PackageFor(exe);
            if (InOwnPackage())
            {
                // Removing the package would close this very process (see StartOutsidePackage).
                error = "O MultiPrint está aberto dentro do pacote do menu; feche-o e abra-o pelo menu Iniciar.";
                Log.Info("Menu do Windows 11: registro adiado, o MultiPrint roda no pacote " + CurrentPackage());
                return false;
            }

            try
            {
                // The same version is not registered twice, and a portable copy may have moved: the old one goes first.
                string script =
                    "$old = Get-AppxPackage -Name " + Quote(PackageName) + "\n" +
                    "if ($old) { $old | Remove-AppxPackage }\n" +
                    "Add-AppxPackage -Path " + Quote(package) + " -ExternalLocation " + Quote(folder) + "\n" +
                    "$new = Get-AppxPackage -Name " + Quote(PackageName) + "\n" +
                    "if (-not $new) { throw 'O pacote não aparece em Get-AppxPackage.' }\n" +
                    "'Registrado: ' + $new.PackageFullName\n";
                string output;
                if (!RunPowerShell(script, out output))
                {
                    WriteState(FailedPrefix + StateFor(exe));
                    Log.Info("Menu do Windows 11: falha ao registrar " + package + ":\n" + output);
                    error = ErrorOf(output);
                    return false;
                }

                // A package of another version (a folder left by another build) would be registered again at every start.
                if (!IsRegistered())
                {
                    WriteState(FailedPrefix + StateFor(exe));
                    Log.Info("Menu do Windows 11: " + output + ", mas não é o pacote da versão " + Version + " (" + RegisteredPackage() + ")");
                    error = "O Windows registrou outro pacote: " + RegisteredPackage();
                    return false;
                }

                WriteState(StateFor(exe));
                Log.Info("Menu do Windows 11: " + output + " (pasta " + folder + ")");
                return true;
            }
            catch (Exception ex)
            {
                WriteState(FailedPrefix + StateFor(exe));
                Log.Error("Menu do Windows 11: falha ao registrar " + package, ex);
                error = ex.Message;
                return false;
            }
        }

        /// <summary>The message of the error that stopped the script ("Erro: ..."), else all it wrote.</summary>
        private static string ErrorOf(string output)
        {
            foreach (string line in (output ?? string.Empty).Split('\n'))
            {
                if (line.StartsWith("Erro: ", StringComparison.Ordinal))
                    return line.Substring(6).Trim();
            }

            return (output ?? string.Empty).Trim();
        }

        /// <summary>
        /// Removes the package of the current user, or with <paramref name="allUsers"/> (uninstalling for all users, as
        /// administrator) of every user. The certificate stays trusted: other users may have the package of this version,
        /// and its private key no longer exists, so it lets nothing else in.
        /// </summary>
        public static void Unregister(bool allUsers)
        {
            if (!IsWindows11)
                return;
            if (!allUsers && ReadState() == null && RegisteredPackage() == null)
                return; // nothing to remove: no need for PowerShell
            if (!allUsers && InOwnPackage())
            {
                Log.Info("Menu do Windows 11: remoção adiada, o MultiPrint roda no pacote " + CurrentPackage());
                return;
            }

            try
            {
                string all = allUsers ? " -AllUsers" : string.Empty;
                string script =
                    "$old = @(Get-AppxPackage" + all + " -Name " + Quote(PackageName) + ")\n" +
                    "if ($old.Count -gt 0) { $old | Remove-AppxPackage" + all + "; 'Removido: ' + ($old.PackageFullName -join ', ') } else { 'Nada a remover' }\n";
                string output;
                if (RunPowerShell(script, out output))
                    Log.Info("Menu do Windows 11: " + output + (allUsers ? " (todos os usuários)" : string.Empty));
                else
                    Log.Info("Menu do Windows 11: falha ao remover o pacote:\n" + output);
                DeleteState();
            }
            catch (Exception ex)
            {
                Log.Error("Menu do Windows 11: falha ao remover", ex);
            }
        }

        // ------------------------------------------------------------------ certificate

        /// <summary>menu-windows-11\MultiPrint.cer next to <paramref name="exe"/>, made by build-menu-windows-11.ps1.</summary>
        private static X509Certificate2 LoadCertificate(string exe)
        {
            string file = CertificateFor(exe);
            var certificate = new X509Certificate2(File.ReadAllBytes(file));
            if (!IsOurs(certificate) || certificate.HasPrivateKey)
                throw new InvalidOperationException("Certificado inesperado em " + file + ": " + certificate.Subject);
            return certificate;
        }

        /// <summary>Self-signed, subject CN=MultiPrint.</summary>
        private static bool IsOurs(X509Certificate2 certificate)
        {
            return certificate.Subject == Publisher && certificate.Issuer == Publisher;
        }

        private static X509Store MachineStore()
        {
            return new X509Store(StoreName.TrustedPeople, StoreLocation.LocalMachine);
        }

        /// <summary>The certificate of this version is trusted for the whole computer (reading the store needs no rights).</summary>
        public static bool IsCertificateTrusted(string exe)
        {
            try
            {
                X509Certificate2 certificate = LoadCertificate(exe);
                X509Store store = MachineStore();
                store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
                try
                {
                    return store.Certificates.Find(X509FindType.FindByThumbprint, certificate.Thumbprint, false).Count > 0;
                }
                finally
                {
                    store.Close();
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Runs MultiPrint.exe <see cref="TrustSwitch"/> as administrator: Windows shows its question (UAC) to the user,
        /// over <paramref name="owner"/>. <see cref="Result.Changed"/> once the certificate is trusted.
        /// </summary>
        private static Result TrustCertificateElevated(string exe, IntPtr owner, out string error)
        {
            error = null;
            var start = new ProcessStartInfo(Path.GetFullPath(exe), TrustSwitch)
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(exe)),
                ErrorDialog = owner != IntPtr.Zero, // the window the question of Windows belongs to
                ErrorDialogParentHandle = owner,
            };
            try
            {
                Log.Info("Menu do Windows 11: pedindo a permissão de administrador para confiar no certificado");
                using (Process process = Process.Start(start))
                {
                    if (process == null || !process.WaitForExit(60000))
                    {
                        error = "O MultiPrint como administrador não terminou.";
                        return Result.Failed;
                    }

                    if (process.ExitCode == 0 && IsCertificateTrusted(exe))
                        return Result.Changed;
                    error = "O certificado do menu não foi aceito (código " + process.ExitCode + "; detalhes em " + Log.FilePath + ").";
                    Log.Info("Menu do Windows 11: " + error);
                    return Result.Failed;
                }
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode == NativeMethods.ERROR_CANCELLED)
                {
                    Log.Info("Menu do Windows 11: a permissão de administrador não foi dada");
                    return Result.Cancelled;
                }

                Log.Error("Menu do Windows 11: falha ao abrir o MultiPrint como administrador", ex);
                error = ex.Message;
                return Result.Failed;
            }
            catch (Exception ex)
            {
                Log.Error("Menu do Windows 11: falha ao abrir o MultiPrint como administrador", ex);
                error = ex.Message;
                return Result.Failed;
            }
        }

        /// <summary>
        /// MultiPrint.exe <see cref="TrustSwitch"/>, run as administrator by <see cref="TurnOn"/>: trusts for the whole
        /// computer the certificate next to this exe (nothing given on the command line), and removes those of earlier
        /// versions, which keep no private key either. Returns the exit code.
        /// </summary>
        public static int TrustCertificateHere()
        {
            try
            {
                X509Certificate2 certificate = LoadCertificate(ShellIntegration.ExecutablePath);
                X509Store store = MachineStore();
                store.Open(OpenFlags.ReadWrite);
                try
                {
                    foreach (X509Certificate2 old in store.Certificates)
                    {
                        if (IsOurs(old) && !string.Equals(old.Thumbprint, certificate.Thumbprint, StringComparison.OrdinalIgnoreCase))
                        {
                            store.Remove(old);
                            Log.Info("Menu do Windows 11: certificado " + old.Thumbprint + ", de outra versão, removido do computador");
                        }
                    }

                    if (store.Certificates.Find(X509FindType.FindByThumbprint, certificate.Thumbprint, false).Count == 0)
                        store.Add(certificate);
                }
                finally
                {
                    store.Close();
                }

                Log.Info("Menu do Windows 11: certificado " + certificate.Thumbprint + " confiável para o computador");
                return 0;
            }
            catch (Exception ex)
            {
                Log.Error("Menu do Windows 11: falha ao confiar no certificado (como administrador)", ex);
                return 1;
            }
        }

        // ------------------------------------------------------------------ PowerShell (Appx module of Windows)

        /// <summary>A PowerShell string literal: single quotes, the ones inside doubled.</summary>
        private static string Quote(string text)
        {
            return "'" + text.Replace("'", "''") + "'";
        }

        /// <summary>
        /// Runs the statements (one per line of <paramref name="body"/>) hidden in Windows PowerShell 5.1, part of
        /// Windows 11 with its Appx module. What they write, and the message of an error that stops them, go to
        /// <paramref name="output"/>.
        /// </summary>
        private static bool RunPowerShell(string body, out string output)
        {
            // A readable command line (no -EncodedCommand): one line, single quotes only. No progress bars, which
            // would come as XML on the error stream; output in UTF-8, for folder names in any language.
            string script =
                "$ProgressPreference = 'SilentlyContinue'; $ErrorActionPreference = 'Stop'; " +
                "try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false } catch { }; " +
                "try { " + body.Trim().Replace("\n", "; ") + " } catch { 'Erro: ' + $_.Exception.Message; exit 1 }";
            if (script.IndexOf('"') >= 0 || script.IndexOf('\r') >= 0)
                throw new ArgumentException("Comando do PowerShell com aspas duplas ou quebra de linha: " + script);
            string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            var start = new ProcessStartInfo(powershell, "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + script + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            var text = new StringBuilder();
            DataReceivedEventHandler collect = (s, e) =>
            {
                if (e.Data != null)
                {
                    lock (text)
                        text.AppendLine(e.Data);
                }
            };
            using (var process = new Process { StartInfo = start })
            {
                process.OutputDataReceived += collect;
                process.ErrorDataReceived += collect;
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                if (!process.WaitForExit(PowerShellTimeoutMs))
                {
                    try { process.Kill(); } catch (Exception) { }
                    lock (text)
                        output = (text + "(sem resposta em " + PowerShellTimeoutMs / 1000 + " s)").Trim();
                    return false;
                }

                process.WaitForExit(); // both streams are complete
                lock (text)
                    output = text.ToString().Trim();
                return process.ExitCode == 0;
            }
        }

        // ------------------------------------------------------------------ state

        private static string ReadState()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(StateKeyPath))
                    return key != null ? key.GetValue(StateValueName) as string : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void WriteState(string state)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(StateKeyPath))
                    key.SetValue(StateValueName, state);
            }
            catch (Exception ex)
            {
                Log.Error("Menu do Windows 11: falha ao gravar o estado", ex);
            }
        }

        private static void DeleteState()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(StateKeyPath, true))
                {
                    if (key != null)
                        key.DeleteValue(StateValueName, false);
                }
            }
            catch (Exception)
            {
            }
        }
    }
}
