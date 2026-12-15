using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using AIMarkdownPlusPlus.Infrastructure.Abstractions;
using AIMarkdownPlusPlus.Infrastructure.Hosting;
using AIMarkdownPlusPlus.Infrastructure.Localization;

namespace AIMarkdownPlusPlus.Infrastructure.Settings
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

        public SettingsDialog(PluginSettings current)
        {
            if (current == null) throw new ArgumentNullException(nameof(current));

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
        }

        /// <summary>창의 값을 설정에 옮긴다. ISettingsStore.Update 안에서 부른다.</summary>
        public void ApplyTo(PluginSettings settings)
        {
            settings.Theme = (ThemeMode)Math.Max(_theme.SelectedIndex, 0);
            settings.UiLanguage = LanguageCodes[Math.Max(_language.SelectedIndex, 0)];
            settings.SyncScroll = _syncScroll.Checked;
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
        }

        /// <summary>테스트용: 고른 화면 언어("auto", "ko", "en").</summary>
        internal string LanguageValue
        {
            get { return LanguageCodes[Math.Max(_language.SelectedIndex, 0)]; }
            set { _language.SelectedIndex = Math.Max(Array.IndexOf(LanguageCodes, value), 0); }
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
            return NewPage(UiText.T("검색", "Search"), grid);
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
