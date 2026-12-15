using System;
using MarkdownSeek.Core.Indexing;
using MarkdownSeek.Core.Search;
using MarkdownSeek.Infrastructure.Abstractions;
using MarkdownSeek.Infrastructure.Hosting;
using MarkdownSeek.Infrastructure.Modules;
using MarkdownSeek.Infrastructure.Settings;
using Newtonsoft.Json.Linq;

namespace MarkdownSeek.Search
{
    /// <summary>
    /// 검색 모듈. 검색 패널(search.html)의 주인이다. Design Ref: workspace-search §3, §10
    ///
    /// 작업 폴더의 흐름은 WorkspaceController, 검색은 SearchController가 맡는다. 여기서는 웹 메시지를 잇는다.
    /// </summary>
    public sealed class SearchModule : IFeatureModule
    {
        private ModuleContext _context;
        private string _lastFileSettings;
        private WorkspaceController _workspace;
        private SearchController _search;
        private IndexController _index;
        private readonly Func<IndexService> _createIndex;
        private readonly Func<string, FolderWatcher> _createWatcher;

        /// <param name="createIndex">색인 작업을 만든다. 없으면 뜻 검색 없이 단어 검색만 한다(테스트).</param>
        /// <param name="createWatcher">폴더 감시를 만든다. 기본값은 FolderWatcher다.</param>
        public SearchModule(Func<IndexService> createIndex = null, Func<string, FolderWatcher> createWatcher = null)
        {
            _createIndex = createIndex;
            _createWatcher = createWatcher;
        }

        public string Name => "search";

        /// <summary>색인. createIndex가 없으면 null.</summary>
        internal IndexController Index => _index;

        /// <summary>웹이 상태를 화면에 반영했다. 진단과 smoke test에 쓴다.</summary>
        public event Action<JObject> Rendered;

        public void Initialize(ModuleContext context)
        {
            _context = context;
            _workspace = new WorkspaceController(context);
            _search = new SearchController(context, () => _workspace.Current, new TextCache());
            _workspace.Changed += workspace => _search.Reset();

            if (_createIndex != null)
            {
                _index = new IndexController(context, _createIndex(), _createWatcher);
                _workspace.BeforeChange = _index.BeforeWorkspaceChange;
                _search.Semantic = _index.Service.SearchAsync;
                _search.SemanticReady = () => _index.Service.Current.Searchable;
                _search.SemanticNote = _index.SearchNote;
                _workspace.Changed += _index.OnWorkspaceChanged;
                _index.FilesChanged += paths =>
                {
                    _search.InvalidateFiles();
                    foreach (string path in paths) _search.InvalidateFile(path);
                };
                // 외부 주소를 묻는 창이 뜰 수 있다. Notepad++ 창이 뜬 뒤에 한다.
                context.Ui.Post(() =>
                {
                    _index.ApplySettings(context.Settings.Current);
                    _index.OnWorkspaceChanged(_workspace.Current);
                });
                // 단추: pause, resume, stop, rescan, rebuild, retry, enable. 확인 창이 뜰 수 있어 처리기 밖에서 한다.
                context.Web.On("search.index", payload =>
                {
                    string action = (string)payload["action"] ?? "";
                    context.Ui.Post(() => _index.Command(action));
                });
            }

            // 웹에서 오는 메시지는 경로를 싣지 않는다. 폴더는 호스트의 선택 창으로만 정한다. Design Ref: workspace-chat §7
            // 검색창 옆의 뜻 범위. 미리 정한 값만 받는다. 설정에 저장하면 OnSettingsChanged가 색인에 반영한다.
            // 웹은 이어서 같은 검색어를 다시 보낸다. 메시지 순서대로 처리되므로 새 범위로 찾는다.
            context.Web.On("search.setRange", payload =>
            {
                string range = ((string)payload["range"] ?? "").Trim().ToLowerInvariant();
                if (range != "narrow" && range != "normal" && range != "wide") return;
                if (context.Settings.Current.SemanticRange == range) return;
                context.Settings.Update(settings => settings.SemanticRange = range);
                Logger.Info("Meaning range set from the search panel: " + range);
            });
            context.Web.On("search.rendered", OnRendered);
            // 폴더 선택 창은 모달이다. WebView2의 메시지 처리기 안에서 띄우지 않고 처리기가 끝난 뒤에 띄운다.
            context.Web.On("search.pickWorkspace", payload => context.Ui.Post(() => _workspace.Pick()));
            context.Web.On("search.revealWorkspace", payload => _workspace.Reveal());
            context.Web.On("search.openSettings", payload => context.Ui.Post(() => context.App.OpenSettings()));
            context.Web.On("search.query", payload => _search.Query((string)payload["text"] ?? "", (int?)payload["id"] ?? 0));
            // 파일을 여는 것은 Notepad++의 탭과 초점을 바꾼다. 메시지 처리기가 끝난 뒤에 한다.
            context.Web.On("search.open", payload =>
            {
                string path = (string)payload["path"];
                int line = (int?)payload["line"] ?? 0;
                context.Ui.Post(() => _search.Open(path, line));
            });
        }

        public void Execute(string commandKey)
        {
            // 패널 여닫기는 호스트가 처리한다.
            switch (commandKey)
            {
                case SearchManifest.PickWorkspace:
                    _workspace.Pick();
                    break;
                case SearchManifest.UseCurrentFolder:
                    _workspace.UseCurrentFolder();
                    break;
                default:
                    Logger.Warn("Search: unknown command " + commandKey);
                    break;
            }
        }

        public void OnNotification(NppNotification notification)
        {
            if (notification.Kind == NppNotificationKind.FileSaved || notification.Kind == NppNotificationKind.FileRenamed)
            {
                // 저장한 것은 지금 문서다. 감시보다 먼저 캐시를 비운다.
                DocumentInfo document = _context.Host.GetCurrentDocument();
                if (!document.IsUntitled) _search.InvalidateFile(document.FullPath);
                if (notification.Kind == NppNotificationKind.FileRenamed) _search.InvalidateFiles();
                // 이름을 바꾼 뒤의 새 경로도 저장한 것처럼 알린다. 이전 경로는 감시가 지운다.
                if (_index != null && !document.IsUntitled) _index.OnFileSaved(document.FullPath);
            }
        }

        public void OnPanelVisibilityChanged(bool visible)
        {
            // 패널을 다시 열면 폴더가 아직 있는지 확인하고 수를 새로 센다.
            // 페이지가 아직 준비되지 않았으면 OnWebReady가 한다 (처음 열 때 두 번 세지 않는다).
            if (visible && _context.Web.IsReady) _workspace.Refresh();
        }

        public void OnWebReady()
        {
            // 새로 로드된 페이지는 이전 상태를 모른다.
            _workspace.Refresh();
            if (_index != null) _index.PostState();
            PostRange(_context.Settings.Current);
        }

        /// <summary>검색창 옆 범위 선택의 상태. 뜻 검색을 켰을 때만 보인다.</summary>
        private void PostRange(PluginSettings settings)
        {
            if (!_context.Web.IsReady) return;
            _context.Web.Post("search.range", new
            {
                available = _index != null && settings.SemanticEnabled,
                value = settings.SemanticRange,
                gap = settings.SemanticGap,
                max = settings.SemanticMaxResults,
            });
        }

        public void OnSettingsChanged(PluginSettings settings)
        {
            // 범위만 바뀐 것이면 파일 목록은 그대로 둔다(검색창에서 범위를 바꿀 때 다시 세지 않게).
            if (_lastFileSettings != FileSettingsKey(settings)) _search.InvalidateFiles();
            _lastFileSettings = FileSettingsKey(settings);
            _workspace.OnSettingsChanged(settings);
            if (_index != null) _index.ApplySettings(settings);
            PostRange(settings);
        }

        public void Shutdown()
        {
            if (_search != null) _search.Shutdown();
            if (_index != null) _index.Shutdown();
            if (_workspace != null) _workspace.Shutdown();
        }

        private void OnRendered(JObject payload)
        {
            // 경로도 검색어도 싣지 않는다. 상태와 수만 남긴다.
            Logger.Info("Search rendered: state=" + (string)payload["state"] +
                        ", scanning=" + (string)payload["scanning"] +
                        ", documents=" + (string)payload["documentCount"] +
                        ", phase=" + (string)payload["phase"] +
                        ", results=" + (string)payload["results"] +
                        ", semantic=" + (string)payload["semantic"]);

            Action<JObject> handler = Rendered;
            if (handler != null) handler(payload);
        }

        private static string FileSettingsKey(PluginSettings settings)
        {
            return (settings.SearchFileExtensions ?? "") + "|" + settings.WorkFolder;
        }
    }
}
