using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MultiPrint.UI
{
    /// <summary>What is about to be printed, for <see cref="ConfirmPrintForm"/>.</summary>
    internal sealed class PrintSummary
    {
        public PrintSummary()
        {
            Settings = new List<KeyValuePair<string, string>>();
            Skipped = new List<string>();
            Copies = 1;
        }

        public int Files { get; set; }

        /// <summary>Pages of each copy.</summary>
        public long Pages { get; set; }

        /// <summary>Some files are still being read, so <see cref="Pages"/> is a minimum.</summary>
        public bool PagesUnknown { get; set; }

        public int Copies { get; set; }

        /// <summary>Fewest and most copies of a file, when some files have their own number of copies.</summary>
        public int MinCopies { get; set; }

        public int MaxCopies { get; set; }

        public bool Collate { get; set; }

        public string PrinterName { get; set; }

        /// <summary>Label and value of the main options (paper, two-sided, color...).</summary>
        public List<KeyValuePair<string, string>> Settings { get; private set; }

        /// <summary>Files left out, as "name: reason".</summary>
        public List<string> Skipped { get; private set; }
    }

    /// <summary>
    /// The check before printing: how many files and pages go to which printer, the main options and the files that
    /// will be left out, with "Não perguntar de novo".
    /// </summary>
    internal sealed class ConfirmPrintForm : CardDialog
    {
        private readonly CheckBox _dontAsk;

        public ConfirmPrintForm(PrintSummary summary)
            : base("Confirmar impressão", Ui.S(520))
        {
            string title = "Imprimir " + Ui.Plural(summary.Files, "arquivo", "arquivos") + "?";
            string body = "Confira o resumo antes de enviar para a impressora.";
            PictureBox badge;
            int y = AddHeader(Icons.PrintBadge(BadgeSize), title, body, out badge);

            // Numbers first: files, pages and, when more than one, copies.
            y += Ui.S(16);
            string pages = summary.PagesUnknown
                ? (summary.Pages > 0 ? summary.Pages.ToString("N0") + "+" : "?")
                : summary.Pages.ToString("N0");
            var tiles = new List<StatTile>
            {
                new StatTile(summary.Files.ToString("N0"), summary.Files == 1 ? "arquivo" : "arquivos"),
                new StatTile(pages, summary.Pages == 1 && !summary.PagesUnknown ? "página" : "páginas"),
            };
            if (summary.MinCopies > 0 && summary.MinCopies != summary.MaxCopies)
                tiles.Add(new StatTile(summary.MinCopies.ToString("N0") + "\u2013" + summary.MaxCopies.ToString("N0"), "cópias por arquivo"));
            else if (Math.Max(summary.Copies, summary.MaxCopies) > 1)
                tiles.Add(new StatTile(Math.Max(summary.Copies, summary.MaxCopies).ToString("N0"), summary.Collate ? "cópias agrupadas" : "cópias sem agrupar"));
            int x = TextLeft;
            foreach (StatTile tile in tiles)
            {
                tile.Location = new Point(x, y);
                Controls.Add(tile);
                x = tile.Right + Ui.S(10);
            }

            if (summary.PagesUnknown)
                ToolTips.SetToolTip(tiles[1], "Alguns arquivos ainda estão sendo lidos: o total pode ser maior.");
            y = tiles[0].Bottom + Ui.S(12);

            var settings = new SummaryBox(TextWidth, Font) { Location = new Point(TextLeft, y) };
            settings.Add("Impressora", summary.PrinterName);
            foreach (KeyValuePair<string, string> row in summary.Settings)
                settings.Add(row.Key, row.Value);
            Controls.Add(settings);
            y = settings.Bottom;

            if (summary.Skipped.Count > 0)
            {
                y += Ui.S(12);
                string heading = summary.Skipped.Count == 1
                    ? "1 arquivo vai ficar de fora"
                    : summary.Skipped.Count.ToString("N0") + " arquivos vão ficar de fora";
                var note = new NoteBox(NoteTone.Warning, heading, summary.Skipped, "A coluna \"Situação\" da lista mostra todos.", TextWidth, Font)
                {
                    Location = new Point(TextLeft, y),
                };
                Controls.Add(note);
                y = note.Bottom;
            }

            AddFooter(Math.Max(y, badge.Bottom) + Ui.S(24));

            Button print = AddFooterButton("Imprimir", true, Ui.HighContrast ? null : Icons.Printer(Ui.S(16), Color.White, Ui.Accent));
            print.DialogResult = DialogResult.OK;
            Button cancel = AddFooterButton("Cancelar", false);
            cancel.DialogResult = DialogResult.Cancel;

            _dontAsk = AddFooterCheck("Não perguntar de novo", "A confirmação pode ser ligada de novo em Opções.");

            AcceptButton = print;
            CancelButton = cancel;
        }

        /// <summary>"Não perguntar de novo" is checked.</summary>
        public bool DontAskAgain { get { return _dontAsk.Checked; } }
    }
}
