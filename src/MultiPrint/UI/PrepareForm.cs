using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MultiPrint.UI
{
    /// <summary>
    /// Shown when printing starts while Word, Excel or PowerPoint files are still being converted to PDF: a progress
    /// bar until they are ready. Closes by itself (OK); Cancelar gives up printing, the conversions go on.
    /// </summary>
    internal sealed class PrepareForm : CardDialog
    {
        private readonly List<PrintItem> _items;
        private readonly ProgressBar _bar;
        private readonly Label _detail;
        private readonly Timer _timer = new Timer { Interval = 200 };

        public PrepareForm(List<PrintItem> items)
            : base("Preparando os documentos", Ui.S(480))
        {
            _items = items;
            string title = items.Count == 1 ? "Convertendo 1 documento" : "Convertendo " + items.Count.ToString("N0") + " documentos";
            PictureBox badge;
            int y = AddHeader(Icons.PrintBadge(BadgeSize), title,
                "Arquivos do Word, Excel e PowerPoint viram PDF antes de ir para a impressora. A impressão começa assim que terminar.", out badge);

            y += Ui.S(16);
            _bar = new ProgressBar
            {
                Location = new Point(TextLeft, y),
                Size = new Size(TextWidth, Ui.S(18)),
                Maximum = items.Count,
                Style = ProgressBarStyle.Continuous,
            };
            Controls.Add(_bar);
            y = _bar.Bottom + Ui.S(8);
            _detail = AddText(" ", Font, Ui.MutedText, TextLeft, y, TextWidth);
            _detail.AutoEllipsis = true;
            y = _detail.Bottom + Ui.S(20);

            AddFooter(y);
            Button cancel = AddFooterButton("Cancelar", false);
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;

            _timer.Tick += (s, e) => Poll();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Poll();
            _timer.Start();
        }

        private void Poll()
        {
            int done = 0;
            PrintItem current = null;
            foreach (PrintItem item in _items)
            {
                if (!item.IsPreparing)
                    done++;
                else if (item.ConversionStarted)
                    current = item;
            }

            _bar.Value = Math.Min(_bar.Maximum, done);
            _detail.Text = current != null
                ? "Convertendo " + (done + 1).ToString("N0") + " de " + _items.Count.ToString("N0") + ": " + current.Name
                : "Aguardando o Office...";
            if (done >= _items.Count)
            {
                _timer.Stop();
                DialogResult = DialogResult.OK;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
