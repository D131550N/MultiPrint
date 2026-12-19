using System;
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
    /// opções". Windows 11 puts there only commands of programs with package identity, so MultiPrint registers for the
    /// current user a small identity package (installer\menu-windows-11\AppxManifest.xml) whose external location is
    /// the MultiPrint folder. Its command is menu-windows-11\(processor)\MultiPrint.Shell.dll (src\MultiPrint.Shell):
    /// Explorer loads it when the menu opens, and it hands the selected files to MultiPrint.exe.
    ///
    /// The package is signed with a certificate made for each version by build\build-menu-windows-11.ps1, whose private
    /// key is thrown away after signing. MultiPrint trusts its public part, menu-windows-11\MultiPrint.cer, only for
    /// the current user (Cert:\CurrentUser\TrustedPeople), so no administrator rights are needed. The classic verb
    /// (see <see cref="ShellIntegration"/>) stays: it is the menu of Windows 7 to 10 and of "Mostrar mais opções".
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

        private const string StateKeyPath = @"Software\MultiPrint";

        /// <summary>"version|folder" of the last registration; "falhou|version|folder" when it failed.</summary>
        private const string StateValueName = "MenuDoWindows11";

        private const string FailedPrefix = "falhou|";

        private const int PowerShellTimeoutMs = 120000;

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

        /// <summary>
        /// At startup: registers the package when it is missing, or when this version or folder is not the one
        /// registered last (an update, a portable copy that moved). A registration that failed is not tried again for
        /// the same version and folder; the Options dialog tries again (<see cref="Update"/>).
        /// </summary>
        public static bool EnsureRegistered(string exe)
        {
            if (!IsAvailable(exe))
                return false;
            string state = ReadState();
            string wanted = StateFor(exe);
            if (state == FailedPrefix + wanted || (state == wanted && IsRegistered()))
                return false;
            return Register(exe);
        }

        /// <summary>
        /// From the Options dialog and --register (for the current user): registers the package, unless this version
        /// is registered already, or removes it.
        /// </summary>
        public static void Update(string exe, bool wanted)
        {
            if (!IsWindows11)
                return;
            if (!wanted)
                Unregister(false);
            else if (IsAvailable(exe) && !(ReadState() == StateFor(exe) && IsRegistered()))
                Register(exe);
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
        /// The package this process runs in, or null. MultiPrint itself never runs in one: only the command of the
        /// first menu does (in the COM surrogate of Windows), and the log tells whether MultiPrint.exe, which it
        /// starts, got the package as well.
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

        /// <summary>Trusts the certificate of this version for the current user and registers its package. Waits for it.</summary>
        public static bool Register(string exe)
        {
            if (!IsWindows11)
                return false;
            if (!IsAvailable(exe))
            {
                Log.Info("Menu do Windows 11: arquivos ausentes em " + FolderFor(exe) + " (processador " + SystemInfo.NativeArchitecture + ")");
                return false;
            }

            string folder = Path.GetDirectoryName(Path.GetFullPath(exe));
            string package = PackageFor(exe);
            try
            {
                string thumbprint = TrustCertificate(CertificateFor(exe));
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
                    return false;
                }

                // A package of another version (a folder left by another build) would be registered again at every start.
                if (!IsRegistered())
                {
                    WriteState(FailedPrefix + StateFor(exe));
                    Log.Info("Menu do Windows 11: " + output + ", mas não é o pacote da versão " + Version + " (" + RegisteredPackage() + ")");
                    return false;
                }

                WriteState(StateFor(exe));
                Log.Info("Menu do Windows 11: " + output + " (pasta " + folder + ")");
                RemoveCertificates(thumbprint);
                return true;
            }
            catch (Exception ex)
            {
                WriteState(FailedPrefix + StateFor(exe));
                Log.Error("Menu do Windows 11: falha ao registrar " + package, ex);
                return false;
            }
        }

        /// <summary>
        /// Removes the package of the current user, or with <paramref name="allUsers"/> (uninstalling for all users, as
        /// administrator) of every user, and the certificates MultiPrint trusted for the current user.
        /// </summary>
        public static void Unregister(bool allUsers)
        {
            if (!IsWindows11)
                return;
            if (!allUsers && ReadState() == null && RegisteredPackage() == null)
                return; // nothing to remove: no need for PowerShell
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
                RemoveCertificates(null);
                DeleteState();
            }
            catch (Exception ex)
            {
                Log.Error("Menu do Windows 11: falha ao remover", ex);
            }
        }

        // ------------------------------------------------------------------ certificate

        /// <summary>Trusts the certificate of the package for the current user; returns its thumbprint.</summary>
        private static string TrustCertificate(string file)
        {
            var certificate = new X509Certificate2(File.ReadAllBytes(file));
            if (!IsOurs(certificate))
                throw new InvalidOperationException("Certificado inesperado em " + file + ": " + certificate.Subject);
            var store = new X509Store(StoreName.TrustedPeople, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadWrite);
            try
            {
                if (store.Certificates.Find(X509FindType.FindByThumbprint, certificate.Thumbprint, false).Count == 0)
                {
                    store.Add(certificate);
                    Log.Info("Menu do Windows 11: certificado " + certificate.Thumbprint + " confiável para este usuário");
                }
            }
            finally
            {
                store.Close();
            }

            return certificate.Thumbprint;
        }

        /// <summary>Made by build-menu-windows-11.ps1: self-signed, subject CN=MultiPrint.</summary>
        private static bool IsOurs(X509Certificate2 certificate)
        {
            return certificate.Subject == Publisher && certificate.Issuer == Publisher;
        }

        /// <summary>The certificates MultiPrint trusted (those of earlier versions, or all with null) leave the user's store.</summary>
        private static void RemoveCertificates(string keep)
        {
            try
            {
                var store = new X509Store(StoreName.TrustedPeople, StoreLocation.CurrentUser);
                store.Open(OpenFlags.ReadWrite);
                try
                {
                    foreach (X509Certificate2 certificate in store.Certificates)
                    {
                        if (IsOurs(certificate) && !string.Equals(certificate.Thumbprint, keep, StringComparison.OrdinalIgnoreCase))
                        {
                            store.Remove(certificate);
                            Log.Info("Menu do Windows 11: certificado " + certificate.Thumbprint + " removido");
                        }
                    }
                }
                finally
                {
                    store.Close();
                }
            }
            catch (Exception ex)
            {
                Log.Error("Menu do Windows 11: falha ao remover certificados", ex);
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
