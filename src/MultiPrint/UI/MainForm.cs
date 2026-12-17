using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using MultiPrint.Core;
using MultiPrint.Native;
using MultiPrint.Pdf;
using MultiPrint.Printing;
using MultiPrint.Shell;

namespace MultiPrint.UI
{
    internal sealed class MainForm : Form, IPrintObserver
    {
        private sealed class Choice
        {
            public Choice(string text, int value) { Text = text; Value = value; }
            public readonly string Text;
            public readonly int Value;
            public override string ToString() { return Text; }
        }

        private const int AutoPaperValue = -1;

        private readonly AppSettings _settings;
        private readonly List<PdfItem> _items = new List<PdfItem>();
        private readonly HashSet<string> _paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly PageCounter _counter = new PageCounter();
        private readonly System.Windows.Forms.Timer _refreshTimer = new System.Windows.Forms.Timer();
        private readonly List<string[]> _pendingPaths = new List<string[]>();
        private volatile bool _listDirty;
        private volatile bool _closing;
        private int _collecting;

        // Printer state
        private string _printerName;
        private DevMode _devMode;
        private PrinterCapabilities _caps;
        private int _printerRequest;
        private bool _printerReady;
        private bool _suppressEvents;

        // Printing state
        private PrintEngine _engine;
        private Thread _printThread;
        private List<PdfItem> _printingItems;
        private volatile int _printingIndex = -1;
        private bool _closeAfterPrint;
        private DateTime _printStarted;

        // Sorting
        private int _sortColumn = -1;
        private bool _sortDescending;

        // Controls
        private ToolStrip _toolbar;
        private ToolStripButton _addFilesButton, _addFolderButton, _removeButton, _clearButton, _upButton, _downButton, _sortButton, _optionsButton, _aboutButton;
        private Panel _listHost;
        private DropZone _dropZone;
        private SmoothListView _list;
        private ImageList _listImages;
        private ContextMenuStrip _listMenu;
        private ToolStripMenuItem _menuOpen, _menuOpenFolder, _menuPassword, _menuRemove, _menuUp, _menuDown;
        private Panel _settingsScroll;
        private TableLayoutPanel _settingsTable;
        private ComboBox _printerCombo, _duplexCombo, _colorCombo, _paperCombo, _sourceCombo, _orientationCombo, _scaleCombo, _jobCombo, _qualityCombo;
        private Button _propertiesButton;
        private Label _printerInfo;
        private NumericUpDown _copies;
        private CheckBox _collate, _annotations;
        private RadioButton _allPages, _somePages;
        private TextBox _rangeText;
        private Label _summaryLabel, _statusLabel;
        private UpdateBar _updateBar;
        private ProgressBar _progress;
        private Button _printButton, _cancelButton;
        private ToolTip _toolTip;
        private bool _fillingColumn;

        public MainForm(AppSettings settings, IList<string> initialPaths)
        {
            _settings = settings;
            if (initialPaths != null && initialPaths.Count > 0)
                _pendingPaths.Add(new List<string>(initialPaths).ToArray());

            Text = "MultiPrint - Impressão de PDFs em lote";
            Font = Ui.BaseFont;
            AutoScaleMode = AutoScaleMode.None;
            Icon = Icons.AppIcon();
            MinimumSize = Ui.S(860, 560);
            Size = Ui.S(1120, 720);
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            AllowDrop = true;

            BuildUi();
            RestoreWindow();

            _counter.ItemUpdated += item => _listDirty = true;
            _refreshTimer.Interval = 250;
            _refreshTimer.Tick += (s, e) => OnRefreshTick();
            _refreshTimer.Start();

            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;
            DragLeave += (s, e) => _dropZone.Highlight = false;
        }

        // ================================================================== UI construction

        private void BuildUi()
        {
            SuspendLayout();
            _toolTip = new ToolTip();

            BuildToolbar();
            BuildBottomBar(out Panel bottom);

            var content = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = Ui.P(12, 8, 0, 0),
                Margin = Padding.Empty,
                BackColor = SystemColors.Window,
            };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(356)));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            BuildList();
            content.Controls.Add(_listHost, 0, 0);

            BuildSettingsPanel();
            content.Controls.Add(_settingsScroll, 1, 0);

            // Docked in reverse order: the toolbar on top, the new-version bar below it.
            _updateBar = new UpdateBar(_toolTip);
            _updateBar.DownloadClicked += (s, e) => DownloadUpdate();
            _updateBar.SkipClicked += (s, e) => SkipUpdate();
            _updateBar.CloseClicked += (s, e) => _updateBar.Visible = false;

            Controls.Add(content);
            Controls.Add(bottom);
            Controls.Add(_updateBar);
            Controls.Add(_toolbar);
            ResumeLayout(true);
        }

        private void BuildToolbar()
        {
            int icon = Ui.S(20);
            _toolbar = new ToolStrip
            {
                GripStyle = ToolStripGripStyle.Hidden,
                ImageScalingSize = new Size(icon, icon),
                Padding = Ui.P(8, 4, 8, 4),
                RenderMode = ToolStripRenderMode.System,
                BackColor = SystemColors.Window,
                CanOverflow = true,
            };

            _addFilesButton = ToolButton("Adicionar PDFs", Icons.AddFiles(icon), "Escolher arquivos PDF (Ctrl+O)", (s, e) => ChooseFiles());
            _addFolderButton = ToolButton("Adicionar pasta", Icons.AddFolder(icon), "Adicionar todos os PDFs de uma ou mais pastas", (s, e) => ChooseFolder());
            _removeButton = ToolButton("Remover", Icons.Remove(icon), "Remover os arquivos selecionados da lista (Delete)", (s, e) => RemoveSelected());
            _clearButton = ToolButton("Limpar lista", Icons.Clear(icon), "Remover todos os arquivos da lista", (s, e) => ClearList());
            _upButton = ToolButton("Subir", Icons.Up(icon), "Mover os selecionados para cima (Alt+Seta para cima)", (s, e) => MoveSelected(-1));
            _downButton = ToolButton("Descer", Icons.Down(icon), "Mover os selecionados para baixo (Alt+Seta para baixo)", (s, e) => MoveSelected(1));
            _sortButton = ToolButton("Ordenar", Icons.Sort(icon), "Ordenar a lista por nome do arquivo", (s, e) => SortBy(1, false));
            _optionsButton = ToolButton("Opções", Icons.Settings(icon), "Menu de contexto do Windows e outras opções", (s, e) => ShowOptions());
            _aboutButton = ToolButton("Sobre", Icons.Info(icon), "Sobre o MultiPrint (F1)", (s, e) => ShowAbout());
            _optionsButton.Alignment = ToolStripItemAlignment.Right;
            _aboutButton.Alignment = ToolStripItemAlignment.Right;

            _toolbar.Items.AddRange(new ToolStripItem[]
            {
                _addFilesButton, _addFolderButton, new ToolStripSeparator(), _removeButton, _clearButton, new ToolStripSeparator(),
                _upButton, _downButton, _sortButton, _aboutButton, _optionsButton,
            });
        }

        private ToolStripButton ToolButton(string text, Image image, string tip, EventHandler click)
        {
            var button = new ToolStripButton(text, image, click)
            {
                DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                ToolTipText = tip,
                Padding = Ui.P(4, 2, 4, 2),
                Margin = Ui.P(0, 0, 2, 0),
            };
            return button;
        }

        private void BuildList()
        {
            _listHost = new Panel { Dock = DockStyle.Fill, Margin = Ui.P(0, 0, 12, 8) };

            _dropZone = new DropZone { Dock = DockStyle.Fill, AllowDrop = true };
            _dropZone.Click += (s, e) => ChooseFiles();
            _dropZone.DragEnter += OnDragEnter;
            _dropZone.DragDrop += OnDragDrop;
            _dropZone.DragLeave += (s, e) => _dropZone.Highlight = false;

            int iconSize = Ui.S(16);
            _listImages = new ImageList { ColorDepth = ColorDepth.Depth32Bit, ImageSize = new Size(iconSize, iconSize) };
            _listImages.Images.Add(Icons.PdfFile(iconSize));

            _list = new SmoothListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                VirtualMode = true,
                AllowDrop = true,
                SmallImageList = _listImages,
                // A light 1-pixel frame comes from the host panel (UpdateEmptyState); the standard border is almost black.
                BorderStyle = Ui.HighContrast ? BorderStyle.FixedSingle : BorderStyle.None,
                Visible = false,
            };

            int[] widths = ParseColumnWidths(_settings.GetString("List.Columns", null));
            _list.Columns.Add("#", widths != null ? widths[0] : Ui.S(50), HorizontalAlignment.Right);
            _list.Columns.Add("Arquivo", widths != null ? widths[1] : Ui.S(250));
            _list.Columns.Add("Páginas", widths != null ? widths[2] : Ui.S(70), HorizontalAlignment.Right);
            _list.Columns.Add("Tamanho", widths != null ? widths[3] : Ui.S(80), HorizontalAlignment.Right);
            _list.Columns.Add("Situação", widths != null ? widths[4] : Ui.S(220));
            _list.Columns.Add("Pasta", widths != null ? widths[5] : Ui.S(300));

            _list.Resize += (s, e) => FillLastColumn();
            _list.ColumnWidthChanged += (s, e) =>
            {
                if (e.ColumnIndex < _list.Columns.Count - 1)
                    FillLastColumn();
            };
            _list.RetrieveVirtualItem += OnRetrieveVirtualItem;
            _list.DragEnter += OnDragEnter;
            _list.DragDrop += OnDragDrop;
            _list.DoubleClick += (s, e) => OnListDoubleClick();
            _list.ColumnClick += (s, e) => SortBy(e.Column, e.Column == _sortColumn && !_sortDescending);
            _list.SelectedIndexChanged += (s, e) => UpdateButtons();
            _list.VirtualItemsSelectionRangeChanged += (s, e) => UpdateButtons();
            _list.KeyDown += OnListKeyDown;

            _listMenu = new ContextMenuStrip();
            _menuOpen = new ToolStripMenuItem("Abrir o PDF", null, (s, e) => OpenSelected());
            _menuOpenFolder = new ToolStripMenuItem("Abrir a pasta do arquivo", null, (s, e) => OpenSelectedFolder());
            _menuPassword = new ToolStripMenuItem("Informar senha...", null, (s, e) => AskPasswordForSelected());
            _menuUp = new ToolStripMenuItem("Mover para cima", null, (s, e) => MoveSelected(-1));
            _menuDown = new ToolStripMenuItem("Mover para baixo", null, (s, e) => MoveSelected(1));
            _menuRemove = new ToolStripMenuItem("Remover da lista", null, (s, e) => RemoveSelected()) { ShortcutKeyDisplayString = "Delete" };
            _menuOpen.Font = new Font(_menuOpen.Font, FontStyle.Bold);
            _listMenu.Items.AddRange(new ToolStripItem[]
            {
                _menuOpen, _menuOpenFolder, new ToolStripSeparator(), _menuPassword, new ToolStripSeparator(), _menuUp, _menuDown,
                new ToolStripSeparator(), _menuRemove,
            });
            _listMenu.Opening += (s, e) =>
            {
                int count = _list.SelectedIndices.Count;
                if (count == 0)
                {
                    e.Cancel = true;
                    return;
                }

                bool busy = IsPrinting;
                PdfItem first = _items[_list.SelectedIndices[0]];
                _menuOpen.Enabled = count == 1;
                _menuOpenFolder.Enabled = count == 1;
                _menuPassword.Enabled = count == 1 && first.State == ItemState.NeedsPassword && !busy;
                _menuUp.Enabled = _menuDown.Enabled = _menuRemove.Enabled = !busy;
            };
            _list.ContextMenuStrip = _listMenu;

            _listHost.Controls.Add(_list);
            _listHost.Controls.Add(_dropZone);
        }

        private void BuildSettingsPanel()
        {
            _settingsScroll = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Ui.PanelBack,
                Margin = Padding.Empty,
                Padding = Ui.P(16, 4, 16, 12),
            };

            _settingsTable = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                BackColor = Ui.PanelBack,
            };
            _settingsTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _settingsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            // --- Printer
            AddSection("Impressora");
            _printerCombo = Ui.DropDown();
            _printerCombo.DropDownWidth = Ui.S(420);
            _printerCombo.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressEvents) return;
                string name = _printerCombo.SelectedItem as string;
                if (!string.IsNullOrEmpty(name) && name != _printerName)
                    SelectPrinter(name);
            };
            AddWide(_printerCombo);

            var printerRow = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill, Margin = Ui.P(0, 2, 0, 0) };
            printerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            printerRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _printerInfo = Ui.Hint(string.Empty);
            _printerInfo.Anchor = AnchorStyles.Left;
            _printerInfo.AutoEllipsis = true;
            _propertiesButton = new Button { Text = "Propriedades...", AutoSize = true, MinimumSize = Ui.S(0, 26), Margin = Ui.P(6, 0, 0, 0) };
            _propertiesButton.Click += (s, e) => ShowPrinterProperties();
            _toolTip.SetToolTip(_propertiesButton, "Configurações do driver da impressora (bandejas, grampo, qualidade...)");
            printerRow.Controls.Add(_printerInfo, 0, 0);
            printerRow.Controls.Add(_propertiesButton, 1, 0);
            AddWide(printerRow);

            // --- Copies
            AddSection("Cópias");
            var copiesRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, Dock = DockStyle.Fill };
            _copies = new NumericUpDown { Minimum = 1, Maximum = 9999, Value = 1, Width = Ui.S(76), Margin = Ui.P(0, 3, 12, 3), TextAlign = HorizontalAlignment.Right };
            _copies.ValueChanged += (s, e) => { UpdateCollateState(); UpdateSummary(); };
            _collate = new CheckBox { Text = "Agrupar cópias", Checked = _settings.GetBool("Collate", true), AutoSize = true, Margin = Ui.P(0, 5, 0, 3) };
            _toolTip.SetToolTip(_collate, "Marcado: cada cópia sai completa, em ordem (1,2,3 - 1,2,3).\nDesmarcado: as cópias de cada página saem juntas (1,1 - 2,2 - 3,3).");
            copiesRow.Controls.Add(_copies);
            copiesRow.Controls.Add(_collate);
            AddRow("Quantidade:", copiesRow);

            // --- Paper and layout
            AddSection("Papel e layout");
            _duplexCombo = Ui.DropDown();
            _duplexCombo.SelectedIndexChanged += (s, e) => OnDevModeComboChanged();
            AddRow("Frente e verso:", _duplexCombo);

            _colorCombo = Ui.DropDown();
            _colorCombo.SelectedIndexChanged += (s, e) => OnDevModeComboChanged();
            AddRow("Cor:", _colorCombo);

            _paperCombo = Ui.DropDown();
            _paperCombo.DropDownWidth = Ui.S(320);
            _paperCombo.SelectedIndexChanged += (s, e) => OnDevModeComboChanged();
            AddRow("Papel:", _paperCombo);

            _sourceCombo = Ui.DropDown();
            _sourceCombo.DropDownWidth = Ui.S(280);
            _sourceCombo.SelectedIndexChanged += (s, e) => OnDevModeComboChanged();
            AddRow("Bandeja:", _sourceCombo);

            _orientationCombo = Ui.DropDown();
            _orientationCombo.Items.AddRange(new object[]
            {
                new Choice("Automática", (int)OrientationMode.Auto),
                new Choice("Retrato", (int)OrientationMode.Portrait),
                new Choice("Paisagem", (int)OrientationMode.Landscape),
            });
            SelectValue(_orientationCombo, _settings.GetInt("Orientation", 0));
            _toolTip.SetToolTip(_orientationCombo, "Automática: páginas deitadas são giradas para aproveitar o papel.");
            AddRow("Orientação:", _orientationCombo);

            _scaleCombo = Ui.DropDown();
            _scaleCombo.Items.AddRange(new object[]
            {
                new Choice("Ajustar à página", (int)ScaleMode.Fit),
                new Choice("Reduzir só páginas grandes", (int)ScaleMode.ShrinkOversized),
                new Choice("Tamanho real (100%)", (int)ScaleMode.ActualSize),
            });
            SelectValue(_scaleCombo, _settings.GetInt("Scale", 0));
            AddRow("Tamanho:", _scaleCombo);

            // --- Pages
            AddSection("Páginas de cada arquivo");
            _allPages = new RadioButton { Text = "Todas as páginas", AutoSize = true, Margin = Ui.P(0, 2, 0, 2) };
            _somePages = new RadioButton { Text = "Somente:", AutoSize = true, Margin = Ui.P(0, 5, 6, 2) };
            _rangeText = new TextBox { Dock = DockStyle.Fill, Margin = Ui.P(0, 3, 0, 3), Text = _settings.GetString("PageRange", string.Empty) };
            // Copies and the page range always start as "1" and "all pages": a choice remembered from another
            // day could silently print 30 copies or only the first page of every file.
            bool someSelected = false;
            _allPages.Checked = !someSelected;
            _somePages.Checked = someSelected;
            _allPages.CheckedChanged += (s, e) => { _rangeText.Enabled = _somePages.Checked; UpdateSummary(); };
            _rangeText.Enabled = someSelected;
            _rangeText.TextChanged += (s, e) => UpdateSummary();
            _rangeText.Enter += (s, e) => _somePages.Checked = true;
            _toolTip.SetToolTip(_rangeText, "Exemplos: 1   |   1-3, 5   |   2-   (da 2ª até a última)");
            AddWide(_allPages);
            var rangeRow = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
            rangeRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            rangeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            rangeRow.Controls.Add(_somePages, 0, 0);
            rangeRow.Controls.Add(_rangeText, 1, 0);
            AddWide(rangeRow);
            AddWide(Ui.Hint("Ex.: 1-3, 5  (o intervalo vale para cada arquivo)"));

            // --- Advanced
            AddSection("Avançado");
            _jobCombo = Ui.DropDown();
            _jobCombo.Items.AddRange(new object[]
            {
                new Choice("Um trabalho por arquivo", 0),
                new Choice("Um único trabalho", 1),
            });
            SelectValue(_jobCombo, _settings.GetInt("JobMode", 0));
            _toolTip.SetToolTip(_jobCombo, "Um único trabalho evita que impressões de outras pessoas se misturem às suas na fila.");
            AddRow("Envio:", _jobCombo);

            _qualityCombo = Ui.DropDown();
            _qualityCombo.Items.AddRange(new object[]
            {
                new Choice("Vetorial (melhor qualidade)", 0),
                new Choice("Imagem 300 dpi (compatível)", 1),
                new Choice("Imagem 600 dpi", 2),
                new Choice("Imagem 150 dpi (rápido)", 3),
            });
            SelectValue(_qualityCombo, _settings.GetInt("Quality", 0));
            _toolTip.SetToolTip(_qualityCombo, "Use \"Imagem\" se alguma impressora imprimir páginas em branco, com falhas ou fontes erradas.");
            AddRow("Modo:", _qualityCombo);

            _annotations = new CheckBox { Text = "Imprimir comentários e campos de formulário", Checked = _settings.GetBool("Annotations", true), AutoSize = true, Margin = Ui.P(0, 6, 0, 2) };
            AddWide(_annotations);

            _settingsScroll.Controls.Add(_settingsTable);
            SetPrinterControlsLoading("Carregando impressoras...");
        }

        private void AddSection(string title)
        {
            Label label = Ui.SectionTitle(title);
            _settingsTable.Controls.Add(label, 0, _settingsTable.RowCount);
            _settingsTable.SetColumnSpan(label, 2);
            _settingsTable.RowCount++;
        }

        private void AddRow(string label, Control control)
        {
            _settingsTable.Controls.Add(Ui.FieldLabel(label), 0, _settingsTable.RowCount);
            _settingsTable.Controls.Add(control, 1, _settingsTable.RowCount);
            _settingsTable.RowCount++;
        }

        private void AddWide(Control control)
        {
            _settingsTable.Controls.Add(control, 0, _settingsTable.RowCount);
            _settingsTable.SetColumnSpan(control, 2);
            _settingsTable.RowCount++;
        }

        private void BuildBottomBar(out Panel bottom)
        {
            bottom = new Panel { Dock = DockStyle.Bottom, Height = Ui.S(72), BackColor = SystemColors.Window, Padding = Ui.P(12, 10, 12, 12) };
            bottom.Paint += (s, e) =>
            {
                using (var pen = new Pen(Ui.Border))
                    e.Graphics.DrawLine(pen, 0, 0, ((Control)s).Width, 0);
            };

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2, Margin = Padding.Empty };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

            _summaryLabel = new Label
            {
                AutoSize = false,
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.BottomLeft,
                Font = new Font(Ui.BaseFont.FontFamily, Ui.BaseFont.SizeInPoints + 1f, FontStyle.Bold),
                Margin = Padding.Empty,
            };
            _statusLabel = new Label
            {
                AutoSize = false,
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.TopLeft,
                ForeColor = Ui.MutedText,
                Margin = Ui.P(0, 2, 0, 0),
            };

            _progress = new ProgressBar { Width = Ui.S(220), Height = Ui.S(16), Anchor = AnchorStyles.Right, Visible = false, Margin = Ui.P(12, 0, 12, 0), Maximum = 1000 };

            _cancelButton = new Button
            {
                Text = "Cancelar",
                AutoSize = false,
                Size = Ui.S(110, 38),
                Anchor = AnchorStyles.Right,
                Visible = false,
                Margin = Ui.P(0, 0, 8, 0),
            };
            _cancelButton.Click += (s, e) => CancelPrinting();

            if (Ui.HighContrast)
            {
                _printButton = new Button
                {
                    Image = Icons.Printer(Ui.S(20), SystemColors.ControlText),
                    TextImageRelation = TextImageRelation.ImageBeforeText,
                };
            }
            else
            {
                _printButton = new AccentButton
                {
                    EnabledImage = Icons.Printer(Ui.S(20), Color.White, Ui.Accent),
                    DisabledImage = Icons.Printer(Ui.S(20), Color.FromArgb(160, 167, 178)),
                };
            }

            _printButton.Text = "Imprimir";
            _printButton.Size = Ui.S(150, 40);
            _printButton.Anchor = AnchorStyles.Right;
            _printButton.Font = new Font(Ui.BaseFont.FontFamily, Ui.BaseFont.SizeInPoints + 2f, FontStyle.Bold);
            _printButton.Margin = Padding.Empty;
            _printButton.Click += (s, e) => StartPrinting();
            _toolTip.SetToolTip(_printButton, "Imprimir todos os arquivos da lista (Ctrl+P)");

            layout.Controls.Add(_summaryLabel, 0, 0);
            layout.Controls.Add(_statusLabel, 0, 1);
            layout.Controls.Add(_progress, 1, 0);
            layout.SetRowSpan(_progress, 2);
            layout.Controls.Add(_cancelButton, 2, 0);
            layout.SetRowSpan(_cancelButton, 2);
            layout.Controls.Add(_printButton, 3, 0);
            layout.SetRowSpan(_printButton, 2);
            bottom.Controls.Add(layout);
        }

        // ================================================================== startup and shutdown

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            UpdateEmptyState();
            UpdateButtons();
            UpdateSummary();
            SetStatus("Arraste PDFs para a janela ou use \"Adicionar PDFs\".");
            LoadPrinters();

            foreach (string[] paths in _pendingPaths)
                AddPaths(paths, false);
            _pendingPaths.Clear();

            EnsureShellIntegration();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_dropZone.Visible)
                _dropZone.Focus();
            else
                _list.Focus();
            BringToFrontSafely();
            CheckForUpdates();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (IsPrinting)
            {
                if (e.CloseReason == CloseReason.UserClosing &&
                    MessageBox.Show(this, "A impressão ainda está em andamento.\n\nDeseja cancelar o envio dos arquivos restantes e fechar o MultiPrint?",
                        "MultiPrint", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }

                _closeAfterPrint = true;
                CancelPrinting();
                e.Cancel = true;
                return;
            }

            _closing = true;
            SaveSettings();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _refreshTimer.Stop();
            _counter.Dispose();
            base.OnFormClosed(e);
        }

        private void RestoreWindow()
        {
            string bounds = _settings.GetString("Window.Bounds", null);
            if (!string.IsNullOrEmpty(bounds))
            {
                string[] parts = bounds.Split(',');
                int x, y, w, h;
                if (parts.Length == 4 &&
                    int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out x) &&
                    int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out y) &&
                    int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out w) &&
                    int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out h))
                {
                    var rect = new Rectangle(x, y, Math.Max(w, MinimumSize.Width), Math.Max(h, MinimumSize.Height));
                    foreach (Screen screen in Screen.AllScreens)
                    {
                        Rectangle visible = Rectangle.Intersect(screen.WorkingArea, rect);
                        if (visible.Width > Ui.S(200) && visible.Height > Ui.S(120))
                        {
                            StartPosition = FormStartPosition.Manual;
                            Bounds = rect;
                            break;
                        }
                    }
                }
            }

            if (_settings.GetBool("Window.Maximized", false))
                WindowState = FormWindowState.Maximized;
        }

        private void SaveSettings()
        {
            try
            {
                Rectangle bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                _settings.SetString("Window.Bounds", string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}", bounds.X, bounds.Y, bounds.Width, bounds.Height));
                _settings.SetBool("Window.Maximized", WindowState == FormWindowState.Maximized);

                var widths = new List<string>();
                foreach (ColumnHeader column in _list.Columns)
                    widths.Add(column.Width.ToString(CultureInfo.InvariantCulture));
                _settings.SetString("List.Columns", string.Join(",", widths.ToArray()));

                SavePrintSettings();
                _settings.Save();
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao salvar as preferências", ex);
            }
        }

        private void SavePrintSettings()
        {
            if (!string.IsNullOrEmpty(_printerName))
                _settings.SetString("Printer", _printerName);
            if (_devMode != null && !string.IsNullOrEmpty(_printerName))
                _settings.SetString("DevMode." + _printerName, _devMode.ToBase64());
            _settings.SetBool("Collate", _collate.Checked);
            _settings.SetBool("Paper.Auto", SelectedValue(_paperCombo, 0) == AutoPaperValue);
            _settings.SetInt("Orientation", SelectedValue(_orientationCombo, 0));
            _settings.SetInt("Scale", SelectedValue(_scaleCombo, 0));
            _settings.SetString("PageRange", _rangeText.Text);
            _settings.SetInt("JobMode", SelectedValue(_jobCombo, 0));
            _settings.SetInt("Quality", SelectedValue(_qualityCombo, 0));
            _settings.SetBool("Annotations", _annotations.Checked);
        }

        private static int[] ParseColumnWidths(string text)
        {
            if (string.IsNullOrEmpty(text))
                return null;
            string[] parts = text.Split(',');
            if (parts.Length != 6)
                return null;
            var widths = new int[6];
            for (int i = 0; i < 6; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out widths[i]) || widths[i] < 0 || widths[i] > 5000)
                    return null;
            }

            return widths;
        }

        private void EnsureShellIntegration()
        {
            // Until the user changes them in Options, follow what was chosen when MultiPrint was installed for all users.
            bool pdf = _settings.GetBool("Integration.Pdf", true);
            bool folder = _settings.GetBool("Integration.Folder", ShellIntegration.GetMachineDefault("Integration.Folder", true));
            bool sendTo = _settings.GetBool("Integration.SendTo", ShellIntegration.GetMachineDefault("Integration.SendTo", true));
            if (!pdf && !folder && !sendTo)
                return;

            RunInBackground(true, () =>
            {
                bool changed = false;
                try
                {
                    changed = ShellIntegration.EnsureRegistered(pdf, folder, sendTo);
                }
                catch (Exception ex)
                {
                    Log.Error("Falha ao registrar o menu de contexto", ex);
                }

                if (changed)
                    OnUi(() => SetStatus("Pronto: \"" + ShellIntegration.PdfVerbText + "\" foi adicionado ao menu do botão direito dos PDFs."));
            });
        }

        // ================================================================== files coming from outside

        /// <summary>Files from the Explorer context menu (COM drop target). May be called before the window exists.</summary>
        public void ReceiveShellPaths(string[] paths)
        {
            if (!IsHandleCreated)
            {
                _pendingPaths.Add(paths);
                return;
            }

            BeginInvoke((MethodInvoker)delegate { AddPaths(paths, true); });
        }

        /// <summary>Files from another MultiPrint.exe (Send to, command line). Called on the IPC thread.</summary>
        public bool ReceiveForwardedPaths(string[] paths)
        {
            try
            {
                if (!IsHandleCreated || _closing)
                    return false;
                BeginInvoke((MethodInvoker)delegate
                {
                    if (paths.Length > 0)
                        AddPaths(paths, true);
                    else
                        BringToFrontSafely();
                });
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void BringToFrontSafely()
        {
            try
            {
                if (WindowState == FormWindowState.Minimized)
                    WindowState = FormWindowState.Normal;
                if (!Visible)
                    Show();
                bool wasTop = TopMost;
                TopMost = true;
                TopMost = wasTop;
                Activate();
                if (!NativeMethods.SetForegroundWindow(Handle) || NativeMethods.GetForegroundWindow() != Handle)
                {
                    var info = new NativeMethods.FLASHWINFO
                    {
                        cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.FLASHWINFO)),
                        hwnd = Handle,
                        dwFlags = NativeMethods.FLASHW_ALL | NativeMethods.FLASHW_TIMERNOFG,
                        uCount = 3,
                    };
                    NativeMethods.FlashWindowEx(ref info);
                }
            }
            catch (Exception ex)
            {
                Log.Error("Falha ao trazer a janela para a frente", ex);
            }
        }

        // ================================================================== adding and removing files

        private void ChooseFiles()
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "Escolha os arquivos PDF",
                Filter = "Arquivos PDF (*.pdf)|*.pdf|Todos os arquivos (*.*)|*.*",
                Multiselect = true,
                CheckFileExists = true,
                RestoreDirectory = true,
            })
            {
                string last = _settings.GetString("LastFolder", null);
                if (!string.IsNullOrEmpty(last) && Directory.Exists(last))
                    dialog.InitialDirectory = last;
                if (dialog.ShowDialog(this) != DialogResult.OK || dialog.FileNames.Length == 0)
                    return;
                _settings.SetString("LastFolder", Path.GetDirectoryName(dialog.FileNames[0]));
                AddPaths(dialog.FileNames, false);
            }
        }

        private void ChooseFolder()
        {
            string[] folders = FolderPicker.Pick(this, "Escolha as pastas com os PDFs", _settings.GetString("LastFolder", null));
            if (folders == null || folders.Length == 0)
                return;
            _settings.SetString("LastFolder", folders[0]);
            AddPaths(folders, false);
        }

        private void AddPaths(string[] paths, bool fromShell)
        {
            if (fromShell)
                BringToFrontSafely();
            if (paths == null || paths.Length == 0)
                return;

            bool recurse = _settings.GetBool("IncludeSubfolders", true);
            bool sort = _settings.GetBool("SortAdded", true);
            string[] copy = (string[])paths.Clone();
            _collecting++;
            SetStatus("Procurando arquivos PDF...");
            RunInBackground(false, () =>
            {
                FileCollector.Result result = null;
                try
                {
                    result = FileCollector.Collect(copy, recurse, sort, () => _closing);
                }
                catch (Exception ex)
                {
                    Log.Error("Falha ao listar arquivos", ex);
                }

                OnUi(() =>
                {
                    _collecting--;
                    if (result != null)
                        AddCollected(result);
                });
            });
        }

        private void AddCollected(FileCollector.Result result)
        {
            int added = 0, duplicates = 0;
            foreach (string file in result.Files)
            {
                if (!_paths.Add(file))
                {
                    duplicates++;
                    continue;
                }

                var item = new PdfItem(file);
                _items.Add(item);
                _counter.Enqueue(item);
                added++;
            }

            if (added > 0)
                _sortColumn = -1;
            RefreshList();
            UpdateEmptyState();
            UpdateButtons();
            UpdateSummary();

            var parts = new List<string>();
            parts.Add(added == 0 ? "Nenhum arquivo novo adicionado" : Ui.Plural(added, "arquivo adicionado", "arquivos adicionados"));
            if (duplicates > 0)
                parts.Add(Ui.Plural(duplicates, "já estava na lista", "já estavam na lista"));
            if (result.Ignored > 0)
                parts.Add(Ui.Plural(result.Ignored, "item ignorado (não é PDF)", "itens ignorados (não são PDF)"));
            if (result.FoldersWithErrors > 0)
                parts.Add(Ui.Plural(result.FoldersWithErrors, "pasta sem acesso", "pastas sem acesso"));
            SetStatus(string.Join(" · ", parts.ToArray()) + ".");

            if (added > 0)
            {
                int index = _items.Count - added;
                _list.EnsureVisible(Math.Min(_items.Count - 1, index + added - 1));
            }
        }

        private void RemoveSelected()
        {
            if (IsPrinting || _list.SelectedIndices.Count == 0)
                return;
            var indexes = SelectedIndexes();
            for (int i = indexes.Count - 1; i >= 0; i--)
            {
                PdfItem item = _items[indexes[i]];
                _paths.Remove(item.Path);
                _items.RemoveAt(indexes[i]);
            }

            _list.SelectedIndices.Clear();
            RefreshList();
            if (_items.Count > 0)
            {
                int next = Math.Min(indexes[0], _items.Count - 1);
                _list.SelectedIndices.Add(next);
                _list.FocusedItem = _list.Items[next];
            }

            UpdateEmptyState();
            UpdateButtons();
            UpdateSummary();
            SetStatus(Ui.Plural(indexes.Count, "arquivo removido da lista", "arquivos removidos da lista") + ".");
        }

        private void ClearList(bool confirm = true)
        {
            if (IsPrinting || _items.Count == 0)
                return;
            if (confirm && _items.Count > 20 && MessageBox.Show(this, "Remover todos os " + _items.Count.ToString("N0") + " arquivos da lista?", "MultiPrint",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            _items.Clear();
            _paths.Clear();
            _list.SelectedIndices.Clear();
            RefreshList();
            UpdateEmptyState();
            UpdateButtons();
            UpdateSummary();
            SetStatus("Lista limpa.");
        }

        private void MoveSelected(int direction)
        {
            if (IsPrinting || _list.SelectedIndices.Count == 0)
                return;
            List<int> indexes = SelectedIndexes();
            if (direction < 0 && indexes[0] == 0)
                return;
            if (direction > 0 && indexes[indexes.Count - 1] == _items.Count - 1)
                return;

            var selected = new List<PdfItem>();
            foreach (int i in indexes)
                selected.Add(_items[i]);

            if (direction < 0)
            {
                foreach (int i in indexes)
                {
                    PdfItem item = _items[i];
                    _items[i] = _items[i - 1];
                    _items[i - 1] = item;
                }
            }
            else
            {
                for (int k = indexes.Count - 1; k >= 0; k--)
                {
                    int i = indexes[k];
                    PdfItem item = _items[i];
                    _items[i] = _items[i + 1];
                    _items[i + 1] = item;
                }
            }

            _sortColumn = -1;
            _list.SelectedIndices.Clear();
            foreach (PdfItem item in selected)
                _list.SelectedIndices.Add(_items.IndexOf(item));
            int focus = _items.IndexOf(direction < 0 ? selected[0] : selected[selected.Count - 1]);
            _list.EnsureVisible(focus);
            _list.FocusedItem = _list.Items[focus];
            RefreshList();
        }

        private void SortBy(int column, bool descending)
        {
            if (IsPrinting || _items.Count < 2)
                return;
            Comparison<PdfItem> compare;
            switch (column)
            {
                case 2: compare = (a, b) => a.PageCount.CompareTo(b.PageCount); break;
                case 3: compare = (a, b) => a.Size.CompareTo(b.Size); break;
                case 4: compare = (a, b) => StatusText(a).CompareTo(StatusText(b)); break;
                case 5: compare = (a, b) => NativeMethods.StrCmpLogicalSafe(a.Path, b.Path); break;
                case 0: return;
                default: compare = (a, b) => NativeMethods.StrCmpLogicalSafe(a.Name, b.Name); break;
            }

            var selected = new List<PdfItem>();
            foreach (int i in SelectedIndexes())
                selected.Add(_items[i]);

            // Stable sort: List.Sort is not stable, so keep the original order as tie-breaker.
            var order = new Dictionary<PdfItem, int>();
            for (int i = 0; i < _items.Count; i++)
                order[_items[i]] = i;
            _items.Sort((a, b) =>
            {
                int r = compare(a, b);
                if (descending) r = -r;
                return r != 0 ? r : order[a].CompareTo(order[b]);
            });

            _sortColumn = column;
            _sortDescending = descending;
            _list.SelectedIndices.Clear();
            foreach (PdfItem item in selected)
                _list.SelectedIndices.Add(_items.IndexOf(item));
            RefreshList();
            SetStatus("Lista ordenada por " + _list.Columns[column].Text.ToLowerInvariant() + (descending ? " (decrescente)." : "."));
        }

        private List<int> SelectedIndexes()
        {
            var indexes = new List<int>();
            foreach (int i in _list.SelectedIndices)
                indexes.Add(i);
            indexes.Sort();
            return indexes;
        }

        private void OnListKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Delete)
            {
                RemoveSelected();
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.A)
            {
                for (int i = 0; i < _items.Count; i++)
                    _list.SelectedIndices.Add(i);
                e.Handled = true;
            }
            else if (e.Alt && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down))
            {
                MoveSelected(e.KeyCode == Keys.Up ? -1 : 1);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter)
            {
                OnListDoubleClick();
                e.Handled = true;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.O))
            {
                if (!IsPrinting) ChooseFiles();
                return true;
            }

            if (keyData == (Keys.Control | Keys.P))
            {
                StartPrinting();
                return true;
            }

            if (keyData == Keys.F1)
            {
                ShowAbout();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void OnListDoubleClick()
        {
            if (_list.SelectedIndices.Count != 1)
                return;
            PdfItem item = _items[_list.SelectedIndices[0]];
            if (item.State == ItemState.NeedsPassword && !IsPrinting)
                AskPassword(item);
            else
                OpenSelected();
        }

        private void OpenSelected()
        {
            if (_list.SelectedIndices.Count != 1)
                return;
            PdfItem item = _items[_list.SelectedIndices[0]];
            try
            {
                Process.Start(new ProcessStartInfo(item.Path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Não foi possível abrir o arquivo:\n" + ex.Message, "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OpenSelectedFolder()
        {
            if (_list.SelectedIndices.Count != 1)
                return;
            PdfItem item = _items[_list.SelectedIndices[0]];
            try
            {
                Process.Start("explorer.exe", "/select,\"" + item.Path + "\"");
            }
            catch (Exception ex)
            {
                Log.Error("explorer /select", ex);
            }
        }

        private void AskPasswordForSelected()
        {
            if (_list.SelectedIndices.Count == 1)
                AskPassword(_items[_list.SelectedIndices[0]]);
        }

        private void AskPassword(PdfItem item)
        {
            using (var form = new PasswordForm(item.Name))
            {
                if (form.ShowDialog(this) != DialogResult.OK)
                    return;
                item.Password = form.Password;
                item.State = ItemState.Reading;
                item.Message = null;
                _counter.Enqueue(item);
                RefreshList();
            }
        }

        // ================================================================== drag and drop

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
                _dropZone.Highlight = true;
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            _dropZone.Highlight = false;
            var paths = e.Data != null ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;
            if (paths != null && paths.Length > 0)
            {
                // Let Explorer finish the drag before doing any work.
                BeginInvoke((MethodInvoker)delegate { AddPaths(paths, false); });
            }
        }

        // ================================================================== list display

        private void RefreshList()
        {
            if (_list.VirtualListSize != _items.Count)
                _list.VirtualListSize = _items.Count;
            _list.Invalidate();
        }

        private void UpdateEmptyState()
        {
            bool empty = _items.Count == 0;
            if (_dropZone.Visible == empty && _list.Visible == !empty)
                return;

            // The list and the drop area take each other's place: the keyboard focus goes along, instead of
            // jumping to the first field of the settings panel (a blinking cursor in "Quantidade").
            bool moveFocus = ActiveControl == null || (empty ? _list.Focused : _dropZone.Focused);
            if (!Ui.HighContrast)
            {
                _listHost.Padding = empty ? Padding.Empty : new Padding(1);
                _listHost.BackColor = empty ? SystemColors.Window : Ui.Border;
            }

            _dropZone.Visible = empty;
            _list.Visible = !empty;
            if (!empty)
                FillLastColumn();
            if (moveFocus && IsHandleCreated)
            {
                if (empty)
                    _dropZone.Focus();
                else
                    _list.Focus();
            }
        }

        /// <summary>The last column ("Pasta") takes the free width, so the list needs no horizontal scroll bar.</summary>
        private void FillLastColumn()
        {
            if (_fillingColumn || _list.Columns.Count == 0 || !_list.IsHandleCreated)
                return;
            _fillingColumn = true;
            try
            {
                int others = 0;
                for (int i = 0; i < _list.Columns.Count - 1; i++)
                    others += _list.Columns[i].Width;
                ColumnHeader last = _list.Columns[_list.Columns.Count - 1];
                int width = Math.Max(Ui.S(120), _list.ClientSize.Width - others);
                if (last.Width != width)
                    last.Width = width;
            }
            finally
            {
                _fillingColumn = false;
            }
        }

        private void OnRetrieveVirtualItem(object sender, RetrieveVirtualItemEventArgs e)
        {
            if (e.ItemIndex < 0 || e.ItemIndex >= _items.Count)
            {
                e.Item = new ListViewItem(new[] { string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty });
                return;
            }

            PdfItem item = _items[e.ItemIndex];
            string pages = item.PageCount >= 0 ? item.PageCount.ToString("N0") : (item.State == ItemState.Reading ? "..." : "-");
            var row = new ListViewItem(new[]
            {
                (e.ItemIndex + 1).ToString("N0"),
                item.Name,
                pages,
                Ui.FormatSize(item.Size),
                StatusText(item),
                item.Folder,
            }, 0);
            row.UseItemStyleForSubItems = false;
            Color color = StatusColor(item);
            row.SubItems[4].ForeColor = color;
            if (item.State == ItemState.Invalid || item.State == ItemState.Failed)
                row.SubItems[1].ForeColor = color;
            e.Item = row;
        }

        private static string StatusText(PdfItem item)
        {
            switch (item.State)
            {
                case ItemState.Reading: return "Lendo...";
                case ItemState.Ready: return "Pronto";
                case ItemState.NeedsPassword: return "Senha: " + item.Message;
                case ItemState.Invalid: return "Erro: " + item.Message;
                case ItemState.Waiting: return "Na fila";
                case ItemState.Printing:
                    return item.PrintProgressTotal > 0
                        ? "Imprimindo... " + item.PrintProgressDone.ToString("N0") + " de " + item.PrintProgressTotal.ToString("N0")
                        : "Imprimindo...";
                case ItemState.Printed: return "Enviado à impressora (" + Ui.Plural(item.PagesPrinted, "página", "páginas") + ")";
                case ItemState.PrintedWithWarnings: return "Enviado com aviso: " + item.Message;
                case ItemState.Failed: return "Não impresso: " + item.Message;
                case ItemState.Canceled: return "Cancelado";
                default: return string.Empty;
            }
        }

        private static Color StatusColor(PdfItem item)
        {
            switch (item.State)
            {
                case ItemState.Reading:
                case ItemState.Waiting:
                case ItemState.Canceled:
                    return Ui.MutedText;
                case ItemState.NeedsPassword:
                case ItemState.PrintedWithWarnings:
                    return Ui.Warning;
                case ItemState.Invalid:
                case ItemState.Failed:
                    return Ui.Error;
                case ItemState.Printing:
                    return Ui.Accent;
                case ItemState.Printed:
                    return Ui.Success;
                default:
                    return SystemColors.WindowText;
            }
        }

        private void OnRefreshTick()
        {
            if (_listDirty)
            {
                _listDirty = false;
                _list.Invalidate();
                UpdateSummary();
            }

            if (IsPrinting)
                UpdatePrintProgress();
        }

        private void UpdateSummary()
        {
            if (_summaryLabel == null)
                return;
            if (_items.Count == 0)
            {
                _summaryLabel.Text = "Nenhum arquivo na lista";
                UpdateButtons();
                return;
            }

            PageRange range = CurrentRange();
            long pages = 0;
            int reading = 0, problems = 0;
            foreach (PdfItem item in _items)
            {
                if (item.State == ItemState.Reading)
                    reading++;
                else if (item.State == ItemState.Invalid || item.State == ItemState.NeedsPassword)
                    problems++;
                if (item.PageCount > 0 && item.IsUsable)
                    pages += range != null ? range.CountPages(item.PageCount) : item.PageCount;
            }

            int copies = (int)_copies.Value;
            string text = Ui.Plural(_items.Count, "arquivo", "arquivos") + "  ·  " + pages.ToString("N0") + (pages == 1 ? " página" : " páginas");
            if (reading > 0)
                text += " (contando...)";
            if (copies > 1)
                text += "  ·  " + copies.ToString("N0") + " cópias = " + (pages * copies).ToString("N0") + " páginas";
            if (problems > 0)
                text += "  ·  " + Ui.Plural(problems, "com problema", "com problema");
            _summaryLabel.Text = text;
            UpdateButtons();
        }

        private PageRange CurrentRange()
        {
            if (!_somePages.Checked)
                return PageRange.All;
            PageRange range;
            string error;
            return PageRange.TryParse(_rangeText.Text, out range, out error) ? range : null;
        }

        private void SetStatus(string text)
        {
            if (_statusLabel != null)
                _statusLabel.Text = text;
        }

        private void UpdateButtons()
        {
            if (_printButton == null)
                return;
            bool busy = IsPrinting;
            bool hasItems = _items.Count > 0;
            bool hasSelection = _list.SelectedIndices.Count > 0;

            _addFilesButton.Enabled = !busy;
            _addFolderButton.Enabled = !busy;
            _removeButton.Enabled = !busy && hasSelection;
            _clearButton.Enabled = !busy && hasItems;
            _upButton.Enabled = !busy && hasSelection;
            _downButton.Enabled = !busy && hasSelection;
            _sortButton.Enabled = !busy && _items.Count > 1;
            _optionsButton.Enabled = !busy;
            _settingsTable.Enabled = !busy;
            _printButton.Enabled = !busy && hasItems && _printerReady;
            _printButton.Visible = !busy;
            _cancelButton.Visible = busy;
            _progress.Visible = busy;
        }

        private void UpdateCollateState()
        {
            _collate.Enabled = _copies.Value > 1;
        }

        // ================================================================== printers

        private void SetPrinterControlsLoading(string message)
        {
            _suppressEvents = true;
            try
            {
                foreach (ComboBox combo in new[] { _duplexCombo, _colorCombo, _paperCombo, _sourceCombo })
                {
                    combo.Items.Clear();
                    combo.Items.Add(new Choice(message, 0));
                    combo.SelectedIndex = 0;
                    combo.Enabled = false;
                }

                _propertiesButton.Enabled = false;
                _printerInfo.Text = string.Empty;
            }
            finally
            {
                _suppressEvents = false;
            }

            UpdateCollateState();
        }

        private void LoadPrinters()
        {
            _suppressEvents = true;
            try
            {
                _printerCombo.Items.Clear();
                _printerCombo.Items.Add("Carregando impressoras...");
                _printerCombo.SelectedIndex = 0;
                _printerCombo.Enabled = false;
            }
            finally
            {
                _suppressEvents = false;
            }

            string saved = _settings.GetString("Printer", null);

            RunInBackground(false, () =>
            {
                List<string> printers = null;
                string defaultPrinter = null;
                Exception error = null;
                try
                {
                    printers = PrinterService.GetPrinters();
                    defaultPrinter = PrinterService.GetDefaultPrinter();
                }
                catch (Exception ex)
                {
                    error = ex;
                    Log.Error("Falha ao listar impressoras", ex);
                }

                OnUi(() => OnPrintersLoaded(printers, defaultPrinter, saved, error));
            });
        }

        private void OnPrintersLoaded(List<string> printers, string defaultPrinter, string saved, Exception error)
        {
            _suppressEvents = true;
            try
            {
                _printerCombo.Items.Clear();
                if (printers == null || printers.Count == 0)
                {
                    _printerCombo.Items.Add("Nenhuma impressora instalada");
                    _printerCombo.SelectedIndex = 0;
                    _printerCombo.Enabled = false;
                    SetPrinterControlsLoading("-");
                    _printerInfo.Text = error != null ? "Erro ao listar impressoras." : "Instale uma impressora no Windows.";
                    _printerReady = false;
                    UpdateButtons();
                    return;
                }

                foreach (string printer in printers)
                    _printerCombo.Items.Add(printer);
                _printerCombo.Enabled = true;

                string choice = null;
                if (!string.IsNullOrEmpty(saved) && printers.Contains(saved))
                    choice = saved;
                else if (!string.IsNullOrEmpty(defaultPrinter) && printers.Contains(defaultPrinter))
                    choice = defaultPrinter;
                else
                    choice = printers[0];
                _printerCombo.SelectedItem = choice;
            }
            finally
            {
                _suppressEvents = false;
            }

            SelectPrinter((string)_printerCombo.SelectedItem);
        }

        private void SelectPrinter(string name)
        {
            // Remember the settings of the previous printer.
            if (_devMode != null && !string.IsNullOrEmpty(_printerName))
                _settings.SetString("DevMode." + _printerName, _devMode.ToBase64());

            int request = ++_printerRequest;
            _printerName = name;
            _devMode = null;
            _caps = null;
            _printerReady = false;
            SetPrinterControlsLoading("Carregando...");
            UpdateButtons();

            string savedMode = _settings.GetString("DevMode." + name, null);
            RunInBackground(false, () =>
            {
                PrinterCapabilities caps = null;
                DevMode mode = null;
                Exception error = null;
                try
                {
                    caps = PrinterService.GetCapabilities(name);
                    DevMode defaults = PrinterService.GetDefaultDevMode(name);
                    mode = defaults;
                    DevMode saved = DevMode.FromBase64(savedMode);
                    if (saved != null && defaults != null && saved.IsCompatibleWith(defaults))
                    {
                        try { mode = PrinterService.Merge(name, saved) ?? defaults; }
                        catch (Exception ex) { Log.Error("Configurações salvas recusadas pelo driver", ex); }
                    }
                }
                catch (Exception ex)
                {
                    error = ex;
                    Log.Error("Falha ao ler a impressora " + name, ex);
                }

                OnUi(() =>
                {
                    if (request == _printerRequest)
                        OnPrinterLoaded(name, caps, mode, error);
                });
            });
        }

        private void OnPrinterLoaded(string name, PrinterCapabilities caps, DevMode mode, Exception error)
        {
            if (mode == null || caps == null)
            {
                SetPrinterControlsLoading("-");
                _printerInfo.Text = "Impressora indisponível" + (error != null ? ": " + error.Message : ".");
                _toolTip.SetToolTip(_printerInfo, _printerInfo.Text);
                _printerReady = false;
                UpdateButtons();
                return;
            }

            _caps = caps;
            _devMode = mode;
            _printerReady = true;
            FillPrinterControls();
            _propertiesButton.Enabled = true;

            var info = new List<string>();
            info.Add(caps.IsColor ? "Colorida" : "Preto e branco");
            info.Add(caps.CanDuplex ? "frente e verso" : "só frente");
            _printerInfo.Text = string.Join(", ", info.ToArray());
            _toolTip.SetToolTip(_printerInfo, name);
            UpdateButtons();
        }

        private void FillPrinterControls()
        {
            _suppressEvents = true;
            try
            {
                // Duplex
                _duplexCombo.Items.Clear();
                if (_caps.CanDuplex)
                {
                    _duplexCombo.Items.Add(new Choice("Não (só frente)", DevMode.DMDUP_SIMPLEX));
                    _duplexCombo.Items.Add(new Choice("Sim - virar na borda longa", DevMode.DMDUP_VERTICAL));
                    _duplexCombo.Items.Add(new Choice("Sim - virar na borda curta", DevMode.DMDUP_HORIZONTAL));
                    int duplex = _devMode.Has(DevMode.DM_DUPLEX) ? _devMode.Duplex : DevMode.DMDUP_SIMPLEX;
                    if (!SelectValue(_duplexCombo, duplex))
                        _duplexCombo.SelectedIndex = 0;
                    _duplexCombo.Enabled = true;
                }
                else
                {
                    _duplexCombo.Items.Add(new Choice("Não disponível nesta impressora", DevMode.DMDUP_SIMPLEX));
                    _duplexCombo.SelectedIndex = 0;
                    _duplexCombo.Enabled = false;
                }

                // Color
                _colorCombo.Items.Clear();
                if (_caps.IsColor)
                {
                    _colorCombo.Items.Add(new Choice("Colorido", DevMode.DMCOLOR_COLOR));
                    _colorCombo.Items.Add(new Choice("Preto e branco (tons de cinza)", DevMode.DMCOLOR_MONOCHROME));
                    int color = _devMode.Has(DevMode.DM_COLOR) ? _devMode.Color : DevMode.DMCOLOR_COLOR;
                    if (!SelectValue(_colorCombo, color))
                        _colorCombo.SelectedIndex = 0;
                    _colorCombo.Enabled = true;
                }
                else
                {
                    _colorCombo.Items.Add(new Choice("Preto e branco", DevMode.DMCOLOR_MONOCHROME));
                    _colorCombo.SelectedIndex = 0;
                    _colorCombo.Enabled = false;
                }

                // Paper
                _paperCombo.Items.Clear();
                _paperCombo.Items.Add(new Choice("Automático (pelo tamanho do PDF)", AutoPaperValue));
                foreach (PaperInfo paper in _caps.Papers)
                    _paperCombo.Items.Add(new Choice(PaperLabel(paper), paper.Id));
                if (_settings.GetBool("Paper.Auto", false) && _caps.Papers.Count > 0)
                    _paperCombo.SelectedIndex = 0;
                else if (!SelectValue(_paperCombo, _devMode.PaperSize))
                    _paperCombo.SelectedIndex = _paperCombo.Items.Count > 1 ? 1 : 0;
                _paperCombo.Enabled = _caps.Papers.Count > 0;
                _toolTip.SetToolTip(_paperCombo, "Automático: cada página sai no papel do mesmo tamanho dela, se a impressora tiver (ex.: A4 e A3 misturados).\n" +
                                                 "Páginas de outros tamanhos saem no papel padrão (" + PaperName(_devMode.PaperSize) + "), ajustadas.");

                // Tray
                _sourceCombo.Items.Clear();
                if (_caps.Bins.Count > 0)
                {
                    foreach (BinInfo bin in _caps.Bins)
                        _sourceCombo.Items.Add(new Choice(bin.Name, bin.Id));
                    if (!SelectValue(_sourceCombo, _devMode.DefaultSource))
                        _sourceCombo.SelectedIndex = 0;
                    _sourceCombo.Enabled = _caps.Bins.Count > 1;
                }
                else
                {
                    _sourceCombo.Items.Add(new Choice("Padrão da impressora", 0));
                    _sourceCombo.SelectedIndex = 0;
                    _sourceCombo.Enabled = false;
                }

                // Copies from the driver settings, if the user changed them there.
                UpdateCollateState();
            }
            finally
            {
                _suppressEvents = false;
            }
        }

        private string PaperName(short id)
        {
            if (_caps != null)
            {
                foreach (PaperInfo paper in _caps.Papers)
                {
                    if (paper.Id == id)
                        return paper.Name;
                }
            }

            return "da impressora";
        }

        private static string PaperLabel(PaperInfo paper)
        {
            if (paper.Width > 0 && paper.Height > 0)
                return paper.Name + "  (" + (paper.Width / 10.0).ToString("0.#") + " x " + (paper.Height / 10.0).ToString("0.#") + " mm)";
            return paper.Name;
        }

        private void OnDevModeComboChanged()
        {
            if (_suppressEvents || _devMode == null)
                return;
            ApplyCombosToDevMode(_devMode);
            UpdateSummary();
        }

        /// <summary>Writes the duplex/color/paper/tray choices into a DEVMODE.</summary>
        private void ApplyCombosToDevMode(DevMode mode)
        {
            if (_caps == null)
                return;
            if (_caps.CanDuplex && _duplexCombo.SelectedItem is Choice)
                mode.Duplex = (short)SelectedValue(_duplexCombo, DevMode.DMDUP_SIMPLEX);
            if (_caps.IsColor && _colorCombo.SelectedItem is Choice)
                mode.Color = (short)SelectedValue(_colorCombo, DevMode.DMCOLOR_COLOR);
            int paper = SelectedValue(_paperCombo, AutoPaperValue);
            if (paper != AutoPaperValue && paper != 0 && mode.PaperSize != paper)
                mode.SetPaperSize((short)paper);
            if (_caps.Bins.Count > 0 && _sourceCombo.SelectedItem is Choice)
                mode.DefaultSource = (short)SelectedValue(_sourceCombo, 0);
        }

        private void ApplyOrientation(DevMode mode)
        {
            var orientation = (OrientationMode)SelectedValue(_orientationCombo, 0);
            mode.Orientation = orientation == OrientationMode.Landscape ? DevMode.DMORIENT_LANDSCAPE : DevMode.DMORIENT_PORTRAIT;
        }

        private void ShowPrinterProperties()
        {
            if (_devMode == null || string.IsNullOrEmpty(_printerName))
                return;
            DevMode input = _devMode.Clone();
            ApplyCombosToDevMode(input);
            ApplyOrientation(input);
            input.Copies = (short)Math.Min(short.MaxValue, (int)_copies.Value);
            input.Collate = _collate.Checked ? DevMode.DMCOLLATE_TRUE : DevMode.DMCOLLATE_FALSE;

            DevMode result;
            try
            {
                Cursor = Cursors.WaitCursor;
                result = PrinterService.ShowPropertiesDialog(Handle, _printerName, input);
            }
            catch (Exception ex)
            {
                Log.Error("Propriedades da impressora", ex);
                MessageBox.Show(this, "Não foi possível abrir as propriedades da impressora:\n" + ex.Message, "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            finally
            {
                Cursor = Cursors.Default;
            }

            if (result == null)
                return; // canceled

            _devMode = result;
            bool autoPaper = SelectedValue(_paperCombo, 0) == AutoPaperValue;
            FillPrinterControls();
            if (autoPaper)
                SelectValue(_paperCombo, AutoPaperValue);

            _suppressEvents = true;
            try
            {
                // Only what the user changed in the driver window is copied back to the main window.
                if (result.Has(DevMode.DM_ORIENTATION) && result.Orientation != input.Orientation)
                {
                    if (result.Orientation == DevMode.DMORIENT_LANDSCAPE)
                        SelectValue(_orientationCombo, (int)OrientationMode.Landscape);
                    else if (result.Orientation == DevMode.DMORIENT_PORTRAIT)
                        SelectValue(_orientationCombo, (int)OrientationMode.Portrait);
                }

                // Drivers that cannot make copies or collate report 1 copy / not collated: MultiPrint does
                // both itself in that case, so the user's choice is kept.
                if (result.Has(DevMode.DM_COPIES) && _caps.MaxCopies > 1 && result.Copies != input.Copies &&
                    result.Copies >= 1 && result.Copies <= 9999)
                    _copies.Value = result.Copies;
                if (result.Has(DevMode.DM_COLLATE) && _caps.CanCollate && result.Collate != input.Collate)
                    _collate.Checked = result.Collate == DevMode.DMCOLLATE_TRUE;
            }
            finally
            {
                _suppressEvents = false;
            }

            _settings.SetString("DevMode." + _printerName, _devMode.ToBase64());
            UpdateSummary();
            SetStatus("Configurações do driver atualizadas.");
        }

        private static bool SelectValue(ComboBox combo, int value)
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                var choice = combo.Items[i] as Choice;
                if (choice != null && choice.Value == value)
                {
                    combo.SelectedIndex = i;
                    return true;
                }
            }

            return false;
        }

        private static int SelectedValue(ComboBox combo, int fallback)
        {
            var choice = combo.SelectedItem as Choice;
            return choice != null ? choice.Value : fallback;
        }

        // ================================================================== printing

        private bool IsPrinting { get { return _printThread != null; } }

        private void StartPrinting()
        {
            if (IsPrinting || !_printerReady || _devMode == null || _items.Count == 0)
                return;

            PageRange range = PageRange.All;
            if (_somePages.Checked)
            {
                string error;
                if (!PageRange.TryParse(_rangeText.Text, out range, out error))
                {
                    MessageBox.Show(this, error, "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    _rangeText.Focus();
                    return;
                }
            }

            var toPrint = new List<PdfItem>();
            var skipped = new List<string>();
            foreach (PdfItem item in _items)
            {
                if (item.IsUsable)
                    toPrint.Add(item);
                else
                    skipped.Add(item.Name + ": " + item.Message);
            }

            if (toPrint.Count == 0)
            {
                MessageBox.Show(this, "Nenhum arquivo da lista pode ser impresso. Verifique a coluna \"Situação\".", "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int copies = (int)_copies.Value;
            if (_settings.GetBool("ConfirmPrint", true) && !ConfirmPrinting(toPrint, skipped, range, copies))
                return;

            DevMode mode = _devMode.Clone();
            ApplyCombosToDevMode(mode);
            ApplyOrientation(mode);

            int quality = SelectedValue(_qualityCombo, 0);
            var request = new PrintRequest
            {
                PrinterName = _printerName,
                DevMode = mode,
                Capabilities = _caps,
                Range = range,
                Scale = (ScaleMode)SelectedValue(_scaleCombo, 0),
                AutoRotate = (OrientationMode)SelectedValue(_orientationCombo, 0) == OrientationMode.Auto,
                AutoPaper = SelectedValue(_paperCombo, 0) == AutoPaperValue,
                SingleJob = SelectedValue(_jobCombo, 0) == 1,
                Mode = quality == 0 ? RenderMode.Vector : RenderMode.Raster,
                RasterDpi = quality == 2 ? 600 : quality == 3 ? 150 : 300,
                Annotations = _annotations.Checked,
                Grayscale = _caps.IsColor && SelectedValue(_colorCombo, DevMode.DMCOLOR_COLOR) == DevMode.DMCOLOR_MONOCHROME,
                Copies = copies,
                Collate = _collate.Checked,
            };

            foreach (PdfItem item in toPrint)
            {
                request.Items.Add(new PrintJobItem { Path = item.Path, Password = item.Password, DisplayName = item.Name });
                item.State = ItemState.Waiting;
                item.Message = null;
                item.PagesPrinted = 0;
                item.PrintProgressDone = 0;
                item.PrintProgressTotal = 0;
            }

            SavePrintSettings();
            _settings.Save();

            try
            {
                Pdfium.EnsureInitialized();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Error);
                foreach (PdfItem item in toPrint)
                    item.State = ItemState.Ready;
                return;
            }

            _printingItems = toPrint;
            _printingIndex = -1;
            _engine = new PrintEngine(request, this);
            _printStarted = DateTime.Now;
            Log.Info("Impressão iniciada: " + toPrint.Count + " arquivos em \"" + _printerName + "\"");

            _printThread = new Thread(PrintThreadMain) { IsBackground = true, Name = "MultiPrint printing" };
            _printThread.SetApartmentState(ApartmentState.STA); // some drivers show dialogs (e.g. "Save as")
            _cancelButton.Enabled = true;
            _cancelButton.Text = "Cancelar";
            _progress.Value = 0;
            UpdateButtons();
            RefreshList();
            SetStatus("Preparando a impressão...");
            _printThread.Start();
        }

        /// <summary>Shows the summary before printing; false when the user gives up.</summary>
        private bool ConfirmPrinting(List<PdfItem> toPrint, List<string> skipped, PageRange range, int copies)
        {
            var summary = new PrintSummary
            {
                Files = toPrint.Count,
                Copies = copies,
                Collate = _collate.Checked,
                PrinterName = _printerName,
            };

            foreach (PdfItem item in toPrint)
            {
                if (item.PageCount >= 0)
                    summary.Pages += range.CountPages(item.PageCount);
                else
                    summary.PagesUnknown = true;
            }

            if (!range.IsAll)
                summary.Settings.Add(new KeyValuePair<string, string>("Páginas", _rangeText.Text.Trim() + " de cada arquivo"));
            summary.Settings.Add(new KeyValuePair<string, string>("Papel", _paperCombo.Text));
            summary.Settings.Add(new KeyValuePair<string, string>("Frente e verso", _duplexCombo.Text));
            summary.Settings.Add(new KeyValuePair<string, string>("Cor", _colorCombo.Text));
            summary.Skipped.AddRange(skipped);

            using (var form = new ConfirmPrintForm(summary))
            {
                if (form.ShowDialog(this) != DialogResult.OK)
                    return false;
                if (form.DontAskAgain)
                    _settings.SetBool("ConfirmPrint", false); // saved with the print settings right after
            }

            return true;
        }

        private void PrintThreadMain()
        {
            try
            {
                _engine.Run();
            }
            catch (Exception ex)
            {
                Log.Error("Falha na impressão", ex);
                OnUi(() => MessageBox.Show(this, "Erro inesperado durante a impressão:\n" + ex.Message, "MultiPrint", MessageBoxButtons.OK, MessageBoxIcon.Error));
            }
            finally
            {
                OnUi(OnPrintCompleted);
            }
        }

        private void CancelPrinting()
        {
            if (_engine == null)
                return;
            _engine.Cancel();
            _cancelButton.Enabled = false;
            _cancelButton.Text = "Cancelando...";
            SetStatus("Cancelando: a página atual termina de ser enviada e o restante é descartado...");
        }

        private void UpdatePrintProgress()
        {
            if (_printingItems == null || _printingItems.Count == 0)
                return;
            double done = 0;
            int finished = 0;
            foreach (PdfItem item in _printingItems)
            {
                switch (item.State)
                {
                    case ItemState.Printed:
                    case ItemState.PrintedWithWarnings:
                    case ItemState.Failed:
                    case ItemState.Canceled:
                        done += 1;
                        finished++;
                        break;
                    case ItemState.Printing:
                        if (item.PrintProgressTotal > 0)
                            done += Math.Min(1.0, item.PrintProgressDone / (double)item.PrintProgressTotal);
                        break;
                }
            }

            _progress.Value = Math.Max(0, Math.Min(1000, (int)(done * 1000 / _printingItems.Count)));
            int index = _printingIndex;
            if (_engine != null && _engine.CancelRequested)
                return;
            if (index >= 0 && index < _printingItems.Count)
            {
                PdfItem current = _printingItems[index];
                string text = "Imprimindo " + (index + 1).ToString("N0") + " de " + _printingItems.Count.ToString("N0") + ": " + current.Name;
                if (current.PrintProgressTotal > 0)
                    text += " - página " + Math.Min(current.PrintProgressDone + 1, current.PrintProgressTotal).ToString("N0") + " de " + current.PrintProgressTotal.ToString("N0");
                SetStatus(text);
            }
        }

        private void OnPrintCompleted()
        {
            List<PdfItem> items = _printingItems ?? new List<PdfItem>();
            bool canceled = _engine != null && _engine.CancelRequested;
            _printThread = null;
            _engine = null;
            _printingItems = null;
            _printingIndex = -1;
            UpdateButtons();
            RefreshList();
            UpdateSummary();

            int ok = 0, warnings = 0, failed = 0, canceledCount = 0;
            long pages = 0;
            var problems = new List<string>();
            foreach (PdfItem item in items)
            {
                switch (item.State)
                {
                    case ItemState.Printed: ok++; pages += item.PagesPrinted; break;
                    case ItemState.PrintedWithWarnings:
                        warnings++;
                        pages += item.PagesPrinted;
                        problems.Add(item.Name + ": " + item.Message);
                        break;
                    case ItemState.Canceled: canceledCount++; break;
                    case ItemState.Waiting:
                    case ItemState.Printing:
                        item.State = ItemState.Canceled;
                        canceledCount++;
                        break;
                    default:
                        failed++;
                        problems.Add(item.Name + ": " + item.Message);
                        break;
                }
            }

            TimeSpan elapsed = DateTime.Now - _printStarted;
            Log.Info("Impressão concluída: ok=" + ok + " avisos=" + warnings + " falhas=" + failed + " canceladas=" + canceledCount + " páginas=" + pages + " tempo=" + elapsed);
            string sent = Ui.Plural(ok + warnings, "arquivo enviado", "arquivos enviados") + " (" + Ui.Plural((int)Math.Min(int.MaxValue, pages), "página", "páginas") + ")";
            SetStatus((canceled ? "Impressão cancelada. " : "Concluído: ") + sent + (failed > 0 ? " · " + Ui.Plural(failed, "falha", "falhas") : string.Empty) + ".");
            _progress.Value = 1000;

            if (_closeAfterPrint)
            {
                Close();
                return;
            }

            CompletionKind kind = canceled ? CompletionKind.Canceled
                : ok + warnings == 0 ? CompletionKind.Failed
                : problems.Count > 0 ? CompletionKind.Warning
                : CompletionKind.Success;
            if (!ContainsFocus)
                BringToFrontSafely();
            using (var form = new CompletionForm(kind, ok + warnings, items.Count, pages, _printerName, problems))
            {
                form.ShowDialog(this);
                if (form.ClearListRequested)
                    ClearList(false);
            }
        }

        // IPrintObserver: called on the printing thread; the refresh timer updates the screen.

        void IPrintObserver.ItemStarted(int item)
        {
            List<PdfItem> items = _printingItems;
            if (items == null || item < 0 || item >= items.Count)
                return;
            _printingIndex = item;
            PdfItem pdf = items[item];
            pdf.PrintProgressDone = 0;
            pdf.PrintProgressTotal = 0;
            pdf.State = ItemState.Printing;
            _listDirty = true;
        }

        void IPrintObserver.PageProgress(int item, int done, int total)
        {
            List<PdfItem> items = _printingItems;
            if (items == null || item < 0 || item >= items.Count)
                return;
            PdfItem pdf = items[item];
            pdf.PrintProgressTotal = total;
            pdf.PrintProgressDone = done;
            _listDirty = true;
        }

        void IPrintObserver.ItemFinished(int item, int pagesPrinted, string error, bool canceled)
        {
            List<PdfItem> items = _printingItems;
            if (items == null || item < 0 || item >= items.Count)
                return;
            PdfItem pdf = items[item];
            pdf.PagesPrinted = pagesPrinted;
            pdf.Message = error;
            if (canceled)
                pdf.State = ItemState.Canceled;
            else if (pagesPrinted > 0)
                pdf.State = error == null ? ItemState.Printed : ItemState.PrintedWithWarnings;
            else
                pdf.State = ItemState.Failed;
            if (pdf.State == ItemState.Failed && string.IsNullOrEmpty(pdf.Message))
                pdf.Message = "erro desconhecido";
            _listDirty = true;
        }

        // ================================================================== dialogs

        private void ShowOptions()
        {
            using (var form = new OptionsForm(_settings))
            {
                if (form.ShowDialog(this) == DialogResult.OK)
                    SetStatus("Opções salvas.");
            }
        }

        private void ShowAbout()
        {
            using (var form = new AboutForm())
                form.ShowDialog(this);
        }

        // ================================================================== new versions

        /// <summary>At most once a day, in the background: asks GitHub for the latest version and shows the bar when there is a newer one.</summary>
        private void CheckForUpdates()
        {
            if (!_settings.GetBool("Update.Check", true))
                return;

            DateTime last;
            if (DateTime.TryParse(_settings.GetString("Update.LastCheck", string.Empty), CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out last) &&
                DateTime.UtcNow - last < TimeSpan.FromHours(20) && DateTime.UtcNow >= last)
                return;

            RunInBackground(false, () =>
            {
                ReleaseInfo latest;
                try
                {
                    latest = UpdateChecker.FetchLatest();
                }
                catch (Exception ex)
                {
                    Log.Info("Não foi possível procurar uma nova versão: " + ex.Message);
                    return;
                }

                OnUi(() =>
                {
                    _settings.SetString("Update.LastCheck", DateTime.UtcNow.ToString("u", CultureInfo.InvariantCulture));
                    _settings.Save();
                    Version current = UpdateChecker.CurrentVersion;
                    if (latest == null || latest.Version <= current)
                        return;
                    if (_settings.GetString("Update.Skip", string.Empty) == latest.Version.ToString(3))
                        return;
                    Log.Info("Nova versão disponível: " + latest.Version.ToString(3));
                    _updateBar.ShowRelease(latest, current);
                });
            });
        }

        private void DownloadUpdate()
        {
            ReleaseInfo release = _updateBar.Release;
            Ui.OpenInBrowser(this, release != null ? release.PageUrl : UpdateChecker.LatestPage);
            _updateBar.Visible = false;
        }

        private void SkipUpdate()
        {
            if (_updateBar.Release != null)
            {
                _settings.SetString("Update.Skip", _updateBar.Release.Version.ToString(3));
                _settings.Save();
            }

            _updateBar.Visible = false;
            SetStatus("Esta versão não será mais avisada. Para procurar de novo, use Sobre > Procurar atualizações.");
        }

        // ================================================================== threading helpers

        private void OnUi(MethodInvoker action)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated)
                    return;
                BeginInvoke(action);
            }
            catch (InvalidOperationException)
            {
                // Window closed meanwhile.
            }
        }

        private static void RunInBackground(bool sta, ThreadStart work)
        {
            var thread = new Thread(() =>
            {
                try
                {
                    work();
                }
                catch (Exception ex)
                {
                    Log.Error("Falha em tarefa de segundo plano", ex);
                }
            })
            { IsBackground = true, Name = "MultiPrint worker" };
            if (sta)
                thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
    }
}
