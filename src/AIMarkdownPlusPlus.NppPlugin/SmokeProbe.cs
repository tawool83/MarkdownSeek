using System;
using System.IO;
using System.Threading.Tasks;
using AIMarkdownPlusPlus.Core.Indexing;
using AIMarkdownPlusPlus.Infrastructure.Abstractions;
using AIMarkdownPlusPlus.Infrastructure.Hosting;
using AIMarkdownPlusPlus.Infrastructure.NppAdapters;
using AIMarkdownPlusPlus.Viewer;
using Kbg.NppPluginNET.PluginInfrastructure;
using Newtonsoft.Json.Linq;

namespace AIMarkdownPlusPlus
{
    /// <summary>
    /// scripts/smoke-test.ps1이 쓰는 자동 확인. 환경 변수 AIMDPP_SMOKE=1일 때만 만들어진다.
    ///
    /// 순서: 첫 렌더링 보고를 받는다 → 에디터를 문서 중간으로 스크롤한다 →
    /// 웹 페이지의 상태(테마, 사용자 CSS, 뷰어의 스크롤 위치)를 읽어 로그에 남긴다 →
    /// 설정 폴더에 smoke-export.html과 smoke-export.pdf를 내보낸다 → 검색 패널을 열어 작업 폴더 상태를 본다 →
    /// (뜻 검색이 켜져 있으면) 색인이 끝나기를 기다려 검색어를 넣고 합친 결과에 뜻 결과가 있는지 본다 → Notepad++를 닫는다.
    /// 결과는 로그의 "SMOKE PASS" 또는 "SMOKE FAIL: 이유" 한 줄이다.
    /// </summary>
    internal sealed class SmokeProbe
    {
        private const int SettleMs = 1500;
        private const int ScrollSettleMs = 700;
        private const int TargetLine = 120;
        private const int SearchTimeoutMs = 15000;
        private const int IndexTimeoutMs = 90000;
        private const int IndexPollMs = 500;

        /// <summary>뜻 검색 확인에 넣는 검색어. tests\samples\sub\smoke.md에 있는 낱말이다.</summary>
        private const string MeaningQuery = "스크롤 동기화 문장";

        private const string QueryScript = @"(function () {
  var query = document.getElementById('query');
  if (!query || query.closest('[hidden]')) return false;
  query.value = '" + MeaningQuery + @"';
  query.dispatchEvent(new Event('input'));
  return true;
})()";

        /// <summary>이 환경 변수가 1이면 확인을 마친 뒤 Notepad++를 닫지 않는다. 화면을 직접 볼 때 쓴다.</summary>
        private const string HoldVariable = "AIMDPP_SMOKE_HOLD";

        /// <summary>검색 패널 확인 뒤에 실행할 명령. "search.useCurrentFolder"처럼 쓴다.</summary>
        private const string CommandVariable = "AIMDPP_SMOKE_COMMAND";

        // 맨 위에 걸친 블록의 줄 번호와 그 다음 블록의 줄 번호를 구한다. 페이지의 모듈 변수에 기대지 않는다.
        private const string Script = @"(function () {
  var scroller = document.getElementById('viewer');
  var content = document.getElementById('content');
  var blocks = content.querySelectorAll('[data-line]');
  var origin = scroller.getBoundingClientRect().top;
  var line = -1, next = -1;
  for (var i = 0; i < blocks.length; i++) {
    var element = blocks[i].closest('.code-block') || blocks[i];
    if (element.getBoundingClientRect().top - origin > 1) break;
    line = Number(blocks[i].dataset.line);
    next = i + 1 < blocks.length ? Number(blocks[i + 1].dataset.line) : -1;
  }
  return {
    theme: document.documentElement.dataset.theme,
    background: getComputedStyle(document.body).backgroundColor,
    letterSpacing: getComputedStyle(content).letterSpacing,
    tabBar: document.getElementById('tab-bar') !== null,
    scrollTop: Math.round(scroller.scrollTop),
    line: line,
    next: next
  };
})()";

        public const string ExportBaseName = "smoke-export";

        private readonly IUiDispatcher _ui;
        private readonly IEditorGateway _editor;
        private readonly IWebPage _page;
        private readonly ViewerModule _viewer;
        private readonly ISettingsStore _settings;
        private readonly string _outputDirectory;
        private readonly Action<string, string> _runCommand;
        private IUiTimer _timer;
        private string _renderProblem;
        private string _viewerProblem;
        private bool _waitingForSearch;
        private bool _waitingForMeaning;
        private readonly IWebPage _searchPage;
        private readonly Func<IndexSnapshot> _indexState;
        private IUiTimer _indexTimer;
        private int _indexWaitedMs;

        /// <param name="searchPage">검색 패널의 페이지. 뜻 검색 확인에서 검색어를 넣는다.</param>
        /// <param name="indexState">색인의 지금 상태. 색인이 없으면 null.</param>
        public SmokeProbe(
            IUiDispatcher ui, IEditorGateway editor, IWebPage page, ViewerModule viewer,
            ISettingsStore settings, string outputDirectory, Action<string, string> runCommand,
            IWebPage searchPage = null, Func<IndexSnapshot> indexState = null)
        {
            _searchPage = searchPage;
            _indexState = indexState;
            _runCommand = runCommand;
            _ui = ui;
            _editor = editor;
            _page = page;
            _viewer = viewer;
            _settings = settings;
            _outputDirectory = outputDirectory;
        }

        /// <summary>웹이 본문을 그렸다. 첫 보고에서만 확인을 시작한다.</summary>
        public void OnViewerRendered(JObject payload)
        {
            if (_timer != null) return;

            int codeBlocks = (int?)payload["codeBlocks"] ?? 0;
            int highlighted = (int?)payload["highlighted"] ?? 0;

            Logger.Info("Viewer rendered: seq=" + (string)payload["seq"] +
                        ", blocks=" + (string)payload["blocks"] +
                        ", codeBlocks=" + codeBlocks +
                        ", highlighted=" + highlighted +
                        ", images=" + (string)payload["images"]);

            if (codeBlocks == 0 || highlighted == 0) _renderProblem = "no highlighted code block";

            // 이미지 로드 실패는 조금 뒤에 따로 보고되므로 잠깐 기다린다.
            _timer = _ui.CreateTimer();
            _timer.Start(SettleMs, ScrollEditor);
        }

        private void ScrollEditor()
        {
            Win32.SendMessage(CurrentScintilla(), (uint)SciMsg.SCI_SETFIRSTVISIBLELINE, new IntPtr(TargetLine), IntPtr.Zero);
            _timer.Start(ScrollSettleMs, Probe);
        }

        private async void Probe()
        {
            try
            {
                // 객체를 돌려주면 그 JSON 문자열이 온다.
                string json = await _page.EvaluateAsync(Script);
                if (json == null)
                {
                    Finish("the web view is not ready");
                    return;
                }
                JObject state = JObject.Parse(json);

                bool sync = _settings.Current.SyncScroll;
                int editorLine = _editor.GetFirstVisibleDocLine();
                int viewerLine = (int)state["line"];
                int nextLine = (int)state["next"];
                int scrollTop = (int)state["scrollTop"];
                bool tabBar = (bool)state["tabBar"];

                Logger.Info("Smoke probe: theme=" + (string)state["theme"] +
                            ", background=" + (string)state["background"] +
                            ", letterSpacing=" + (string)state["letterSpacing"] +
                            ", syncScroll=" + sync +
                            ", editorLine=" + editorLine +
                            ", viewerLine=" + viewerLine +
                            ", nextLine=" + nextLine +
                            ", scrollTop=" + scrollTop +
                            ", tabBar=" + tabBar);

                string tabProblem = tabBar ? "the viewer page still has a tab bar" : null;
                string scrollProblem = ScrollProblem(sync, editorLine, viewerLine, nextLine, scrollTop);
                if (scrollProblem == null) scrollProblem = await ViewerScrollProblemAsync(sync, editorLine);
                string exportProblem = await ExportAsync();

                _viewerProblem = _renderProblem ?? tabProblem ?? scrollProblem ?? exportProblem;
                if (_viewerProblem != null)
                {
                    Finish(_viewerProblem);
                    return;
                }

                // 검색 패널도 열어 본다. Design Ref: workspace-search §13
                _waitingForSearch = true;
                _timer.Start(SearchTimeoutMs, () =>
                {
                    if (!_waitingForSearch) return;
                    _waitingForSearch = false;
                    Finish("the search panel did not render");
                });
                _runCommand("search", "toggle");
            }
            catch (Exception ex)
            {
                Logger.Error("Smoke probe failed", ex);
                Finish("the probe threw an exception");
            }
        }

        /// <summary>
        /// 동기화가 켜져 있으면 뷰어 맨 위에 걸친 블록이 에디터 맨 위의 줄을 담고 있어야 한다.
        /// 꺼져 있으면 뷰어가 움직이지 않아야 한다.
        /// </summary>
        private static string ScrollProblem(bool sync, int editorLine, int viewerLine, int nextLine, int scrollTop)
        {
            if (!sync) return scrollTop == 0 ? null : "the viewer scrolled although scroll sync is off";

            if (editorLine < TargetLine / 2) return "the editor did not scroll";
            if (scrollTop == 0) return "the viewer did not scroll";

            bool contains = viewerLine <= editorLine && (nextLine < 0 || editorLine < nextLine);
            return contains ? null : "the viewer is not at the editor's line";
        }

        /// <summary>
        /// 반대 방향: 뷰어를 맨 위로 스크롤하면 에디터가 따라와야 하고, 그 뒤 뷰어가 다시 밀려나면 안 된다.
        /// 동기화가 꺼져 있으면 에디터가 움직이지 않아야 한다.
        /// </summary>
        private async Task<string> ViewerScrollProblemAsync(bool sync, int editorLineBefore)
        {
            await _page.EvaluateAsync("document.getElementById('viewer').scrollTop = 0");
            await Task.Delay(ScrollSettleMs);

            int editorLine = _editor.GetFirstVisibleDocLine();
            string scrollTop = await _page.EvaluateAsync("Math.round(document.getElementById('viewer').scrollTop)");
            Logger.Info("Smoke probe: viewer scrolled to top, editorLine=" + editorLine + ", scrollTop=" + scrollTop);

            if (!sync) return editorLine == editorLineBefore ? null : "the editor scrolled although scroll sync is off";

            if (editorLine > 2) return "the editor did not follow the viewer";
            return scrollTop == "0" ? null : "the viewer moved again after the editor followed it";
        }

        /// <summary>메뉴 명령과 같은 경로로 HTML과 PDF를 내보낸다. 저장 위치만 묻지 않고 정해 준다.</summary>
        private async Task<string> ExportAsync()
        {
            string html = Path.Combine(_outputDirectory, ExportBaseName + ".html");
            string pdf = Path.Combine(_outputDirectory, ExportBaseName + ".pdf");
            File.Delete(html);
            File.Delete(pdf);

            await _viewer.ExportHtmlAsync(html);
            await _viewer.ExportPdfAsync(pdf);

            long htmlBytes = File.Exists(html) ? new FileInfo(html).Length : 0;
            long pdfBytes = File.Exists(pdf) ? new FileInfo(pdf).Length : 0;
            Logger.Info("Smoke export: html=" + htmlBytes + " bytes, pdf=" + pdfBytes + " bytes");

            if (htmlBytes == 0) return "the HTML export wrote nothing";
            if (pdfBytes == 0) return "the PDF export wrote nothing";
            return null;
        }

        /// <summary>검색 패널이 작업 폴더의 상태를 그렸다.</summary>
        public void OnSearchRendered(JObject payload)
        {
            if (_waitingForMeaning)
            {
                OnMeaningRendered(payload);
                return;
            }
            if (!_waitingForSearch) return;

            // 파일을 세는 중이면 끝난 뒤의 보고를 기다린다.
            if ((bool?)payload["scanning"] == true) return;

            _waitingForSearch = false;
            _timer.Stop();
            Logger.Info("Smoke search: state=" + (string)payload["state"] + ", documents=" + (string)payload["documentCount"]);
            RunExtraCommand();

            if (!_settings.Current.SemanticEnabled || _indexState == null || _searchPage == null)
            {
                Finish(null);
                return;
            }

            // 뜻 검색: 색인이 끝나기를 기다린다. Design Ref: workspace-search §13
            _indexTimer = _ui.CreateTimer();
            _indexWaitedMs = 0;
            _indexTimer.Start(IndexPollMs, PollIndex);
        }

        private void PollIndex()
        {
            IndexSnapshot state = _indexState();
            _indexWaitedMs += IndexPollMs;
            if (state.Status == "done" && state.IndexedFiles > 0)
            {
                Logger.Info("Smoke index: files=" + state.IndexedFiles + ", chunks=" + state.IndexedChunks +
                            ", dims=" + state.Dims + ", embedded=" + state.Embedded + ", seconds=" + state.ElapsedSeconds);
                Search();
                return;
            }
            if (state.Status == "error" || state.Status == "modelChanged" || state.Status == "off")
            {
                Finish("the index stopped: " + state.Status);
                return;
            }
            if (_indexWaitedMs >= IndexTimeoutMs)
            {
                Finish("the index did not finish: " + state.Status + " " + (state.Done + state.Failed) + "/" + state.Total);
                return;
            }
            _indexTimer.Start(IndexPollMs, PollIndex);
        }

        private async void Search()
        {
            try
            {
                _waitingForMeaning = true;
                _timer.Start(SearchTimeoutMs, () =>
                {
                    if (!_waitingForMeaning) return;
                    _waitingForMeaning = false;
                    Finish("no merged search results");
                });
                string typed = await _searchPage.EvaluateAsync(QueryScript);
                if (typed != "true")
                {
                    _waitingForMeaning = false;
                    _timer.Stop();
                    Finish("the search box is not available");
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Smoke search failed", ex);
                Finish("the search probe threw an exception");
            }
        }

        /// <summary>검색 결과가 그려졌다. 합친 결과(merged)를 기다린다.</summary>
        private void OnMeaningRendered(JObject payload)
        {
            if ((string)payload["phase"] != "merged") return;

            _waitingForMeaning = false;
            _timer.Stop();
            int results = (int?)payload["results"] ?? 0;
            int semantic = (int?)payload["semantic"] ?? 0;
            Logger.Info("Smoke meaning search: results=" + results + ", semantic=" + semantic);
            Finish(semantic > 0 ? null : "the merged results have no meaning results");
        }

        /// <summary>
        /// 환경 변수로 받은 명령("모듈.명령")을 한 번 실행한다. 사람이 화면을 보며 확인할 때만 쓴다
        /// (예: search.useCurrentFolder로 폴더 창 연동을 본다). 자동 스모크 테스트는 이 변수를 주지 않는다.
        /// </summary>
        private void RunExtraCommand()
        {
            string command = Environment.GetEnvironmentVariable(CommandVariable);
            int dot = string.IsNullOrEmpty(command) ? -1 : command.IndexOf('.');
            if (dot <= 0) return;

            Logger.Info("Smoke command: " + command);
            _runCommand(command.Substring(0, dot), command.Substring(dot + 1));
        }

        private static void Finish(string problem)
        {
            Logger.Info(problem == null ? "SMOKE PASS" : "SMOKE FAIL: " + problem);
            if (Environment.GetEnvironmentVariable(HoldVariable) == "1") return;
            NppSession.RequestClose();
        }

        private static IntPtr CurrentScintilla()
        {
            int which;
            Win32.SendMessage(NppSession.Handle, (uint)NppMsg.NPPM_GETCURRENTSCINTILLA, 0, out which);
            return which == 0 ? NppSession.Data._scintillaMainHandle : NppSession.Data._scintillaSecondHandle;
        }
    }
}
