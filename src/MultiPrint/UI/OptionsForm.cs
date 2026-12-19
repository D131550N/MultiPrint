using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MultiPrint.Core;
using MultiPrint.Shell;

namespace MultiPrint.UI
{
    /// <summary>Windows integration and behavior options.</summary>
    internal sealed class OptionsForm : Form
    {
        private readonly AppSettings _settings;
        private readonly CheckBox _pdfMenu;
        private readonly CheckBox _folderMenu;
        private readonly CheckBox _sendTo;
        private readonly CheckBox _subfolders;
        private readonly CheckBox _confirm;
        private readonly CheckBox _sort;
        private readonly CheckBox _updates;
        private readonly CheckBox _folderPdf;
        private readonly CheckBox _folderImages;
        private readonly CheckBox _folderDocuments;
        private readonly CheckBox _folderText;

        /// <summary>Kinds of files taken when a folder is added (files chosen one by one are always taken).</summary>
        public static List<FileKind> FolderKinds(AppSettings settings)
        {
            var kinds = new List<FileKind>();
            if (settings.GetBool("Folder.Pdf", true))
                kinds.Add(FileKind.Pdf);
            if (settings.GetBool("Folder.Images", true))
                kinds.Add(FileKind.Image);
            if (settings.GetBool("Folder.Documents", true))
                kinds.Add(FileKind.Document);
            if (settings.GetBool("Folder.Text", false))
                kinds.Add(FileKind.Text);
            return kinds;
        }

        public OptionsForm(AppSettings settings)
        {
            _settings = settings;
            Text = "Opções do MultiPrint";
            Font = Ui.BaseFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = Ui.P(16);

            var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };

            layout.Controls.Add(Ui.SectionTitle("Integração com o Windows"));
            _pdfMenu = Check("Mostrar \"" + ShellIntegration.PdfVerbText + "\" ao clicar com o botão direito em PDFs, imagens e documentos",
                ShellIntegration.IsPdfVerbRegistered());
            _folderMenu = Check("Mostrar \"" + ShellIntegration.FolderVerbText + "\" ao clicar com o botão direito em pastas",
                ShellIntegration.IsFolderVerbRegistered());
            _sendTo = Check("Adicionar o MultiPrint ao menu \"Enviar para\"", ShellIntegration.IsSendToRegistered());
            layout.Controls.Add(_pdfMenu);
            layout.Controls.Add(_folderMenu);
            layout.Controls.Add(_sendTo);

            var notes = new List<string>();
            if (Windows11Menu.IsWindows11)
            {
                notes.Add(Windows11Menu.IsRegistered()
                    ? "No Windows 11, os dois primeiros itens aparecem logo no primeiro menu do botão direito; o \"Enviar para\" fica em \"Mostrar mais opções\"."
                    : "No Windows 11, estes itens aparecem no menu clássico: clique em \"Mostrar mais opções\" ou segure Shift ao clicar com o botão direito.");
            }

            if (ShellIntegration.PdfVerbOnlyForAllUsers || ShellIntegration.FolderVerbOnlyForAllUsers)
                notes.Add("A integração foi instalada para todos os usuários; para removê-la, desinstale o MultiPrint.");
            if (notes.Count > 0)
            {
                var hint = Ui.Hint(string.Join("\n", notes.ToArray()));
                hint.MaximumSize = new Size(Ui.S(520), 0);
                hint.Margin = Ui.P(20, 2, 0, 4);
                layout.Controls.Add(hint);
            }

            layout.Controls.Add(Ui.SectionTitle("Comportamento"));
            _subfolders = Check("Incluir subpastas ao adicionar uma pasta", settings.GetBool("IncludeSubfolders", true));
            _sort = Check("Ordenar por nome os arquivos adicionados de uma vez", settings.GetBool("SortAdded", true));
            _confirm = Check("Pedir confirmação antes de imprimir", settings.GetBool("ConfirmPrint", true));
            _updates = Check("Procurar novas versões no GitHub (uma vez por dia)", settings.GetBool("Update.Check", true));
            layout.Controls.Add(_subfolders);

            var kindsLabel = new Label { Text = "Ao adicionar uma pasta, incluir:", AutoSize = true, Margin = Ui.P(4, 6, 0, 0) };
            layout.Controls.Add(kindsLabel);
            var kinds = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Ui.P(20, 0, 0, 2), MaximumSize = new Size(Ui.S(540), 0) };
            List<FileKind> chosen = FolderKinds(settings);
            _folderPdf = Check("PDFs", chosen.Contains(FileKind.Pdf));
            _folderImages = Check("Imagens", chosen.Contains(FileKind.Image));
            _folderDocuments = Check("Word, Excel e PowerPoint", chosen.Contains(FileKind.Document));
            _folderText = Check("Arquivos de texto", chosen.Contains(FileKind.Text));
            foreach (CheckBox box in new[] { _folderPdf, _folderImages, _folderDocuments, _folderText })
            {
                box.Margin = Ui.P(0, 3, 14, 3);
                kinds.Controls.Add(box);
            }

            layout.Controls.Add(kinds);
            layout.Controls.Add(_sort);
            layout.Controls.Add(_confirm);
            layout.Controls.Add(_updates);

            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = Ui.P(0, 16, 0, 0) };
            var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = Ui.S(88, 28) };
            var ok = new Button { Text = "OK", AutoSize = true, MinimumSize = Ui.S(88, 28) };
            ok.Click += OnOk;
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            layout.Controls.Add(buttons);

            Controls.Add(layout);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        private static CheckBox Check(string text, bool value)
        {
            return new CheckBox { Text = text, Checked = value, AutoSize = true, Margin = Ui.P(4, 3, 0, 3) };
        }

        private void OnOk(object sender, EventArgs e)
        {
            _settings.SetBool("IncludeSubfolders", _subfolders.Checked);
            _settings.SetBool("Folder.Pdf", _folderPdf.Checked);
            _settings.SetBool("Folder.Images", _folderImages.Checked);
            _settings.SetBool("Folder.Documents", _folderDocuments.Checked);
            _settings.SetBool("Folder.Text", _folderText.Checked);
            _settings.SetBool("SortAdded", _sort.Checked);
            _settings.SetBool("ConfirmPrint", _confirm.Checked);
            _settings.SetBool("Update.Check", _updates.Checked);
            _settings.SetBool("Integration.Pdf", _pdfMenu.Checked);
            _settings.SetBool("Integration.Folder", _folderMenu.Checked);
            _settings.SetBool("Integration.SendTo", _sendTo.Checked);
            _settings.Save();

            try
            {
                Cursor = Cursors.WaitCursor;
                ShellIntegration.Apply(_pdfMenu.Checked, _folderMenu.Checked, _sendTo.Checked, false);
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao alterar a integração", ex);
                MessageBox.Show(this, "Não foi possível alterar a integração com o Windows:\n" + ex.Message, "MultiPrint",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                Cursor = Cursors.Default;
            }

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
