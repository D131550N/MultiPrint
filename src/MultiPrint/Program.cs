using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;
using MultiPrint.Core;
using MultiPrint.Shell;
using MultiPrint.UI;

namespace MultiPrint
{
    internal static class Program
    {
        private const string Usage =
            "Uso: MultiPrint.exe [arquivos ou pastas...]\n\n" +
            "Abre o MultiPrint com os PDFs informados na lista.\n\n" +
            "  --lista arquivo.txt\n" +
            "      Também abre os caminhos desse arquivo, um por linha.\n\n" +
            "Opções de instalação:\n" +
            "  --register [--all-users] [--no-folders] [--no-sendto] [--windows11-menu | --no-windows11-menu]\n" +
            "      Adiciona \"Imprimir com MultiPrint\" ao menu do botão direito.\n" +
            "      --windows11-menu põe o item também no primeiro menu do Windows 11\n" +
            "      (pede a permissão de administrador uma vez por versão).\n" +
            "  --unregister [--all-users]\n" +
            "      Remove o MultiPrint do menu do botão direito.\n" +
            "  --silent\n" +
            "      Não mostra mensagens (para instaladores).";

        [STAThread]
        private static int Main(string[] args)
        {
            // Opened by the first menu of Windows 11, inside its package: opened again outside it (see Windows11Menu).
            if (Windows11Menu.StartOutsidePackage())
                return 0;

            var paths = new List<string>();
            var lists = new List<string>();
            bool embedding = false, register = false, unregister = false, allUsers = false;
            bool silent = false, noSendTo = false, noFolders = false, help = false, trust = false;
            bool? windows11 = null;

            for (int i = 0; i < args.Length; i++)
            {
                string raw = args[i];
                if (string.IsNullOrEmpty(raw))
                    continue;
                string arg = raw.Trim().Trim('"');
                if (arg.Length == 0)
                    continue;
                switch (arg.ToLowerInvariant())
                {
                    case "-embedding":
                    case "/embedding":
                        embedding = true;
                        continue;
                    case ComServer.ListSwitch:
                        if (i + 1 < args.Length)
                            lists.Add(args[++i].Trim().Trim('"'));
                        continue;
                    case "--register":
                    case "/register":
                        register = true;
                        continue;
                    case "--unregister":
                    case "/unregister":
                        unregister = true;
                        continue;
                    case "--all-users":
                    case "/allusers":
                        allUsers = true;
                        continue;
                    case "--silent":
                    case "/silent":
                        silent = true;
                        continue;
                    case "--no-sendto":
                        noSendTo = true;
                        continue;
                    case "--no-folders":
                        noFolders = true;
                        continue;
                    case "--windows11-menu":
                        windows11 = true;
                        continue;
                    case "--no-windows11-menu":
                        windows11 = false;
                        continue;
                    case Windows11Menu.TrustSwitch:
                        trust = true;
                        continue;
                    case "--help":
                    case "-h":
                    case "/?":
                    case "-?":
                        help = true;
                        continue;
                }

                // Full paths: the window that receives them may have another current folder.
                string full = arg;
                try { full = System.IO.Path.GetFullPath(arg); } catch (Exception) { }
                paths.Add(full);
            }

            // Run as administrator by Opções, to trust the certificate of the first menu of Windows 11: no window.
            if (trust)
                return Windows11Menu.TrustCertificateHere();

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // MultiPrint.Menu.exe: started by Windows for "Imprimir com MultiPrint" (-Embedding), or opened by hand.
            if (embedding)
                return ComServer.Run();
            if (ComServer.IsServerFile(Application.ExecutablePath))
                return ComServer.OpenMainProgram(args);

            if (help)
            {
                MessageBox.Show(Usage, "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }

            if (register || unregister)
                return RunSetupCommand(register, allUsers, silent, !noFolders, !noSendTo, windows11);

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => ReportException(e.Exception, false);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => ReportException(e.ExceptionObject as Exception, true);

            string package = Windows11Menu.CurrentPackage();
            Log.Info("Iniciado com " + paths.Count + " argumento(s)" + (lists.Count > 0 ? " e lista de arquivos" : string.Empty) + "; .NET " + Environment.Version +
                     (IntPtr.Size == 8 ? " 64 bits" : " 32 bits") + "; Windows " + Environment.OSVersion.Version +
                     (package != null ? "; no pacote " + package : string.Empty));

            // The files of the context menu (MultiPrint.Menu.exe writes them to a list: any number fits).
            foreach (string list in lists)
            {
                string[] listed = ComServer.ReadList(list);
                if (listed == null)
                    continue;
                Log.Info("Lista de arquivos: " + listed.Length + " caminho(s)");
                paths.AddRange(listed);
            }

            AppSettings settings = AppSettings.Load();
            using (var instance = new SingleInstance())
            {
                if (!instance.IsPrimary)
                {
                    // Another window is open: hand the files over to it (also brings it to the front).
                    if (instance.TrySend(paths.ToArray(), 5000))
                        return 0;
                    Log.Info("A outra janela do MultiPrint não respondeu; abrindo uma nova.");
                }

                var form = new MainForm(settings, paths);
                if (instance.IsPrimary)
                {
                    instance.PathsReceived = form.ReceiveForwardedPaths;
                    instance.StartServer();
                }

                Application.Run(form);
            }

            return 0;
        }

        private static int RunSetupCommand(bool register, bool allUsers, bool silent, bool folders, bool sendTo, bool? windows11)
        {
            try
            {
                if (register)
                {
                    ShellIntegration.Apply(true, folders, sendTo, allUsers);
                    string menuError = null;
                    if (allUsers)
                    {
                        // "Send to" exists only per user: each user gets it the first time they open MultiPrint.
                        ShellIntegration.SaveMachineDefaults(folders, sendTo);
                    }
                    else
                    {
                        AppSettings settings = AppSettings.Load();
                        settings.SetBool("Integration.Pdf", true);
                        settings.SetBool("Integration.Folder", folders);
                        settings.SetBool("Integration.SendTo", sendTo);
                        if (windows11.HasValue)
                            settings.SetBool(Windows11Menu.SettingName, windows11.Value);
                        settings.Save();
                        menuError = UpdateWindows11Menu(settings, windows11);
                    }

                    if (!silent)
                    {
                        MessageBox.Show("\"" + ShellIntegration.PdfVerbText + "\" foi adicionado ao menu do botão direito dos PDFs, imagens e documentos." +
                                        (menuError != null ? "\n\nNão foi possível pô-lo no primeiro menu do Windows 11:\n" + menuError : string.Empty),
                            "MultiPrint", MessageBoxButtons.OK, menuError != null ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
                    }

                    if (menuError != null)
                        return 2;
                }
                else
                {
                    ShellIntegration.RemoveAll(allUsers);
                    if (!silent)
                        MessageBox.Show("O MultiPrint foi removido do menu do botão direito.", "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }

                return 0;
            }
            catch (Exception ex)
            {
                Log.Error(register ? "Falha ao registrar" : "Falha ao remover o registro", ex);
                if (!silent)
                {
                    string hint = allUsers ? "\n\nPara todos os usuários é preciso executar como administrador." : string.Empty;
                    MessageBox.Show("Não foi possível alterar o menu de contexto:\n" + ex.Message + hint, "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }

                return 1;
            }
        }

        /// <summary>
        /// --register: the first menu of Windows 11 as asked (<paramref name="wanted"/>, which may ask Windows for the
        /// administrator rights), or else as the option of Opções says, without asking anything (the installer runs
        /// --register at every update). Returns the error, or null.
        /// </summary>
        private static string UpdateWindows11Menu(AppSettings settings, bool? wanted)
        {
            if (!Windows11Menu.IsWindows11)
                return null;
            string exe = ShellIntegration.ExecutablePath;
            if (wanted == false)
            {
                Windows11Menu.TurnOff(exe);
                return null;
            }

            if (wanted == null)
            {
                Windows11Menu.EnsureRegistered(exe, settings.GetBool(Windows11Menu.SettingName, false));
                return null;
            }

            string error;
            Windows11Menu.Result result = Windows11Menu.TurnOn(exe, IntPtr.Zero, out error);
            if (result == Windows11Menu.Result.Cancelled)
                error = "a permissão de administrador não foi dada.";
            if (result == Windows11Menu.Result.Cancelled || result == Windows11Menu.Result.Failed)
            {
                settings.SetBool(Windows11Menu.SettingName, false);
                settings.Save();
                return error ?? "erro desconhecido.";
            }

            return null;
        }

        private static int _reporting;

        private static void ReportException(Exception ex, bool fatal)
        {
            Log.Error(fatal ? "Erro fatal" : "Erro não tratado", ex);
            if (Interlocked.Exchange(ref _reporting, 1) == 1)
                return;
            try
            {
                MessageBox.Show(
                    "Ocorreu um erro inesperado no MultiPrint:\n\n" + (ex != null ? ex.Message : "(desconhecido)") +
                    "\n\nDetalhes foram gravados em:\n" + Log.FilePath + (fatal ? "\n\nO programa será fechado." : string.Empty),
                    "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception)
            {
                // Nothing else to do.
            }
            finally
            {
                Interlocked.Exchange(ref _reporting, 0);
            }
        }
    }
}
