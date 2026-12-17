using System;
using System.Drawing;
using System.Windows.Forms;

namespace MultiPrint.UI
{
    /// <summary>Asks for the password of a protected PDF.</summary>
    internal sealed class PasswordForm : Form
    {
        private readonly TextBox _password;

        public PasswordForm(string fileName)
        {
            Text = "Senha do PDF";
            Font = Ui.BaseFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = Ui.P(14);

            var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
            layout.Controls.Add(new Label
            {
                Text = "O arquivo \"" + fileName + "\" está protegido.\nDigite a senha para abri-lo:",
                AutoSize = true,
                MaximumSize = new Size(Ui.S(380), 0),
                Margin = Ui.P(0, 0, 0, 8),
            });

            _password = new TextBox { UseSystemPasswordChar = true, Width = Ui.S(360), Margin = Ui.P(0, 0, 0, 12) };
            layout.Controls.Add(_password);

            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
            var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = Ui.S(88, 28) };
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true, MinimumSize = Ui.S(88, 28) };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            layout.Controls.Add(buttons);

            Controls.Add(layout);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        public string Password { get { return _password.Text; } }
    }
}
