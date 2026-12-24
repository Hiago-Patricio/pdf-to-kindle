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
        private ComboBox _cmbLang, _cmbFormat, _cmbMode, _cmbCover, _cmbFontSize;
        private TextBox _txtCustomCover, _txtOutputDir, _txtTitle, _txtAuthor;
        private Button _btnBrowseCover, _btnBrowseOut, _btnConvert, _btnOpenOut;
        private CheckBox _chkGrayscale, _chkBlankPages, _chkAutoCrop;
        private NumericUpDown _numQuality;
        private ProgressBar _progress;
        private Label _lblSub, _lblLang, _lblQueue, _lblFormat, _lblMode, _lblCover, _lblFont;
        private Label _lblCoverImg, _lblQuality, _lblQualityHint, _lblTitle, _lblAuthor, _lblOut, _lblStatus;
        private ToolTip _toolTip;
        private TextBox _txtLog;

        private string _lastOutputDir;
        private bool _busy;
        private bool _updatingLang;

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
            Size = new Size(880, 730);
            MinimumSize = new Size(800, 660);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = BgMain;
            ForeColor = FgText;
            Font = new Font("Segoe UI", 9.5f);
            AllowDrop = true;
            _toolTip = new ToolTip();

            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;

            BuildUI();
            ApplyLanguage();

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
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 138));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(root);

            // 1. Header with Language Switcher
            var headerPanel = new TableLayoutPanel { Dock = DockStyle.Top, Height = 54, ColumnCount = 2, BackColor = BgMain, Margin = new Padding(0, 0, 0, 8) };
            headerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            headerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var titleBox = new Panel { Dock = DockStyle.Fill };
            var lblTitle = new Label
            {
                Text = "PDF to Kindle",
                Font = new Font("Segoe UI Semibold", 16f),
                ForeColor = FgText,
                AutoSize = true,
                Location = new Point(0, 0)
            };
            _lblSub = new Label
            {
                Font = new Font("Segoe UI", 9f),
                ForeColor = FgMuted,
                AutoSize = true,
                Location = new Point(2, 31)
            };
            titleBox.Controls.Add(lblTitle);
            titleBox.Controls.Add(_lblSub);
            headerPanel.Controls.Add(titleBox, 0, 0);

            var langBox = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, 8, 0, 0), BackColor = BgMain };
            _lblLang = new Label { ForeColor = FgMuted, AutoSize = true, Padding = new Padding(0, 5, 4, 0) };
            _cmbLang = new ComboBox
            {
                Width = 122,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = BgInput,
                ForeColor = FgText,
                FlatStyle = FlatStyle.Flat
            };
            _cmbLang.Items.AddRange(new object[] { "Português", "English" });
            _cmbLang.SelectedIndex = I18n.IsPt ? 0 : 1;
            _cmbLang.SelectedIndexChanged += (s, e) =>
            {
                if (_updatingLang) return;
                I18n.SetLanguage(_cmbLang.SelectedIndex == 0 ? "pt" : "en");
                ApplyLanguage();
            };
            langBox.Controls.Add(_lblLang);
            langBox.Controls.Add(_cmbLang);
            headerPanel.Controls.Add(langBox, 1, 0);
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

            _lblQueue = new Label { ForeColor = FgMuted, Font = new Font("Segoe UI Semibold", 9f), AutoSize = true, Margin = new Padding(0, 0, 0, 6) };
            filesGrid.Controls.Add(_lblQueue, 0, 0);
            filesGrid.SetColumnSpan(_lblQueue, 2);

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
            _btnAdd = MakeSecondaryButton("", 128);
            _btnRemove = MakeSecondaryButton("", 128);
            _btnClear = MakeSecondaryButton("", 128);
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

            var g = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, RowCount = 6, BackColor = BgCard };
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 134));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 134));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            _lblFormat = MakeLabel("");
            _cmbFormat = MakeCombo();
            _lblMode = MakeLabel("");
            _cmbMode = MakeCombo();
            g.Controls.Add(_lblFormat, 0, 0); g.Controls.Add(_cmbFormat, 1, 0);
            g.Controls.Add(_lblMode, 2, 0);   g.Controls.Add(_cmbMode, 3, 0);

            _lblCover = MakeLabel("");
            _cmbCover = MakeCombo();
            _cmbCover.SelectedIndexChanged += (s, e) => UpdateCoverState();
            _lblFont = MakeLabel("");
            _cmbFontSize = MakeCombo();
            g.Controls.Add(_lblCover, 0, 1); g.Controls.Add(_cmbCover, 1, 1);
            g.Controls.Add(_lblFont, 2, 1);  g.Controls.Add(_cmbFontSize, 3, 1);

            _lblCoverImg = MakeLabel("");
            var covRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Height = 28, Margin = new Padding(0, 3, 8, 3), BackColor = BgCard };
            covRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            covRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36));
            _txtCustomCover = MakeTextBox("");
            _txtCustomCover.Enabled = false;
            _btnBrowseCover = MakeSecondaryButton("...", 32);
            _btnBrowseCover.Height = 25;
            _btnBrowseCover.Enabled = false;
            _btnBrowseCover.Click += (s, e) => BrowseCustomCover();
            covRow.Controls.Add(_txtCustomCover, 0, 0);
            covRow.Controls.Add(_btnBrowseCover, 1, 0);
            g.Controls.Add(_lblCoverImg, 0, 2); g.Controls.Add(covRow, 1, 2);

            _lblQuality = MakeLabel("");
            var qPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = BgCard, Margin = new Padding(0, 3, 0, 3), AutoSize = true };
            _numQuality = new NumericUpDown
            {
                Minimum = 55, Maximum = 96, Value = 86, Width = 64,
                BackColor = BgInput, ForeColor = FgText, BorderStyle = BorderStyle.FixedSingle
            };
            _lblQualityHint = new Label { ForeColor = FgMuted, AutoSize = true, Padding = new Padding(4, 4, 0, 0), Font = new Font("Segoe UI", 8.5f) };
            qPanel.Controls.Add(_numQuality);
            qPanel.Controls.Add(_lblQualityHint);
            g.Controls.Add(_lblQuality, 2, 2); g.Controls.Add(qPanel, 3, 2);

            _lblTitle = MakeLabel("");
            _txtTitle = MakeTextBox("");
            _lblAuthor = MakeLabel("");
            _txtAuthor = MakeTextBox("");
            g.Controls.Add(_lblTitle, 0, 3);  g.Controls.Add(_txtTitle, 1, 3);
            g.Controls.Add(_lblAuthor, 2, 3); g.Controls.Add(_txtAuthor, 3, 3);

            _lblOut = MakeLabel("");
            var outRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Height = 28, Margin = new Padding(0, 3, 0, 3), BackColor = BgCard };
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
            _txtOutputDir = MakeTextBox("");
            _btnBrowseOut = MakeSecondaryButton("", 90);
            _btnBrowseOut.Height = 25;
            _btnBrowseOut.Click += (s, e) => BrowseOutputFolder();
            outRow.Controls.Add(_txtOutputDir, 0, 0);
            outRow.Controls.Add(_btnBrowseOut, 1, 0);
            g.Controls.Add(_lblOut, 0, 4);
            g.Controls.Add(outRow, 1, 4);
            g.SetColumnSpan(outRow, 3);

            var chkFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = BgCard, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
            _chkGrayscale = MakeCheckBox("", false);
            _chkBlankPages = MakeCheckBox("", true);
            _chkAutoCrop = MakeCheckBox("", true);
            chkFlow.Controls.AddRange(new Control[] { _chkGrayscale, _chkBlankPages, _chkAutoCrop });
            g.Controls.Add(chkFlow, 0, 5);
            g.SetColumnSpan(chkFlow, 4);

            optCard.Controls.Add(g);
            root.Controls.Add(optCard, 0, 2);

            // 4. Action & Progress Bar
            var actPanel = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 2, BackColor = BgMain, Margin = new Padding(0, 0, 0, 8) };
            actPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _lblStatus = new Label { ForeColor = FgMuted, AutoSize = true, Margin = new Padding(0, 0, 0, 5) };
            actPanel.Controls.Add(_lblStatus, 0, 0);
            actPanel.SetColumnSpan(_lblStatus, 2);

            _progress = new ProgressBar { Dock = DockStyle.Fill, Height = 36, Minimum = 0, Maximum = 100, Style = ProgressBarStyle.Continuous, Margin = new Padding(0, 2, 12, 0) };
            actPanel.Controls.Add(_progress, 0, 1);

            var actBtns = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = BgMain };
            _btnOpenOut = MakeSecondaryButton("", 114);
            _btnOpenOut.Height = 36;
            _btnOpenOut.Enabled = false;
            _btnOpenOut.Click += (s, e) => OpenLastOutputDir();

            _btnConvert = new Button
            {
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

        private void SetComboItems(ComboBox cb, string[] items, int defaultIdx)
        {
            int cur = cb.SelectedIndex >= 0 ? cb.SelectedIndex : defaultIdx;
            cb.Items.Clear();
            cb.Items.AddRange(items);
            cb.SelectedIndex = Math.Max(0, Math.Min(items.Length - 1, cur));
        }

        private void ApplyLanguage()
        {
            _updatingLang = true;
            try
            {
                Text = I18n.T("win_title");
                _lblSub.Text = I18n.T("app_sub");
                _lblLang.Text = I18n.T("lang_label");
                _lblQueue.Text = I18n.T("queue_label");
                _btnAdd.Text = I18n.T("btn_add");
                _btnRemove.Text = I18n.T("btn_remove");
                _btnClear.Text = I18n.T("btn_clear");
                _lblFormat.Text = I18n.T("lbl_format");
                _lblMode.Text = I18n.T("lbl_mode");
                _lblCover.Text = I18n.T("lbl_cover");
                _lblFont.Text = I18n.T("lbl_font");
                _lblCoverImg.Text = I18n.T("lbl_cover_img");
                _lblQuality.Text = I18n.T("lbl_quality");
                _lblQualityHint.Text = I18n.T("lbl_quality_hint");
                _lblTitle.Text = I18n.T("lbl_title");
                _lblAuthor.Text = I18n.T("lbl_author");
                _lblOut.Text = I18n.T("lbl_out");
                _btnBrowseOut.Text = I18n.T("btn_browse");
                _toolTip.SetToolTip(_txtOutputDir, I18n.T("out_tip"));
                _chkGrayscale.Text = I18n.T("chk_bw");
                _chkBlankPages.Text = I18n.T("chk_blank");
                _chkAutoCrop.Text = I18n.T("chk_crop");
                _btnOpenOut.Text = I18n.T("btn_open_out");
                _btnConvert.Text = I18n.T("btn_convert");
                if (!_busy) _lblStatus.Text = I18n.T("status_ready");

                SetComboItems(_cmbFormat, new[] { I18n.T("fmt_both"), I18n.T("fmt_epub"), I18n.T("fmt_pdf") }, 0);
                SetComboItems(_cmbMode, new[] { I18n.T("mode_auto"), I18n.T("mode_text"), I18n.T("mode_visual") }, 0);
                SetComboItems(_cmbCover, new[] { I18n.T("cov_auto"), I18n.T("cov_gen"), I18n.T("cov_custom"), I18n.T("cov_none") }, 0);
                SetComboItems(_cmbFontSize, new[] { I18n.T("font_sm"), I18n.T("font_md"), I18n.T("font_lg"), I18n.T("font_xl") }, 1);

                if (!_txtCustomCover.Enabled)
                    _txtCustomCover.Text = I18n.T("cover_placeholder");
            }
            finally
            {
                _updatingLang = false;
            }
        }

        private Panel MakeCard() { return new Panel { BackColor = BgCard, Padding = new Padding(12), BorderStyle = BorderStyle.FixedSingle }; }
        private Label MakeLabel(string text) { return new Label { Text = text, ForeColor = FgMuted, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 4, 6) }; }
        private ComboBox MakeCombo() { return new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = BgInput, ForeColor = FgText, FlatStyle = FlatStyle.Flat, Margin = new Padding(0, 3, 10, 3) }; }
        private TextBox MakeTextBox(string text) { return new TextBox { Dock = DockStyle.Fill, Text = text, BackColor = BgInput, ForeColor = FgText, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 3, 10, 3) }; }
        private CheckBox MakeCheckBox(string text, bool isChecked) { return new CheckBox { Text = text, Checked = isChecked, AutoSize = true, ForeColor = FgText, Margin = new Padding(0, 0, 18, 0) }; }

        private Button MakeSecondaryButton(string text, int width)
        {
            var b = new Button
            {
                Text = text, Width = width, Height = 29, FlatStyle = FlatStyle.Flat,
                BackColor = BgInput, ForeColor = FgText, Cursor = Cursors.Hand, Margin = new Padding(0, 0, 0, 5)
            };
            b.FlatAppearance.BorderColor = BorderCol;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(62, 68, 82);
            return b;
        }

        private void UpdateCoverState()
        {
            if (_updatingLang) return;
            bool custom = _cmbCover.SelectedIndex == 2;
            _txtCustomCover.Enabled = custom;
            _btnBrowseCover.Enabled = custom;
            if (custom && _txtCustomCover.Text.StartsWith("(")) _txtCustomCover.Text = "";
            if (!custom) _txtCustomCover.Text = I18n.T("cover_placeholder");
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            foreach (var f in files)
                if (File.Exists(f) && f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) AddFile(f);
        }

        private void AddFile(string path) { if (!_lstFiles.Items.Contains(path)) _lstFiles.Items.Add(path); }

        private void BrowsePdfs()
        {
            using (var dlg = new OpenFileDialog { Title = I18n.T("dlg_select_pdfs"), Filter = I18n.T("dlg_pdf_filter"), Multiselect = true })
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                    foreach (var f in dlg.FileNames) AddFile(f);
            }
        }

        private void RemoveSelectedFiles()
        {
            foreach (var item in _lstFiles.SelectedItems.Cast<object>().ToList()) _lstFiles.Items.Remove(item);
        }

        private void BrowseCustomCover()
        {
            using (var dlg = new OpenFileDialog { Title = I18n.T("dlg_select_cover"), Filter = I18n.T("dlg_img_filter") })
            {
                if (dlg.ShowDialog() == DialogResult.OK) _txtCustomCover.Text = dlg.FileName;
            }
        }

        private void BrowseOutputFolder()
        {
            using (var dlg = new FolderBrowserDialog { Description = I18n.T("dlg_select_out") })
            {
                if (dlg.ShowDialog() == DialogResult.OK) _txtOutputDir.Text = dlg.SelectedPath;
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
                JpegQuality = (int)_numQuality.Value,
                UiLanguage = I18n.CurrentLang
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
                MessageBox.Show(I18n.T("msg_no_files"), "PDF to Kindle", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _busy = true;
            _btnConvert.Enabled = false;
            _btnAdd.Enabled = false;
            _btnClear.Enabled = false;
            _cmbLang.Enabled = false;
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
                        AppendLog(I18n.TF("log_success", res.ModeUsed, res.OriginalBytes / (1024.0 * 1024.0)));
                    }
                    else
                    {
                        AppendLog(I18n.TF("log_fail", res.ErrorMessage));
                    }
                }
            });

            _busy = false;
            _btnConvert.Enabled = true;
            _btnAdd.Enabled = true;
            _btnClear.Enabled = true;
            _cmbLang.Enabled = true;
            _btnOpenOut.Enabled = !string.IsNullOrEmpty(_lastOutputDir) && Directory.Exists(_lastOutputDir);

            SetProgress(100, I18n.TF("status_done", okCount, files.Count));
        }

        private void OpenLastOutputDir()
        {
            if (!string.IsNullOrEmpty(_lastOutputDir) && Directory.Exists(_lastOutputDir))
                Process.Start("explorer.exe", _lastOutputDir);
        }
    }
}
