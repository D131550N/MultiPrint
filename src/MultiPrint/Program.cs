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
            "Opções de instalação:\n" +
            "  --register [--all-users] [--no-folders] [--no-sendto]\n" +
            "      Adiciona \"Imprimir com MultiPrint\" ao menu do botão direito.\n" +
            "  --unregister [--all-users]\n" +
            "      Remove o MultiPrint do menu do botão direito.\n" +
            "  --silent\n" +
            "      Não mostra mensagens (para instaladores).";

        [STAThread]
        private static int Main(string[] args)
        {
            var paths = new List<string>();
            bool embedding = false, register = false, unregister = false, allUsers = false;
            bool silent = false, noSendTo = false, noFolders = false, help = false;

            foreach (string raw in args)
            {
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

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (help)
            {
                MessageBox.Show(Usage, "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }

            if (register || unregister)
                return RunSetupCommand(register, allUsers, silent, !noFolders, !noSendTo);

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => ReportException(e.Exception, false);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => ReportException(e.ExceptionObject as Exception, true);

            Log.Info("Iniciado " + (embedding ? "pelo menu de contexto" : "normalmente") + " com " + paths.Count + " argumento(s); .NET " + Environment.Version +
                     (IntPtr.Size == 8 ? " 64 bits" : " 32 bits") + "; Windows " + Environment.OSVersion.Version);

            AppSettings settings = AppSettings.Load();
            using (var instance = new SingleInstance())
            {
                if (!instance.IsPrimary && !embedding)
                {
                    // Another window is open: hand the files over to it (also brings it to the front).
                    if (instance.TrySend(paths.ToArray(), 5000))
                        return 0;
                    Log.Info("A outra janela do MultiPrint não respondeu; abrindo uma nova.");
                }

                // Explorer waits for the class object before it hands the files over: register it first,
                // the files that arrive while the window is being built wait in ComServer.
                ComServer.Register();
                var form = new MainForm(settings, paths);
                ComServer.SetReceiver(form.ReceiveShellPaths);

                if (instance.IsPrimary)
                {
                    instance.PathsReceived = form.ReceiveForwardedPaths;
                    instance.StartServer();
                }

                try
                {
                    Application.Run(form);
                }
                finally
                {
                    ComServer.Revoke();
                }
            }

            return 0;
        }

        private static int RunSetupCommand(bool register, bool allUsers, bool silent, bool folders, bool sendTo)
        {
            try
            {
                if (register)
                {
                    ShellIntegration.Apply(true, folders, sendTo, allUsers);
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
                        settings.Save();
                    }

                    if (!silent)
                        MessageBox.Show("\"" + ShellIntegration.PdfVerbText + "\" foi adicionado ao menu do botão direito dos PDFs, imagens e documentos.",
                            "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
