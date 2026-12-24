using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PdfToKindle
{
    public class MainForm : Form
    {
        private ListBox _lstFiles;
        private Button _btnAdd, _btnRemove, _btnClear;
        private ComboBox _cmbFormat, _cmbMode, _cmbCover, _cmbFontSize;
        private TextBox _txtCustomCover, _txtOutputDir, _txtTitle, _txtAuthor;
        private Button _btnBrowseCover, _btnBrowseOut, _btnConvert, _btnOpenOut;
        private CheckBox _chkGrayscale, _chkBlankPages, _chkAutoCrop;
        private NumericUpDown _numQuality;
        private ProgressBar _progress;
        private Label _lblStatus;
        private TextBox _txtLog;

        private string _lastOutputDir;
        private bool _busy;

        // Palette: Clean Dark Editorial Slate + Warm Amber Accent
        private static readonly Color BgMain = Color.FromArgb(24, 27, 32);
        private static readonly Color BgCard = Color.FromArgb(34, 38, 46);
        private static readonly Color BgInput = Color.FromArgb(45, 50, 60);
        private static readonly Color FgText = Color.FromArgb(238, 240, 244);
        private static readonly Color FgMuted = Color.FromArgb(164, 172, 184);
        private static readonly Color Accent = Color.FromArgb(228, 155, 62);
        private static readonly Color AccentHover = Color.FromArgb(240, 172, 82);
        private static readonly Color BorderCol = Color.FromArgb(62, 68, 82);

        public MainForm(string[] initialFiles = null)
        {
            Text = "PDF to Kindle — Conversor e Otimizador de PDFs para Kindle";
            Size = new Size(860, 720);
            MinimumSize = new Size(780, 660);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = BgMain;
            ForeColor = FgText;
            Font = new Font("Segoe UI", 9.5f);
            AllowDrop = true;

            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;

            BuildUI();

            if (initialFiles != null)
            {
                foreach (var f in initialFiles)
                    if (File.Exists(f) && f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                        AddFile(f);
            }
        }

        private void BuildUI()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16),
                ColumnCount = 1,
                RowCount = 5,
                BackColor = BgMain
            };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // Header
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 138));  // File queue + drop zone
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // Options card
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // Action bar + progress
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // Log box
            Controls.Add(root);

            // 1. Header
            var headerPanel = new Panel { Dock = DockStyle.Top, Height = 50, Margin = new Padding(0, 0, 0, 8) };
            var lblTitle = new Label
            {
                Text = "PDF to Kindle",
                Font = new Font("Segoe UI Semibold", 16f),
                ForeColor = FgText,
                AutoSize = true,
                Location = new Point(0, 0)
            };
            var lblSub = new Label
            {
                Text = "Converta PDFs pesados em EPUB refluível e/ou PDF sob medida para a tela do Kindle — arraste e solte seus arquivos abaixo.",
                Font = new Font("Segoe UI", 9f),
                ForeColor = FgMuted,
                AutoSize = true,
                Location = new Point(2, 30)
            };
            headerPanel.Controls.Add(lblTitle);
            headerPanel.Controls.Add(lblSub);
            root.Controls.Add(headerPanel, 0, 0);

            // 2. Files Card
            var filesCard = MakeCard();
            filesCard.Dock = DockStyle.Fill;
            filesCard.Margin = new Padding(0, 0, 0, 10);
            var filesGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, BackColor = BgCard };
            filesGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            filesGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
            filesGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            filesGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var lblQueue = new Label
            {
                Text = "Arquivos PDF (arraste e solte aqui ou clique em Adicionar):",
                ForeColor = FgMuted,
                Font = new Font("Segoe UI Semibold", 9f),
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 6)
            };
            filesGrid.Controls.Add(lblQueue, 0, 0);
            filesGrid.SetColumnSpan(lblQueue, 2);

            _lstFiles = new ListBox
            {
                Dock = DockStyle.Fill,
                BackColor = BgInput,
                ForeColor = FgText,
                BorderStyle = BorderStyle.FixedSingle,
                HorizontalScrollbar = true,
                SelectionMode = SelectionMode.MultiExtended,
                Margin = new Padding(0, 0, 10, 0)
            };
            filesGrid.Controls.Add(_lstFiles, 0, 1);

            var fileBtns = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = BgCard };
            _btnAdd = MakeSecondaryButton("Adicionar PDF...", 128);
            _btnRemove = MakeSecondaryButton("Remover", 128);
            _btnClear = MakeSecondaryButton("Limpar lista", 128);
            _btnAdd.Click += (s, e) => BrowsePdfs();
            _btnRemove.Click += (s, e) => RemoveSelectedFiles();
            _btnClear.Click += (s, e) => _lstFiles.Items.Clear();
            fileBtns.Controls.AddRange(new Control[] { _btnAdd, _btnRemove, _btnClear });
            filesGrid.Controls.Add(fileBtns, 1, 1);

            filesCard.Controls.Add(filesGrid);
            root.Controls.Add(filesCard, 0, 1);

            // 3. Options Card
            var optCard = MakeCard();
            optCard.Dock = DockStyle.Top;
            optCard.AutoSize = true;
            optCard.Margin = new Padding(0, 0, 0, 10);

            var g = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 4,
                RowCount = 6,
                BackColor = BgCard
            };
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            // Row 0: Formato + Modo
            g.Controls.Add(MakeLabel("Formato de saída:"), 0, 0);
            _cmbFormat = MakeCombo(new[] { "Ambos (EPUB + PDF Kindle)", "Somente EPUB (Send to Kindle)", "Somente PDF Kindle (USB)" }, 0);
            g.Controls.Add(_cmbFormat, 1, 0);

            g.Controls.Add(MakeLabel("Modo de leitura:"), 2, 0);
            _cmbMode = MakeCombo(new[] { "Automático (recomendado)", "Texto + Ilustrações (refluível)", "Visual / Escaneado (recorte)" }, 0);
            g.Controls.Add(_cmbMode, 3, 0);

            // Row 1: Capa + Fonte PDF
            g.Controls.Add(MakeLabel("Capa do livro:"), 0, 1);
            _cmbCover = MakeCombo(new[] { "Automática (pág. 1 ou gerar)", "Sempre gerar capa estilizada", "Imagem personalizada...", "Sem capa" }, 0);
            _cmbCover.SelectedIndexChanged += (s, e) => UpdateCoverState();
            g.Controls.Add(_cmbCover, 1, 1);

            g.Controls.Add(MakeLabel("Fonte (PDF Kindle):"), 2, 1);
            _cmbFontSize = MakeCombo(new[] { "Pequena (9.5 pt)", "Padrão Kindle (10.2 pt)", "Grande (11.5 pt)", "Extra grande (12.8 pt)" }, 1);
            g.Controls.Add(_cmbFontSize, 3, 1);

            // Row 2: Custom cover path + JPEG Quality
            g.Controls.Add(MakeLabel("Imagem de capa:"), 0, 2);
            var covRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Height = 28, Margin = new Padding(0, 3, 8, 3), BackColor = BgCard };
            covRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            covRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36));
            _txtCustomCover = MakeTextBox("(somente se escolher Imagem personalizada)");
            _txtCustomCover.Enabled = false;
            _btnBrowseCover = MakeSecondaryButton("...", 32);
            _btnBrowseCover.Height = 25;
            _btnBrowseCover.Enabled = false;
            _btnBrowseCover.Click += (s, e) => BrowseCustomCover();
            covRow.Controls.Add(_txtCustomCover, 0, 0);
            covRow.Controls.Add(_btnBrowseCover, 1, 0);
            g.Controls.Add(covRow, 1, 2);

            g.Controls.Add(MakeLabel("Qualidade JPEG:"), 2, 2);
            var qPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = BgCard, Margin = new Padding(0, 3, 0, 3), AutoSize = true };
            _numQuality = new NumericUpDown
            {
                Minimum = 55, Maximum = 96, Value = 86, Width = 64,
                BackColor = BgInput, ForeColor = FgText, BorderStyle = BorderStyle.FixedSingle
            };
            var lblQHint = new Label { Text = "%  (86% = ótimo equilíbrio tamanho/nitidez)", ForeColor = FgMuted, AutoSize = true, Padding = new Padding(4, 4, 0, 0), Font = new Font("Segoe UI", 8.5f) };
            qPanel.Controls.Add(_numQuality);
            qPanel.Controls.Add(lblQHint);
            g.Controls.Add(qPanel, 3, 2);

            // Row 3: Título / Autor (opcional)
            g.Controls.Add(MakeLabel("Título (opcional):"), 0, 3);
            _txtTitle = MakeTextBox("");
            g.Controls.Add(_txtTitle, 1, 3);

            g.Controls.Add(MakeLabel("Autor (opcional):"), 2, 3);
            _txtAuthor = MakeTextBox("");
            g.Controls.Add(_txtAuthor, 3, 3);

            // Row 4: Output directory
            g.Controls.Add(MakeLabel("Pasta de saída:"), 0, 4);
            var outRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Height = 28, Margin = new Padding(0, 3, 0, 3), BackColor = BgCard };
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
            _txtOutputDir = MakeTextBox("");
            var lblOutTip = new ToolTip();
            lblOutTip.SetToolTip(_txtOutputDir, "Deixe em branco para salvar na mesma pasta de cada PDF original.");
            _btnBrowseOut = MakeSecondaryButton("Escolher...", 90);
            _btnBrowseOut.Height = 25;
            _btnBrowseOut.Click += (s, e) => BrowseOutputFolder();
            outRow.Controls.Add(_txtOutputDir, 0, 0);
            outRow.Controls.Add(_btnBrowseOut, 1, 0);
            g.Controls.Add(outRow, 1, 4);
            g.SetColumnSpan(outRow, 3);

            // Row 5: Checkboxes
            var chkFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = BgCard, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
            _chkGrayscale = MakeCheckBox("Converter imagens para P&B com contraste e-ink", false);
            _chkBlankPages = MakeCheckBox("Remover páginas em branco", true);
            _chkAutoCrop = MakeCheckBox("Recortar margens brancas (modo visual)", true);
            chkFlow.Controls.AddRange(new Control[] { _chkGrayscale, _chkBlankPages, _chkAutoCrop });
            g.Controls.Add(chkFlow, 0, 5);
            g.SetColumnSpan(chkFlow, 4);

            optCard.Controls.Add(g);
            root.Controls.Add(optCard, 0, 2);

            // 4. Action & Progress Bar
            var actPanel = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 2, BackColor = BgMain, Margin = new Padding(0, 0, 0, 8) };
            actPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _lblStatus = new Label { Text = "Pronto. Adicione um ou mais PDFs para começar.", ForeColor = FgMuted, AutoSize = true, Margin = new Padding(0, 0, 0, 5) };
            actPanel.Controls.Add(_lblStatus, 0, 0);
            actPanel.SetColumnSpan(_lblStatus, 2);

            _progress = new ProgressBar { Dock = DockStyle.Fill, Height = 36, Minimum = 0, Maximum = 100, Style = ProgressBarStyle.Continuous, Margin = new Padding(0, 2, 12, 0) };
            actPanel.Controls.Add(_progress, 0, 1);

            var actBtns = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = BgMain };
            _btnOpenOut = MakeSecondaryButton("Abrir pasta", 110);
            _btnOpenOut.Height = 36;
            _btnOpenOut.Enabled = false;
            _btnOpenOut.Click += (s, e) => OpenLastOutputDir();

            _btnConvert = new Button
            {
                Text = "Converter para Kindle",
                Width = 190,
                Height = 36,
                FlatStyle = FlatStyle.Flat,
                BackColor = Accent,
                ForeColor = Color.FromArgb(20, 18, 16),
                Font = new Font("Segoe UI Semibold", 10f),
                Cursor = Cursors.Hand,
                Margin = new Padding(6, 0, 0, 0)
            };
            _btnConvert.FlatAppearance.BorderSize = 0;
            _btnConvert.FlatAppearance.MouseOverBackColor = AccentHover;
            _btnConvert.Click += async (s, e) => await StartConversionAsync();

            actBtns.Controls.Add(_btnOpenOut);
            actBtns.Controls.Add(_btnConvert);
            actPanel.Controls.Add(actBtns, 1, 1);
            root.Controls.Add(actPanel, 0, 3);

            // 5. Log Output
            _txtLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(18, 20, 24),
                ForeColor = Color.FromArgb(200, 210, 224),
                Font = new Font("Consolas", 9f),
                BorderStyle = BorderStyle.FixedSingle
            };
            root.Controls.Add(_txtLog, 0, 4);
        }

        private Panel MakeCard()
        {
            return new Panel
            {
                BackColor = BgCard,
                Padding = new Padding(12),
                BorderStyle = BorderStyle.FixedSingle
            };
        }

        private Label MakeLabel(string text)
        {
            return new Label
            {
                Text = text,
                ForeColor = FgMuted,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 6, 4, 6)
            };
        }

        private ComboBox MakeCombo(string[] items, int selectedIdx)
        {
            var cb = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = BgInput,
                ForeColor = FgText,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 3, 10, 3)
            };
            cb.Items.AddRange(items);
            cb.SelectedIndex = selectedIdx;
            return cb;
        }

        private TextBox MakeTextBox(string text)
        {
            return new TextBox
            {
                Dock = DockStyle.Fill,
                Text = text,
                BackColor = BgInput,
                ForeColor = FgText,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 3, 10, 3)
            };
        }

        private CheckBox MakeCheckBox(string text, bool isChecked)
        {
            return new CheckBox
            {
                Text = text,
                Checked = isChecked,
                AutoSize = true,
                ForeColor = FgText,
                Margin = new Padding(0, 0, 18, 0)
            };
        }

        private Button MakeSecondaryButton(string text, int width)
        {
            var b = new Button
            {
                Text = text,
                Width = width,
                Height = 29,
                FlatStyle = FlatStyle.Flat,
                BackColor = BgInput,
                ForeColor = FgText,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 0, 5)
            };
            b.FlatAppearance.BorderColor = BorderCol;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(62, 68, 82);
            return b;
        }

        private void UpdateCoverState()
        {
            bool custom = _cmbCover.SelectedIndex == 2;
            _txtCustomCover.Enabled = custom;
            _btnBrowseCover.Enabled = custom;
            if (custom && _txtCustomCover.Text.StartsWith("(")) _txtCustomCover.Text = "";
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            foreach (var f in files)
                if (File.Exists(f) && f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    AddFile(f);
        }

        private void AddFile(string path)
        {
            if (!_lstFiles.Items.Contains(path))
                _lstFiles.Items.Add(path);
        }

        private void BrowsePdfs()
        {
            using (var dlg = new OpenFileDialog
            {
                Title = "Selecione os arquivos PDF",
                Filter = "Arquivos PDF (*.pdf)|*.pdf",
                Multiselect = true
            })
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                    foreach (var f in dlg.FileNames) AddFile(f);
            }
        }

        private void RemoveSelectedFiles()
        {
            var sel = _lstFiles.SelectedItems.Cast<object>().ToList();
            foreach (var item in sel) _lstFiles.Items.Remove(item);
        }

        private void BrowseCustomCover()
        {
            using (var dlg = new OpenFileDialog
            {
                Title = "Escolha a imagem de capa",
                Filter = "Imagens (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png"
            })
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                    _txtCustomCover.Text = dlg.FileName;
            }
        }

        private void BrowseOutputFolder()
        {
            using (var dlg = new FolderBrowserDialog { Description = "Escolha a pasta onde salvar os arquivos convertidos" })
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                    _txtOutputDir.Text = dlg.SelectedPath;
            }
        }

        private void AppendLog(string msg)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(AppendLog), msg); return; }
            _txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg + Environment.NewLine);
        }

        private void SetProgress(int pct, string status)
        {
            if (InvokeRequired) { BeginInvoke(new Action<int, string>(SetProgress), pct, status); return; }
            _progress.Value = Math.Max(0, Math.Min(100, pct));
            _lblStatus.Text = status;
        }

        private ConvertOptions BuildOptionsFor(string pdfPath, bool isSingleFile)
        {
            var opt = new ConvertOptions
            {
                InputPdfPath = pdfPath,
                OutputDirectory = _txtOutputDir.Text.Trim(),
                GrayscaleEInk = _chkGrayscale.Checked,
                RemoveBlankPages = _chkBlankPages.Checked,
                AutoCropMargins = _chkAutoCrop.Checked,
                JpegQuality = (int)_numQuality.Value
            };

            if (_cmbFormat.SelectedIndex == 0) opt.Format = OutputFormat.Both;
            else if (_cmbFormat.SelectedIndex == 1) opt.Format = OutputFormat.EpubOnly;
            else opt.Format = OutputFormat.PdfOnly;

            if (_cmbMode.SelectedIndex == 0) opt.Mode = ConversionMode.Auto;
            else if (_cmbMode.SelectedIndex == 1) opt.Mode = ConversionMode.SmartText;
            else opt.Mode = ConversionMode.VisualCrop;

            if (_cmbCover.SelectedIndex == 0) opt.Cover = CoverMode.Auto;
            else if (_cmbCover.SelectedIndex == 1) opt.Cover = CoverMode.Generate;
            else if (_cmbCover.SelectedIndex == 2) { opt.Cover = CoverMode.CustomFile; opt.CustomCoverPath = _txtCustomCover.Text.Trim(); }
            else opt.Cover = CoverMode.None;

            double[] fontSizes = { 9.5, 10.2, 11.5, 12.8 };
            opt.PdfFontSizePt = fontSizes[Math.Max(0, Math.Min(fontSizes.Length - 1, _cmbFontSize.SelectedIndex))];

            if (isSingleFile)
            {
                if (!string.IsNullOrWhiteSpace(_txtTitle.Text)) opt.OverrideTitle = _txtTitle.Text.Trim();
                if (!string.IsNullOrWhiteSpace(_txtAuthor.Text)) opt.OverrideAuthor = _txtAuthor.Text.Trim();
            }

            return opt;
        }

        private async Task StartConversionAsync()
        {
            if (_busy) return;
            if (_lstFiles.Items.Count == 0)
            {
                MessageBox.Show("Adicione pelo menos um arquivo PDF antes de converter.", "PDF to Kindle", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _busy = true;
            _btnConvert.Enabled = false;
            _btnAdd.Enabled = false;
            _btnClear.Enabled = false;
            _txtLog.Clear();

            var files = _lstFiles.Items.Cast<string>().ToList();
            bool single = files.Count == 1;
            int okCount = 0;

            await Task.Run(() =>
            {
                for (int i = 0; i < files.Count; i++)
                {
                    string pdf = files[i];
                    AppendLog(string.Format("=== [{0}/{1}] {2} ===", i + 1, files.Count, Path.GetFileName(pdf)));
                    var opt = BuildOptionsFor(pdf, single);

                    var res = ConversionEngine.Convert(opt,
                        (pct, msg) => SetProgress((int)((i * 100.0 + pct) / files.Count), string.Format("[{0}/{1}] {2}", i + 1, files.Count, msg)),
                        msg => AppendLog(msg));

                    if (res.Success)
                    {
                        okCount++;
                        _lastOutputDir = !string.IsNullOrWhiteSpace(opt.OutputDirectory)
                            ? opt.OutputDirectory
                            : Path.GetDirectoryName(pdf);
                        AppendLog(string.Format("SUCESSO ({0}) — Original: {1:F2} MB", res.ModeUsed, res.OriginalBytes / (1024.0 * 1024.0)));
                    }
                    else
                    {
                        AppendLog("FALHA: " + res.ErrorMessage);
                    }
                }
            });

            _busy = false;
            _btnConvert.Enabled = true;
            _btnAdd.Enabled = true;
            _btnClear.Enabled = true;
            _btnOpenOut.Enabled = !string.IsNullOrEmpty(_lastOutputDir) && Directory.Exists(_lastOutputDir);

            SetProgress(100, string.Format("Finalizado: {0} de {1} arquivo(s) convertido(s) com sucesso.", okCount, files.Count));
        }

        private void OpenLastOutputDir()
        {
            if (!string.IsNullOrEmpty(_lastOutputDir) && Directory.Exists(_lastOutputDir))
                Process.Start("explorer.exe", _lastOutputDir);
        }
    }
}
