using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Media;
using System.Windows.Forms;
using MultiPrint.Core;

namespace MultiPrint.UI
{
    /// <summary>How a print run ended.</summary>
    internal enum CompletionKind
    {
        /// <summary>Every file went to the printer.</summary>
        Success,

        /// <summary>Something went to the printer, but some files (or pages) had a problem.</summary>
        Warning,

        /// <summary>Nothing went to the printer.</summary>
        Failed,

        /// <summary>The user canceled.</summary>
        Canceled,
    }

    /// <summary>
    /// The end of a print run, in the look of the main window: a status badge, what went to which printer, the files
    /// that had a problem and the next steps (open the print queue, clear the list).
    /// </summary>
    internal sealed class CompletionForm : CardDialog
    {
        private readonly CompletionKind _kind;
        private readonly string _printerName;

        public CompletionForm(CompletionKind kind, int filesSent, int filesTotal, long pagesSent, string printerName, IList<string> problems)
            : base("MultiPrint", Ui.S(500))
        {
            _kind = kind;
            _printerName = printerName;
            problems = problems ?? new List<string>();

            string printer = Quote(printerName);
            string title, body;
            bool stats = false, clear = false;
            switch (kind)
            {
                case CompletionKind.Success:
                    title = "Impressão enviada";
                    body = (filesSent == 1 ? "O arquivo foi" : "Todos os arquivos foram") + " para a fila da impressora " + printer + ".";
                    stats = clear = true;
                    break;

                case CompletionKind.Warning:
                    if (filesSent < filesTotal)
                    {
                        title = "Alguns arquivos não foram impressos";
                        body = filesSent.ToString("N0") + " de " + Ui.Plural(filesTotal, "arquivo", "arquivos") + (filesSent == 1 ? " foi" : " foram") +
                               " para a fila da impressora " + printer + ". Veja abaixo o que aconteceu com os outros.";
                    }
                    else
                    {
                        title = "Impressão enviada, com avisos";
                        body = (filesSent == 1 ? "O arquivo foi" : "Todos os arquivos foram") + " para a fila da impressora " + printer + ", mas houve avisos.";
                    }

                    stats = clear = true;
                    break;

                case CompletionKind.Failed:
                    title = "Nenhum arquivo foi impresso";
                    body = "Nada foi enviado para a impressora " + printer + "." +
                           (problems.Count == 0 ? string.Empty : problems.Count == 1 ? " Veja o motivo abaixo." : " Veja os motivos abaixo.");
                    break;

                default:
                    title = "Impressão cancelada";
                    body = filesSent == 0
                        ? "Nenhum arquivo chegou a ser enviado para a impressora."
                        : Ui.Plural(filesSent, "arquivo enviado", "arquivos enviados") + " (" + Ui.Plural((int)Math.Min(int.MaxValue, pagesSent), "página", "páginas") +
                          ") antes do cancelamento " + (filesSent == 1 ? "continua" : "continuam") + " na fila da impressora " + printer + ". Para " +
                          (filesSent == 1 ? "tirá-lo" : "tirá-los") + " de lá, abra a fila da impressora.";
                    break;
            }

            PictureBox badge;
            int y = AddHeader(Icons.StatusBadge(BadgeSize, kind), title, body, out badge);

            if (stats)
            {
                y += Ui.S(16);
                var files = new StatTile(filesSent.ToString("N0"), filesSent == 1 ? "arquivo" : "arquivos") { Location = new Point(TextLeft, y) };
                var pages = new StatTile(pagesSent.ToString("N0"), pagesSent == 1 ? "página" : "páginas") { Location = new Point(files.Right + Ui.S(10), y) };
                Controls.Add(files);
                Controls.Add(pages);
                y = files.Bottom;
            }

            if (problems.Count > 0)
            {
                y += Ui.S(16);
                NoteTone tone = kind == CompletionKind.Failed ? NoteTone.Error : kind == CompletionKind.Warning ? NoteTone.Warning : NoteTone.Neutral;
                string heading = problems.Count == 1 ? "Arquivo com problema" : "Arquivos com problema (" + problems.Count.ToString("N0") + ")";
                var note = new NoteBox(tone, heading, problems, "A coluna \"Situação\" da lista mostra todos.", TextWidth, Font) { Location = new Point(TextLeft, y) };
                Controls.Add(note);
                y = note.Bottom;
            }

            // Footer: the same light band as the bottom of the main window, with the buttons on the right.
            AddFooter(Math.Max(y, badge.Bottom) + Ui.S(24));

            Button ok = AddFooterButton("OK", true);
            ok.DialogResult = DialogResult.OK;

            if (clear)
            {
                Button clearButton = AddFooterButton("Limpar a lista", false);
                clearButton.Click += (s, e) =>
                {
                    ClearListRequested = true;
                    DialogResult = DialogResult.OK;
                };
                ToolTips.SetToolTip(clearButton, "Tira todos os arquivos da lista, para começar outra impressão.");
            }

            if (filesSent > 0 && !string.IsNullOrEmpty(printerName))
                AddFooterLink("Abrir a fila da impressora", "Mostra os trabalhos que estão na fila da impressora " + printer + ".", (s, e) => OpenQueue());

            AcceptButton = ok;
            CancelButton = ok;
        }

        /// <summary>The user chose "Limpar a lista".</summary>
        public bool ClearListRequested { get; private set; }

        /// <summary>
        /// The printer name in quotes, with non-breaking spaces so that it is not split across lines
        /// ("Impressora do escritório").
        /// </summary>
        public static string Quote(string printerName)
        {
            return "\"" + (printerName ?? string.Empty).Replace(' ', '\u00A0') + "\"";
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                if (_kind == CompletionKind.Warning || _kind == CompletionKind.Failed)
                    SystemSounds.Exclamation.Play();
                else
                    SystemSounds.Asterisk.Play();
            }
            catch (Exception)
            {
                // No sound: nothing to do.
            }
        }

        private void OpenQueue()
        {
            try
            {
                var info = new ProcessStartInfo("rundll32.exe", "printui.dll,PrintUIEntry /o /n \"" + _printerName + "\"") { UseShellExecute = false };
                using (Process.Start(info))
                {
                }
            }
            catch (Exception ex)
            {
                Log.Error("Não foi possível abrir a fila da impressora " + _printerName, ex);
                MessageBox.Show(this, "Não foi possível abrir a fila de impressão:\n" + ex.Message, "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
