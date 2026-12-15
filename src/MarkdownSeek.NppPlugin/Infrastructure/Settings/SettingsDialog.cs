using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MarkdownSeek.Infrastructure.Abstractions;
using MarkdownSeek.Infrastructure.Hosting;
using MarkdownSeek.Infrastructure.Localization;

namespace MarkdownSeek.Infrastructure.Settings
{
    /// <summary>
    /// 설정 창. Design Ref: §5.1 — 디자이너 없이 코드로 만든 모달 WinForms 창이다.
    ///
    /// 쓰는 법: 현재 설정으로 만들고, ShowDialog가 OK를 돌려주면 ApplyTo로 설정에 옮긴다.
    /// 취소하면 아무것도 바뀌지 않는다. 설정 창에 없는 항목(DevToolsEnabled 등)은 건드리지 않는다.
    /// </summary>
    internal sealed class SettingsDialog : Form
    {
        private static string[] ThemeNames => new[]
        {
            UiText.T("Notepad++ 따라가기", "Follow Notepad++"),
            UiText.T("라이트", "Light"),
            UiText.T("다크", "Dark"),
        };

        private static string[] OrientationNames => new[]
        {
            UiText.T("세로", "Portrait"),
            UiText.T("가로", "Landscape"),
        };

        private static string[] MarginNames => new[]
        {
            UiText.T("왼쪽", "Left"),
            UiText.T("위", "Top"),
            UiText.T("오른쪽", "Right"),
            UiText.T("아래", "Bottom"),
        };

        /// <summary>언어 목록의 설정값. 이름(LanguageNames)과 같은 순서다.</summary>
        private static readonly string[] LanguageCodes = { UiText.Auto, UiText.Korean, UiText.EnglishCode };

        /// <summary>언어 이름은 번역하지 않는다. 그 언어를 쓰는 사람이 읽어야 한다.</summary>
        private static string[] LanguageNames => new[]
        {
            UiText.T("자동 (Windows 표시 언어)", "Automatic (Windows display language)"),
            "한국어",
            "English",
        };

        private readonly ComboBox _theme = NewDropDown();
        private readonly ComboBox _language = NewDropDown();
        private readonly CheckBox _syncScroll = NewCheckBox(UiText.T("스크롤 동기화", "Synchronize scrolling"));
        private readonly CheckBox _toolbarIcons = NewCheckBox(UiText.T("도구 모음에 단추 넣기 (미리보기, 검색, 문법 예시)", "Add toolbar buttons (Preview, Search, Syntax examples)"));
        private readonly TextBox _extensions = new TextBox { Width = 260 };
        private readonly CheckBox _includeNewFiles = NewCheckBox(UiText.T("저장 전 새 문서도 미리보기", "Preview new documents before they are saved"));
        private readonly CheckBox _remoteImages = NewCheckBox(UiText.T("원격 이미지 표시", "Show remote images"));
        private readonly TextBox _customCss = new TextBox
        {
            Multiline = true,
            AcceptsReturn = true,
            AcceptsTab = true,
            WordWrap = false,
            ScrollBars = ScrollBars.Both,
            Font = new Font("Consolas", 9F),
            Size = new Size(380, 150),
        };

        private readonly ComboBox _orientation = NewDropDown();
        private readonly ComboBox _pageSize = NewDropDown();
        private readonly NumericUpDown[] _margins = new NumericUpDown[4];
        private readonly CheckBox _openPdf = NewCheckBox(UiText.T("PDF를 내보낸 뒤 열기", "Open the PDF after exporting"));
        private readonly CheckBox _openHtml = NewCheckBox(UiText.T("HTML을 내보낸 뒤 열기", "Open the HTML after exporting"));

        private readonly TextBox _searchExtensions = new TextBox { Width = 260 };

        // 뜻 검색(임베딩). Design Ref: workspace-search §6, §7
        private readonly CheckBox _semantic = NewCheckBox(UiText.T("뜻 검색 사용 (임베딩 색인)", "Use meaning search (embedding index)"));
        private readonly TextBox _embeddingUrl = new TextBox { Width = 260 };
        private readonly ComboBox _embeddingModel = NewEditableList();
        private readonly TextBox _embeddingKey = new TextBox { Width = 200, UseSystemPasswordChar = true };
        private readonly Button _clearKey = new Button { Text = UiText.T("지우기", "Clear"), AutoSize = true };
        private readonly Label _keyStatus = new Label { AutoSize = true, ForeColor = SystemColors.GrayText };
        private static readonly string[] RangeCodes = { "narrow", "normal", "wide", "custom" };
        private static readonly string[] RangeNames =
        {
            UiText.T("좁게 (아주 가까운 문서만, 5개까지)", "Narrow (only very close documents, up to 5)"),
            UiText.T("보통 (10개까지)", "Normal (up to 10)"),
            UiText.T("넓게 (조금 먼 문서까지, 30개까지)", "Wide (somewhat distant documents too, up to 30)"),
            UiText.T("직접 지정", "Custom"),
        };
        private readonly ComboBox _semanticRange = NewDropDown();

        private readonly NumericUpDown _semanticGap = new NumericUpDown
        {
            Minimum = 0.01m,
            Maximum = 0.50m,
            DecimalPlaces = 2,
            Increment = 0.01m,
            Value = 0.08m,
            Width = 60,
        };

        private readonly NumericUpDown _semanticMax = new NumericUpDown { Minimum = 1, Maximum = 100, Value = 10, Width = 60 };

        // 미리 정한 범위를 고르면 숫자를 채우고, 숫자를 고치면 "직접 지정"이 된다. 채우는 동안에는 되돌리지 않는다.
        private bool _fillingRange;

        private readonly NumericUpDown _maxFileKb = new NumericUpDown
        {
            Minimum = PluginSettings.MinIndexMaxFileKb,
            Maximum = PluginSettings.MaxIndexMaxFileKb,
            Increment = 64,
            Width = 90,
        };
        private readonly Button _check = new Button { Text = UiText.T("연결 확인", "Check connection"), AutoSize = true };
        private readonly Label _checkStatus = new Label { AutoSize = true, MaximumSize = new Size(320, 0) };
        private readonly List<Control> _semanticRows = new List<Control>();
        private readonly IEmbeddingProbe _probe;
        private readonly Action<string> _openLink;

        /// <summary>Ollama를 내려받는 곳과 임베딩 모델 목록. 누르면 기본 브라우저로 연다.</summary>
        internal const string OllamaDownloadUrl = "https://ollama.com/download";
        internal const string OllamaEmbeddingModelsUrl = "https://ollama.com/search?c=embedding";

        private readonly TextBox _pullCommand = new TextBox { ReadOnly = true, Width = 200, Font = new Font("Consolas", 9F) };
        private readonly Button _copyPull = new Button { Text = UiText.T("복사", "Copy"), AutoSize = true };
        private readonly Button _openSample = new Button { Text = UiText.T("Markdown 문법 예시 열기", "Open Markdown syntax examples"), AutoSize = true };

        /// <summary>[Markdown 문법 예시 열기]로 닫혔다. 설정을 저장한 뒤 예시를 연다.</summary>
        public bool OpenSampleRequested { get; private set; }
        private CancellationTokenSource _checkCancellation;
        private string _storedKey;
        private bool _keyCleared;

        /// <param name="probe">[연결 확인]. 없으면 단추를 감춘다.</param>
        /// <param name="openLink">안내 링크를 여는 방법. 없으면 기본 브라우저로 연다.</param>
        public SettingsDialog(PluginSettings current, IEmbeddingProbe probe = null, Action<string> openLink = null)
        {
            if (current == null) throw new ArgumentNullException(nameof(current));
            _probe = probe;
            _openLink = openLink ?? (url => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }));

            Text = PluginInfo.Name + UiText.T(" 설정", " Settings");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(10);

            _theme.Items.AddRange(ThemeNames);
            _language.Items.AddRange(LanguageNames);
            _semanticRange.Items.AddRange(RangeNames);
            _orientation.Items.AddRange(OrientationNames);
            foreach (object size in Enum.GetValues(typeof(PdfPageSize))) _pageSize.Items.Add(size.ToString());
            for (int i = 0; i < _margins.Length; i++)
            {
                _margins[i] = new NumericUpDown { Minimum = 0, Maximum = 100, Width = 56 };
            }

            var tabs = new TabControl { Size = new Size(560, 470), Margin = new Padding(0, 0, 0, 8) };
            tabs.TabPages.Add(BuildGeneralPage());
            tabs.TabPages.Add(BuildExportPage());
            tabs.TabPages.Add(BuildSearchPage());

            var ok = new Button { Text = UiText.T("확인", "OK"), DialogResult = DialogResult.OK, Size = new Size(84, 26) };
            var cancel = new Button { Text = UiText.T("취소", "Cancel"), DialogResult = DialogResult.Cancel, Size = new Size(84, 26) };
            var buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
            };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);

            var layout = new TableLayoutPanel
            {
                ColumnCount = 1,
                RowCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
            };
            layout.Controls.Add(tabs, 0, 0);
            layout.Controls.Add(buttons, 0, 1);
            Controls.Add(layout);

            AcceptButton = ok;
            CancelButton = cancel;

            Fill(current);

            _semantic.CheckedChanged += (sender, e) => ShowSemanticRows();
            _clearKey.Click += (sender, e) => ClearEmbeddingKey();
            _embeddingKey.TextChanged += (sender, e) =>
            {
                if (_embeddingKey.Text.Length > 0 && _keyCleared)
                {
                    _keyCleared = false;
                    ShowKeyStatus();
                }
            };
            _check.Click += async (sender, e) => await CheckConnectionAsync();
            _embeddingModel.TextChanged += (sender, e) => ShowPullCommand();
            _semanticRange.SelectedIndexChanged += (sender, e) => FillRangeNumbers();
            _semanticGap.ValueChanged += (sender, e) => RangeNumbersEdited();
            _semanticMax.ValueChanged += (sender, e) => RangeNumbersEdited();
            _copyPull.Click += (sender, e) => CopyPullCommand();
            _openSample.Click += (sender, e) => RequestSample();
            ShowPullCommand();
            _check.Visible = _probe != null;
            FormClosed += (sender, e) => CancelCheck();
            ShowSemanticRows();
        }

        /// <summary>창의 값을 설정에 옮긴다. ISettingsStore.Update 안에서 부른다.</summary>
        public void ApplyTo(PluginSettings settings)
        {
            settings.Theme = (ThemeMode)Math.Max(_theme.SelectedIndex, 0);
            settings.UiLanguage = LanguageCodes[Math.Max(_language.SelectedIndex, 0)];
            settings.SyncScroll = _syncScroll.Checked;
            settings.ToolbarIcons = _toolbarIcons.Checked;
            settings.FileExtensions = _extensions.Text.Trim();
            settings.IncludeNewFiles = _includeNewFiles.Checked;
            settings.AllowRemoteImages = _remoteImages.Checked;
            settings.CustomCss = _customCss.Text.Replace("\r\n", "\n");

            settings.PdfOrientation = (PdfOrientation)Math.Max(_orientation.SelectedIndex, 0);
            settings.PdfPageSize = (PdfPageSize)Enum.Parse(typeof(PdfPageSize), (string)_pageSize.SelectedItem);
            var margins = new int[_margins.Length];
            for (int i = 0; i < margins.Length; i++) margins[i] = (int)_margins[i].Value;
            settings.PdfMarginsMm = margins;
            settings.OpenPdfAfterExport = _openPdf.Checked;
            settings.OpenHtmlAfterExport = _openHtml.Checked;

            settings.SearchFileExtensions = string.IsNullOrWhiteSpace(_searchExtensions.Text)
                ? PluginSettings.DefaultSearchFileExtensions
                : _searchExtensions.Text.Trim();

            settings.SemanticEnabled = _semantic.Checked;
            settings.EmbeddingBaseUrl = string.IsNullOrWhiteSpace(_embeddingUrl.Text)
                ? PluginSettings.DefaultEmbeddingBaseUrl
                : _embeddingUrl.Text.Trim();
            settings.EmbeddingModel = string.IsNullOrWhiteSpace(_embeddingModel.Text)
                ? PluginSettings.DefaultEmbeddingModel
                : _embeddingModel.Text.Trim();
            settings.IndexMaxFileKb = (int)_maxFileKb.Value;
            settings.SemanticRange = RangeCodes[Math.Max(_semanticRange.SelectedIndex, 0)];
            settings.SemanticGap = (double)_semanticGap.Value;
            settings.SemanticMaxResults = (int)_semanticMax.Value;

            if (settings.ProtectedKeys == null) settings.ProtectedKeys = new Dictionary<string, string>();
            string key = _embeddingKey.Text.Trim();
            if (key.Length > 0) settings.ProtectedKeys[PluginSettings.EmbeddingKeyName] = SecretProtector.Protect(key);
            else if (_keyCleared) settings.ProtectedKeys.Remove(PluginSettings.EmbeddingKeyName);
        }

        /// <summary>테스트용: 뜻 검색 칸들.</summary>
        internal bool SemanticChecked
        {
            get { return _semantic.Checked; }
            set { _semantic.Checked = value; }
        }

        internal string EmbeddingUrlText
        {
            get { return _embeddingUrl.Text; }
            set { _embeddingUrl.Text = value; }
        }

        internal string EmbeddingModelText
        {
            get { return _embeddingModel.Text; }
            set { _embeddingModel.Text = value; }
        }

        internal IReadOnlyList<string> EmbeddingModelChoices => _embeddingModel.Items.Cast<string>().ToList();

        internal void TypeEmbeddingKey(string key)
        {
            _embeddingKey.Text = key;
        }

        /// <summary>[지우기]. 저장된 키를 지우기로 한다(확인을 누르면 지운다).</summary>
        internal void ClearEmbeddingKey()
        {
            _keyCleared = true;
            _embeddingKey.Text = "";
            ShowKeyStatus();
        }

        internal string KeyStatus => _keyStatus.Text;

        internal string CheckStatus => _checkStatus.Text;

        internal bool SemanticRowsVisible => _semanticRows.All(control => control.Visible);

        /// <summary>[연결 확인]. 목록을 채우고 결과를 보여 준다. 테스트도 이것을 직접 부른다.</summary>
        internal async Task CheckConnectionAsync()
        {
            if (_probe == null) return;

            CancelCheck();
            var cancellation = new CancellationTokenSource();
            _checkCancellation = cancellation;
            var info = new EmbeddingConnectionInfo
            {
                BaseUrl = _embeddingUrl.Text.Trim(),
                Model = _embeddingModel.Text.Trim(),
                TypedKey = _embeddingKey.Text.Trim(),
                StoredKey = _keyCleared ? null : _storedKey,
            };

            _check.Enabled = false;
            ShowCheck(UiText.T("확인하는 중…", "Checking…"), null);

            EmbeddingConnectionResult result;
            try
            {
                result = await _probe.CheckAsync(info, cancellation.Token);
            }
            catch (Exception ex)
            {
                Logger.Error("Connection check failed unexpectedly", ex);
                result = new EmbeddingConnectionResult
                {
                    Message = UiText.T("확인하지 못했습니다. 자세한 내용은 로그를 확인해 주세요.", "The check did not finish. See the log for details."),
                };
            }

            if (IsDisposed || cancellation.IsCancellationRequested) return;
            _checkCancellation = null;
            cancellation.Dispose();
            _check.Enabled = true;
            ShowCheck(result.Message, result.Ok);

            if (result.Models != null && result.Models.Count > 0)
            {
                string typed = _embeddingModel.Text;
                _embeddingModel.Items.Clear();
                _embeddingModel.Items.AddRange(result.Models.Cast<object>().ToArray());
                _embeddingModel.Text = typed;
            }
        }

        private void ShowCheck(string message, bool? ok)
        {
            _checkStatus.Text = message ?? "";
            _checkStatus.ForeColor = ok == true ? Color.FromArgb(0x1a, 0x7f, 0x37) : ok == false ? Color.FromArgb(0xcf, 0x22, 0x2e) : SystemColors.GrayText;
        }

        private void CancelCheck()
        {
            CancellationTokenSource cancellation = _checkCancellation;
            _checkCancellation = null;
            if (cancellation != null) cancellation.Cancel();
            _check.Enabled = true;
        }

        private const int CustomRange = 3;

        private void FillRangeNumbers()
        {
            if (_semanticRange.SelectedIndex < 0 || _semanticRange.SelectedIndex == CustomRange) return;
            MarkdownSeek.Core.Indexing.SemanticRange preset = MarkdownSeek.Core.Indexing.SemanticRange.FromName(RangeCodes[_semanticRange.SelectedIndex]);
            _fillingRange = true;
            try
            {
                _semanticGap.Value = (decimal)Math.Round(preset.Gap, 2);
                _semanticMax.Value = preset.MaxDocuments;
            }
            finally
            {
                _fillingRange = false;
            }
        }

        private void RangeNumbersEdited()
        {
            if (_fillingRange || _semanticRange.SelectedIndex == CustomRange) return;
            _semanticRange.SelectedIndex = CustomRange;
        }

        private void ShowSemanticRows()
        {
            foreach (Control control in _semanticRows) control.Visible = _semantic.Checked;
        }

        private void ShowKeyStatus()
        {
            bool stored = _storedKey != null && !_keyCleared;
            _keyStatus.Text = stored
                ? UiText.T("저장됨 (바꾸려면 새 키를 입력하세요)", "Stored (type a new key to replace it)")
                : UiText.T("저장된 키 없음 (Ollama는 키 없이 씁니다)", "No key stored (Ollama needs none)");
            _clearKey.Enabled = stored;
        }

        /// <summary>테스트용: 고른 화면 언어("auto", "ko", "en").</summary>
        internal string LanguageValue
        {
            get { return LanguageCodes[Math.Max(_language.SelectedIndex, 0)]; }
            set { _language.SelectedIndex = Math.Max(Array.IndexOf(LanguageCodes, value), 0); }
        }

        /// <summary>받을 모델 이름을 따라가는 "ollama pull" 명령.</summary>
        private void ShowPullCommand()
        {
            string model = _embeddingModel.Text.Trim();
            _pullCommand.Text = "ollama pull " + (model.Length > 0 ? model : PluginSettings.DefaultEmbeddingModel);
        }

        private void CopyPullCommand()
        {
            try
            {
                Clipboard.SetText(_pullCommand.Text);
                _copyPull.Text = UiText.T("복사됨", "Copied");
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                // 다른 프로그램이 클립보드를 잡고 있다. 칸의 글을 직접 골라 복사하면 된다.
                _pullCommand.Focus();
                _pullCommand.SelectAll();
            }
        }

        internal void OpenLink(string url)
        {
            try { _openLink(url); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException)
            {
                _checkStatus.Text = UiText.T("브라우저를 열지 못했습니다: ", "Could not open the browser: ") + url;
            }
        }

        /// <summary>설정은 확인처럼 저장하고 창을 닫는다. 예시는 창이 닫힌 뒤에 열어야 편집기에서 바로 보인다.</summary>
        internal void RequestSample()
        {
            OpenSampleRequested = true;
            DialogResult = DialogResult.OK;
        }

        /// <summary>테스트용: 점수 차이와 최대 문서 수 칸.</summary>
        internal decimal SemanticGapValue
        {
            get { return _semanticGap.Value; }
            set { _semanticGap.Value = value; }
        }

        internal decimal SemanticMaxValue
        {
            get { return _semanticMax.Value; }
            set { _semanticMax.Value = value; }
        }

        /// <summary>테스트용: 뜻 결과 범위("narrow", "normal", "wide", "custom").</summary>
        internal string SemanticRangeValue
        {
            get { return RangeCodes[Math.Max(_semanticRange.SelectedIndex, 0)]; }
            set { _semanticRange.SelectedIndex = Math.Max(Array.IndexOf(RangeCodes, value), 0); }
        }

        /// <summary>테스트용: 모델 받기 명령.</summary>
        internal string PullCommandText => _pullCommand.Text;

        /// <summary>테스트용: 도구 모음 단추 칸.</summary>
        internal bool ToolbarIconsChecked
        {
            get { return _toolbarIcons.Checked; }
            set { _toolbarIcons.Checked = value; }
        }

        /// <summary>테스트용: 검색할 확장자 입력란.</summary>
        internal string SearchExtensionsText
        {
            get { return _searchExtensions.Text; }
            set { _searchExtensions.Text = value; }
        }

        /// <summary>테스트용: 창에 있는 모든 글. 저장된 키가 보이지 않는지 확인한다.</summary>
        internal string VisibleText()
        {
            var text = new System.Text.StringBuilder();
            CollectText(this, text);
            return text.ToString();
        }

        private static void CollectText(Control control, System.Text.StringBuilder text)
        {
            text.Append(control.Text).Append('\n');
            foreach (Control child in control.Controls) CollectText(child, text);
        }

        private void Fill(PluginSettings settings)
        {
            _theme.SelectedIndex = (int)settings.Theme;
            _language.SelectedIndex = Math.Max(Array.IndexOf(LanguageCodes, settings.UiLanguage ?? UiText.Auto), 0);
            _syncScroll.Checked = settings.SyncScroll;
            _toolbarIcons.Checked = settings.ToolbarIcons;
            _extensions.Text = settings.FileExtensions ?? "";
            _includeNewFiles.Checked = settings.IncludeNewFiles;
            _remoteImages.Checked = settings.AllowRemoteImages;
            // 여러 줄 입력란은 CRLF만 줄바꿈으로 보여준다.
            _customCss.Text = (settings.CustomCss ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n");

            _orientation.SelectedIndex = (int)settings.PdfOrientation;
            _pageSize.SelectedItem = settings.PdfPageSize.ToString();
            for (int i = 0; i < _margins.Length; i++)
            {
                int value = settings.PdfMarginsMm != null && settings.PdfMarginsMm.Length == _margins.Length
                    ? settings.PdfMarginsMm[i]
                    : 5;
                _margins[i].Value = Math.Max(_margins[i].Minimum, Math.Min(_margins[i].Maximum, value));
            }
            _openPdf.Checked = settings.OpenPdfAfterExport;
            _openHtml.Checked = settings.OpenHtmlAfterExport;

            _searchExtensions.Text = string.IsNullOrWhiteSpace(settings.SearchFileExtensions)
                ? PluginSettings.DefaultSearchFileExtensions
                : settings.SearchFileExtensions;

            _semantic.Checked = settings.SemanticEnabled;
            _embeddingUrl.Text = settings.EmbeddingBaseUrl ?? PluginSettings.DefaultEmbeddingBaseUrl;
            _embeddingModel.Text = settings.EmbeddingModel ?? PluginSettings.DefaultEmbeddingModel;
            _maxFileKb.Value = Math.Max(_maxFileKb.Minimum, Math.Min(_maxFileKb.Maximum, settings.IndexMaxFileKb));
            int range = Array.IndexOf(RangeCodes, (settings.SemanticRange ?? "").Trim().ToLowerInvariant());
            _fillingRange = true;
            try
            {
                _semanticRange.SelectedIndex = range < 0 ? 1 : range;
                _semanticGap.Value = Math.Max(_semanticGap.Minimum, Math.Min(_semanticGap.Maximum, (decimal)Math.Round(settings.SemanticGap, 2)));
                _semanticMax.Value = Math.Max(_semanticMax.Minimum, Math.Min(_semanticMax.Maximum, settings.SemanticMaxResults));
            }
            finally
            {
                _fillingRange = false;
            }
            FillRangeNumbers();
            string stored;
            _storedKey = settings.ProtectedKeys != null && settings.ProtectedKeys.TryGetValue(PluginSettings.EmbeddingKeyName, out stored) &&
                         !string.IsNullOrEmpty(stored) ? stored : null;
            _keyCleared = false;
            ShowKeyStatus();
        }

        // ── 화면 구성 ────────────────────────────────────────────────────────

        private TabPage BuildGeneralPage()
        {
            TableLayoutPanel grid = NewGrid();
            AddRow(grid, UiText.T("테마", "Theme"), _theme);
            AddRow(grid, UiText.T("언어", "Language"), _language);
            AddRow(grid, null, NewHint(UiText.T(
                "Notepad++를 다시 시작하면 적용됩니다 (메뉴 이름이 시작할 때 정해집니다).",
                "Takes effect after you restart Notepad++ (menu names are set at startup).")));
            AddRow(grid, null, _toolbarIcons);
            AddRow(grid, null, NewHint(UiText.T(
                "Notepad++를 다시 시작하면 적용됩니다.",
                "Takes effect after you restart Notepad++.")));
            AddRow(grid, null, _syncScroll);
            AddRow(grid, UiText.T("미리보기할 확장자", "Extensions to preview"), _extensions);
            AddRow(grid, null, NewHint(UiText.T(
                "쉼표로 구분합니다 (예: md, markdown). 비워 두면 모든 파일을 미리보기합니다.",
                "Separate them with commas (for example: md, markdown). Leave it empty to preview every file.")));
            AddRow(grid, null, _includeNewFiles);
            AddRow(grid, null, _remoteImages);
            AddRow(grid, null, NewHint(UiText.T(
                "켜면 문서의 http, https 이미지를 인터넷에서 받아 옵니다. 꺼 두면 외부로 나가는 요청이 없습니다.",
                "When on, http and https images in the document are fetched from the internet. When off, nothing leaves this PC.")));
            AddRow(grid, UiText.T("사용자 CSS", "Custom CSS"), _customCss);
            AddRow(grid, UiText.T("문법 예시", "Syntax examples"), _openSample);
            AddRow(grid, null, NewHint(UiText.T(
                "설정을 저장하고 창을 닫은 뒤, 예시 문서를 편집기와 미리보기에 엽니다. 메뉴와 도구 모음에서도 열 수 있습니다.",
                "Saves the settings, closes this window, and opens the examples in the editor and the preview. The menu and the toolbar open them too.")));
            return NewPage(UiText.T("일반", "General"), grid);
        }

        private TabPage BuildExportPage()
        {
            var margins = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
            for (int i = 0; i < _margins.Length; i++)
            {
                margins.Controls.Add(new Label
                {
                    Text = MarginNames[i],
                    AutoSize = true,
                    Margin = new Padding(i == 0 ? 0 : 8, 6, 2, 0),
                });
                margins.Controls.Add(_margins[i]);
            }

            TableLayoutPanel grid = NewGrid();
            AddRow(grid, UiText.T("PDF 방향", "PDF orientation"), _orientation);
            AddRow(grid, UiText.T("PDF 용지", "PDF paper size"), _pageSize);
            AddRow(grid, UiText.T("PDF 여백 (mm)", "PDF margins (mm)"), margins);
            AddRow(grid, null, _openPdf);
            AddRow(grid, null, _openHtml);
            return NewPage(UiText.T("내보내기", "Export"), grid);
        }

        private TabPage BuildSearchPage()
        {
            TableLayoutPanel grid = NewGrid();
            AddRow(grid, UiText.T("검색할 확장자", "Extensions to search"), _searchExtensions);
            AddRow(grid, null, NewHint(UiText.T(
                "작업 폴더에서 찾을 파일입니다. 쉼표로 구분합니다.\r\n비우면 기본값(" + PluginSettings.DefaultSearchFileExtensions + ")을 씁니다.",
                "The files to search in the work folder. Separate them with commas.\r\nLeave it empty to use the default (" + PluginSettings.DefaultSearchFileExtensions + ").")));
            AddRow(grid, null, NewHint(UiText.T(
                "작업 폴더는 자주 바뀌므로 여기에 두지 않습니다. 플러그인 메뉴나 검색 패널에서 지정합니다.",
                "The work folder changes often, so it is not set here. Set it from the plugin menu or the search panel.")));

            AddRow(grid, null, _semantic);
            AddRow(grid, null, NewHint(UiText.T(
                "단어가 달라도 뜻이 가까운 문서를 찾습니다. 작업 폴더의 문서를 임베딩 서버(Ollama 등)로 보내 색인합니다.",
                "Finds documents with a similar meaning even when the words differ. Documents in the work folder are sent to an embedding server (such as Ollama) to build an index.")));

            var key = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
            _embeddingKey.Margin = new Padding(0, 1, 6, 0);
            _clearKey.Margin = new Padding(0);
            key.Controls.Add(_embeddingKey);
            key.Controls.Add(_clearKey);

            var check = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0), FlowDirection = FlowDirection.TopDown };
            _checkStatus.Margin = new Padding(0, 6, 0, 0);
            check.Controls.Add(_check);
            check.Controls.Add(_checkStatus);

            AddRow(grid, UiText.T("Ollama 준비", "Setting up Ollama"), BuildOllamaGuide(), _semanticRows);
            AddRow(grid, UiText.T("엔드포인트", "Endpoint"), _embeddingUrl, _semanticRows);
            AddRow(grid, null, NewHint(UiText.T("OpenAI 호환 주소. Ollama는 " + PluginSettings.DefaultEmbeddingBaseUrl,
                                                "An OpenAI-compatible address. For Ollama: " + PluginSettings.DefaultEmbeddingBaseUrl)), _semanticRows);
            AddRow(grid, UiText.T("API 키", "API key"), key, _semanticRows);
            AddRow(grid, null, _keyStatus, _semanticRows);
            AddRow(grid, UiText.T("임베딩 모델", "Embedding model"), _embeddingModel, _semanticRows);
            AddRow(grid, null, check, _semanticRows);
            var numbers = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
            numbers.Controls.Add(new Label { Text = UiText.T("점수 차이", "Score gap"), AutoSize = true, Margin = new Padding(0, 6, 2, 0) });
            numbers.Controls.Add(_semanticGap);
            numbers.Controls.Add(new Label { Text = UiText.T("최대 문서 수", "Max documents"), AutoSize = true, Margin = new Padding(12, 6, 2, 0) });
            numbers.Controls.Add(_semanticMax);

            AddRow(grid, UiText.T("뜻 결과 범위", "Meaning results"), _semanticRange, _semanticRows);
            AddRow(grid, null, numbers, _semanticRows);
            AddRow(grid, null, NewHint(UiText.T(
                "가장 가까운 문서와 점수 차이가 이 값 이내인 문서만 보입니다. 관계없는 문서가 많으면 줄이고, 찾는 문서가 안 나오면 늘립니다. " +
                "숫자를 고치면 \"직접 지정\"이 됩니다. 색인은 다시 만들지 않습니다. 점수는 로그의 Meaning search 줄(top, lowest)에서 볼 수 있습니다.",
                "Only documents whose score is within this gap of the best one are shown. Lower it when unrelated documents show up, " +
                "raise it when the one you want is missing. Editing the numbers switches to Custom. The index is not rebuilt. " +
                "Scores appear in the log's Meaning search lines (top, lowest).")), _semanticRows);
            AddRow(grid, UiText.T("파일 크기 상한 (KB)", "Max file size (KB)"), _maxFileKb, _semanticRows);
            AddRow(grid, null, NewHint(UiText.T(
                "모델을 바꾸면 색인을 처음부터 다시 만들어야 합니다. 색인은 설정 폴더의 index 아래에 저장됩니다.",
                "Changing the model means building the index again from scratch. The index is stored under index in the settings folder.")), _semanticRows);
            return NewPage(UiText.T("검색", "Search"), grid);
        }

        /// <summary>이 PC에서 Ollama를 쓸 때의 순서: 내려받기 → 모델 받기 → [연결 확인].</summary>
        private Control BuildOllamaGuide()
        {
            var guide = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0), FlowDirection = FlowDirection.TopDown, WrapContents = false };

            guide.Controls.Add(NewLink(UiText.T("1. Ollama 내려받아 설치하기", "1. Download and install Ollama"), OllamaDownloadUrl));

            guide.Controls.Add(GuideLine(NewHint(UiText.T(
                "2. 명령 프롬프트(또는 PowerShell)에서 모델을 받습니다:",
                "2. Pull the model in a command prompt (or PowerShell):"))));
            var pull = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 2, 0, 0) };
            _pullCommand.Margin = new Padding(0, 1, 6, 0);
            _copyPull.Margin = new Padding(0);
            pull.Controls.Add(_pullCommand);
            pull.Controls.Add(_copyPull);
            guide.Controls.Add(pull);
            guide.Controls.Add(NewLink(UiText.T("다른 임베딩 모델 보기", "Other embedding models"), OllamaEmbeddingModelsUrl));

            guide.Controls.Add(GuideLine(NewHint(UiText.T(
                "3. 아래 [연결 확인]을 누릅니다. bge-m3는 약 1.2GB이고 한국어와 영어를 모두 잘 다룹니다.",
                "3. Press [Check connection] below. bge-m3 is about 1.2GB and handles Korean and English well."))));
            return guide;
        }

        private static Label GuideLine(Label hint)
        {
            hint.Margin = new Padding(0, 2, 0, 2);
            return hint;
        }

        private LinkLabel NewLink(string text, string url)
        {
            var link = new LinkLabel { Text = text, AutoSize = true, Margin = new Padding(0, 2, 0, 4) };
            link.LinkClicked += (sender, e) => OpenLink(url);
            return link;
        }

        private static TabPage NewPage(string title, Control content)
        {
            // 줄이 많아 넘치면 내려 볼 수 있게 한다.
            var page = new TabPage(title) { Padding = new Padding(10), UseVisualStyleBackColor = true, AutoScroll = true };
            page.Controls.Add(content);
            return page;
        }

        private static TableLayoutPanel NewGrid()
        {
            var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            return grid;
        }

        /// <param name="group">이 줄(이름표와 칸)을 함께 보이고 숨길 묶음. 없으면 늘 보인다.</param>
        private static void AddRow(TableLayoutPanel grid, string label, Control control, List<Control> group = null)
        {
            int row = grid.RowCount++;
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            if (label != null)
            {
                var name = new Label { Text = label, AutoSize = true, Margin = new Padding(0, 7, 10, 0) };
                grid.Controls.Add(name, 0, row);
                if (group != null) group.Add(name);
            }
            control.Margin = new Padding(0, 3, 0, 5);
            grid.Controls.Add(control, 1, row);
            if (group != null) group.Add(control);
        }

        private static ComboBox NewEditableList()
        {
            return new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 260 };
        }

        private static ComboBox NewDropDown()
        {
            return new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
        }

        private static CheckBox NewCheckBox(string text)
        {
            return new CheckBox { Text = text, AutoSize = true };
        }

        private static Label NewHint(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                MaximumSize = new Size(320, 0),
                ForeColor = SystemColors.GrayText,
            };
        }
    }
}
