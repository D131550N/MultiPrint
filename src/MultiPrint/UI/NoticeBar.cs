using System;
using System.Drawing;
using System.Windows.Forms;
using MultiPrint.Core;

namespace MultiPrint.UI
{
    /// <summary>
    /// Light blue bar below the toolbar with a notice, a button, a link and a close button: a new version ("Baixar no
    /// GitHub", "Ignorar esta versão"), or the permission the first menu of Windows 11 needs after an update.
    /// </summary>
    internal sealed class NoticeBar : BufferedPanel
    {
        private readonly ToolTip _toolTip;
        private readonly PictureBox _icon;
        private readonly Label _text;
        private readonly Button _download;
        private readonly LinkLabel _skip;
        private readonly Button _close;

        public NoticeBar(ToolTip toolTip, Image icon, string action, string actionTip, string link, string linkTip, string closeTip)
        {
            _toolTip = toolTip;
            Dock = DockStyle.Top;
            Height = Ui.S(52);
            Visible = false;
            BackColor = Ui.HighContrast ? SystemColors.Info : Color.FromArgb(234, 242, 254);
            Font = Ui.BaseFont;

            int iconSize = Ui.S(20);
            _icon = new PictureBox { Image = icon, Size = new Size(iconSize, iconSize), SizeMode = PictureBoxSizeMode.Zoom, AccessibleRole = AccessibleRole.Graphic };

            _text = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Ui.HighContrast ? SystemColors.InfoText : Ui.HeadingText,
            };

            _download = Ui.HighContrast ? new Button { UseVisualStyleBackColor = true } : new AccentButton();
            _download.Text = action;
            _download.Size = new Size(TextRenderer.MeasureText(_download.Text, Font).Width + Ui.S(36), Ui.S(32));
            _download.Click += (s, e) => Raise(ActionClicked);
            toolTip.SetToolTip(_download, actionTip);

            _skip = new LinkLabel
            {
                Text = link,
                AutoSize = true,
                LinkBehavior = LinkBehavior.HoverUnderline,
                LinkColor = Ui.Accent,
                ActiveLinkColor = Ui.AccentDark,
                VisitedLinkColor = Ui.Accent,
                UseMnemonic = false,
            };
            _skip.LinkClicked += (s, e) => Raise(LinkClicked);
            toolTip.SetToolTip(_skip, linkTip);

            _close = new Button
            {
                Text = "\u00D7",
                FlatStyle = FlatStyle.Flat,
                Size = Ui.S(30, 30),
                Font = new Font(Ui.BaseFont.FontFamily, Ui.BaseFont.SizeInPoints + 4f),
                ForeColor = Ui.MutedText,
                AccessibleName = "Fechar",
                TabStop = true,
            };
            _close.FlatAppearance.BorderSize = 0;
            _close.FlatAppearance.MouseOverBackColor = Ui.HighContrast ? SystemColors.Highlight : Color.FromArgb(214, 228, 250);
            _close.FlatAppearance.MouseDownBackColor = Ui.HighContrast ? SystemColors.Highlight : Color.FromArgb(196, 214, 244);
            _close.Click += (s, e) => Raise(CloseClicked);
            toolTip.SetToolTip(_close, closeTip);

            Controls.Add(_icon);
            Controls.Add(_text);
            Controls.Add(_download);
            Controls.Add(_skip);
            Controls.Add(_close);
        }

        /// <summary>The button.</summary>
        public event EventHandler ActionClicked;

        /// <summary>The link next to it.</summary>
        public event EventHandler LinkClicked;

        public event EventHandler CloseClicked;

        /// <summary>What the bar is about (the version announced), for the handlers of its events.</summary>
        public object Subject { get; private set; }

        /// <summary>Shows the bar with <paramref name="text"/> (whole in the tooltip, when it does not fit).</summary>
        public void ShowNotice(string text, object subject)
        {
            Subject = subject;
            _text.Text = text;
            _toolTip.SetToolTip(_text, text);
            AccessibleName = text;
            Visible = true;
            PerformLayout();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _close.Font.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_close == null)
                return;

            int pad = Ui.S(14);
            int middle = (Height - 1) / 2;
            _close.Location = new Point(Width - Ui.S(8) - _close.Width, middle - _close.Height / 2);
            Size skip = _skip.PreferredSize;
            _skip.Location = new Point(_close.Left - Ui.S(14) - skip.Width, middle - skip.Height / 2);
            _download.Location = new Point(_skip.Left - Ui.S(16) - _download.Width, middle - _download.Height / 2);
            _icon.Location = new Point(pad, middle - _icon.Height / 2);
            int textLeft = _icon.Right + Ui.S(10);
            _text.Bounds = new Rectangle(textLeft, 0, Math.Max(0, _download.Left - Ui.S(16) - textLeft), Height - 1);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Ui.HighContrast ? SystemColors.WindowText : Color.FromArgb(206, 222, 246)))
                e.Graphics.DrawLine(pen, 0, Height - 1, Width, Height - 1);
        }

        private void Raise(EventHandler handler)
        {
            if (handler != null)
                handler(this, EventArgs.Empty);
        }
    }
}
