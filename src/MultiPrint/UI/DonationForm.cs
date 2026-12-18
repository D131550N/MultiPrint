using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MultiPrint.Core;

namespace MultiPrint.UI
{
    /// <summary>
    /// "Doe um café": thanks for using MultiPrint and a Pix of any amount to support it, with the QR code, the random
    /// key and the copy-and-paste code, already identified as a MultiPrint donation.
    /// </summary>
    internal sealed class DonationForm : CardDialog
    {
        private readonly Timer _copiedTimer = new Timer { Interval = 2000 };
        private LinkLabel _copied;

        public DonationForm()
            : base("Doe um café", Ui.S(640))
        {
            PictureBox badge;
            int y = AddHeader(Icons.CoffeeBadge(BadgeSize), "Obrigado por usar o MultiPrint!",
                "Ele é gratuito, sem propaganda e feito por um desenvolvedor independente. Se ele poupa o seu tempo, " +
                "apoie com um café: qualquer valor ajuda a manter o MultiPrint atualizado e com novidades.", out badge);
            y += Ui.S(20);

            // The QR code on the left, how to pay on the right.
            var qr = new QrCodeBox(PixCode.Rows, PixCode.Size, Math.Max(3, Ui.S(4)))
            {
                Location = new Point(TextLeft, y),
                AccessibleName = "QR Code do Pix para doar ao MultiPrint",
            };
            Controls.Add(qr);

            int columnLeft = qr.Right + Ui.S(24);
            int columnWidth = TextLeft + TextWidth - columnLeft;
            Label title = AddText("Pix de qualquer valor", OwnFont(Ui.TitleFont(1.5f)), Ui.HeadingText, columnLeft, y + Ui.S(2), columnWidth);
            var steps = new StepList(columnWidth, Font,
                "Abra o app do seu banco e escolha pagar com Pix pelo QR Code.",
                "Aponte a câmera para o código ao lado e digite o valor que quiser.",
                "Confirme: o Pix já vai identificado como doação para o MultiPrint.")
            {
                Location = new Point(columnLeft, title.Bottom + Ui.S(10)),
            };
            Controls.Add(steps);
            Label thanks = AddText("Muito obrigado pelo apoio!", OwnFont(new Font(Font, FontStyle.Bold)), Icons.Coffee,
                columnLeft, steps.Bottom + Ui.S(14), columnWidth);
            if (Ui.HighContrast)
                thanks.ForeColor = SystemColors.WindowText;
            y = Math.Max(qr.Bottom, thanks.Bottom) + Ui.S(20);

            // The key and the copy-and-paste code, for whoever pays on the computer.
            var box = new CopyBox(TextWidth, Font) { Location = new Point(TextLeft, y) };
            box.AddRow("Chave aleatória", PixCode.Key, NewCopyLink("Copia a chave aleatória do Pix.", PixCode.Key));
            box.AddRow("Pix Copia e Cola", PixCode.Payload, NewCopyLink(
                "Copia o código para colar no app ou no site do banco, na opção Pix Copia e Cola.", PixCode.Payload));
            Controls.Add(box);
            y = box.Bottom + Ui.S(24);

            AddFooter(y);
            Button close = AddFooterButton("Fechar", true);
            close.DialogResult = DialogResult.OK;
            AcceptButton = close;
            CancelButton = close;

            _copiedTimer.Tick += (s, e) =>
            {
                _copiedTimer.Stop();
                if (_copied != null)
                    _copied.Text = "Copiar";
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _copiedTimer.Dispose();
            base.Dispose(disposing);
        }

        private LinkLabel NewCopyLink(string toolTip, string text)
        {
            LinkLabel link = null;
            link = NewLink("Copiar", toolTip, (s, e) => Copy(link, text));
            return link;
        }

        private void Copy(LinkLabel link, string text)
        {
            try
            {
                Clipboard.SetText(text);
                if (_copied != null && _copied != link)
                    _copied.Text = "Copiar";
                _copied = link;
                link.Text = "Copiado!";
                _copiedTimer.Stop();
                _copiedTimer.Start();
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao copiar o Pix", ex);
                MessageBox.Show(this, "Não foi possível copiar:\n" + ex.Message, "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        /// <summary>Label, value and a "Copiar" link on each line of a light rounded box.</summary>
        private sealed class CopyBox : BufferedPanel
        {
            private const TextFormatFlags LineFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            private readonly int _padX = Ui.S(14);
            private readonly int _padY = Ui.S(11);
            private readonly int _rowGap = Ui.S(8);
            private readonly int _labelWidth;
            private int _rows;

            public CopyBox(int width, Font font)
            {
                Font = font;
                BackColor = Ui.HighContrast ? SystemColors.Window : Ui.PanelBack;
                Width = width;
                Height = 2 * _padY;
                _labelWidth = Math.Max(TextRenderer.MeasureText("Chave aleatória", font, Size.Empty, LineFlags).Width,
                    TextRenderer.MeasureText("Pix Copia e Cola", font, Size.Empty, LineFlags).Width) + Ui.S(16);
            }

            public void AddRow(string label, string value, LinkLabel copy)
            {
                int lineHeight = Math.Max(TextRenderer.MeasureText("Ag", Font, Size.Empty, LineFlags).Height, copy.PreferredHeight);
                int top = _padY + _rows * (lineHeight + _rowGap);
                copy.BackColor = BackColor;
                copy.Size = copy.PreferredSize;
                // Room for "Copiado!" too, so the link does not jump.
                int linkWidth = Math.Max(copy.Width, TextRenderer.MeasureText("Copiado!", copy.Font).Width + Ui.S(4));
                copy.Location = new Point(Width - _padX - linkWidth, top + (lineHeight - copy.Height) / 2);

                var name = new Label
                {
                    Text = label,
                    AutoSize = false,
                    UseMnemonic = false,
                    ForeColor = Ui.MutedText,
                    BackColor = BackColor,
                    Location = new Point(_padX, top),
                    Size = new Size(_labelWidth, lineHeight),
                    TextAlign = ContentAlignment.MiddleLeft,
                };
                var text = new Label
                {
                    Text = value,
                    AutoSize = false,
                    AutoEllipsis = true,
                    UseMnemonic = false,
                    ForeColor = Ui.HeadingText,
                    BackColor = BackColor,
                    Location = new Point(_padX + _labelWidth, top),
                    Size = new Size(copy.Left - Ui.S(12) - _padX - _labelWidth, lineHeight),
                    TextAlign = ContentAlignment.MiddleLeft,
                };
                Controls.Add(name);
                Controls.Add(text);
                Controls.Add(copy);
                _rows++;
                Height = 2 * _padY + _rows * lineHeight + (_rows - 1) * _rowGap;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Parent != null ? Parent.BackColor : SystemColors.Window);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = Ui.RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), Ui.S(8)))
                using (var fill = new SolidBrush(BackColor))
                using (var border = new Pen(Ui.Border))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(border, path);
                }
            }
        }
    }

    /// <summary>
    /// A QR code drawn module by module, black on white with its quiet zone, in whole pixels so that it stays sharp
    /// and easy for a phone camera to read.
    /// </summary>
    internal sealed class QrCodeBox : Control
    {
        private const int QuietZone = 4;
        private readonly bool[,] _dark;
        private readonly int _size;
        private readonly int _module;

        /// <param name="rows">One hex string per row, the first module in the highest bit.</param>
        public QrCodeBox(string[] rows, int size, int module)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            AccessibleRole = AccessibleRole.Graphic;
            _size = size;
            _module = module;
            _dark = Parse(rows, size);
            int side = (size + 2 * QuietZone) * module + 2;
            Size = new Size(side, side);
        }

        public static bool[,] Parse(string[] rows, int size)
        {
            var dark = new bool[size, size];
            for (int y = 0; y < size; y++)
            {
                string row = rows[y];
                for (int x = 0; x < size; x++)
                {
                    int nibble = Convert.ToInt32(row.Substring(x / 4, 1), 16);
                    dark[x, y] = (nibble & (8 >> (x % 4))) != 0;
                }
            }

            return dark;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : SystemColors.Window);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Ui.RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), Ui.S(8)))
            using (var border = new Pen(Ui.HighContrast ? SystemColors.WindowText : Ui.Border))
            {
                g.FillPath(Brushes.White, path);
                g.DrawPath(border, path);
            }

            g.SmoothingMode = SmoothingMode.None;
            int count = _size + 2 * QuietZone;
            int left = (Width - count * _module) / 2 + QuietZone * _module;
            int top = (Height - count * _module) / 2 + QuietZone * _module;
            for (int y = 0; y < _size; y++)
            {
                int x = 0;
                while (x < _size)
                {
                    if (!_dark[x, y])
                    {
                        x++;
                        continue;
                    }

                    int start = x;
                    while (x < _size && _dark[x, y])
                        x++;
                    g.FillRectangle(Brushes.Black, left + start * _module, top + y * _module, (x - start) * _module, _module);
                }
            }
        }
    }
}
