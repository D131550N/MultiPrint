using System;
using System.Threading;
using System.Windows.Forms;
using MultiPrint.Core;
using MultiPrint.Shell;

namespace MultiPrint.UI
{
    /// <summary>
    /// Turns "Imprimir com MultiPrint" in the first menu of Windows 11 on or off (see <see cref="Windows11Menu"/>) for
    /// Opções and for the notice of the main window: in the background, since Windows asks for the administrator rights
    /// and registering the package takes a few seconds.
    /// </summary>
    internal static class Windows11MenuUi
    {
        public const string RefusedText = "Sem a permissão de administrador, o MultiPrint continua só em \"Mostrar mais opções\".";

        /// <summary>
        /// Explorer shows the command of a package registered just now only in the windows it opens afterwards (seen on
        /// Windows 11 24H2): the ones already open show it once closed and opened again.
        /// </summary>
        public const string NewWindowsText = "Ele aparece nas janelas do Explorador abertas a partir de agora; as que já estavam abertas mostram o item depois de fechadas e abertas de novo.";

        /// <summary><paramref name="done"/> runs on the thread of <paramref name="owner"/>, with the result and the error.</summary>
        public static void Change(Control owner, bool on, Action<Windows11Menu.Result, string> done)
        {
            string exe = ShellIntegration.ExecutablePath;
            IntPtr window = owner.Handle; // the question of Windows (UAC) goes over this window
            var thread = new Thread(() =>
            {
                var result = Windows11Menu.Result.Failed;
                string error = null;
                try
                {
                    if (on)
                    {
                        result = Windows11Menu.TurnOn(exe, window, out error);
                    }
                    else
                    {
                        Windows11Menu.TurnOff(exe);
                        result = Windows11Menu.Result.Changed;
                    }
                }
                catch (Exception ex)
                {
                    Log.Error("Menu do Windows 11: falha ao mudar", ex);
                    error = ex.Message;
                }

                try
                {
                    owner.BeginInvoke((MethodInvoker)delegate { done(result, error); });
                }
                catch (InvalidOperationException)
                {
                    // The window closed meanwhile.
                }
            })
            { IsBackground = true, Name = "MultiPrint menu do Windows 11" };
            thread.SetApartmentState(ApartmentState.STA); // ShellExecuteEx (runas) wants a single-threaded apartment
            thread.Start();
        }

        /// <summary>Tells the user why the first menu was not turned on; nothing when it was.</summary>
        public static void Report(IWin32Window owner, Windows11Menu.Result result, string error)
        {
            if (result == Windows11Menu.Result.Cancelled)
            {
                MessageBox.Show(owner, RefusedText, "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else if (result == Windows11Menu.Result.Failed)
            {
                MessageBox.Show(owner,
                    "Não foi possível pôr o MultiPrint no primeiro menu do Windows 11:\n" + (error ?? "erro desconhecido") +
                    "\n\nEle continua em \"Mostrar mais opções\". Detalhes em:\n" + Log.FilePath,
                    "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
