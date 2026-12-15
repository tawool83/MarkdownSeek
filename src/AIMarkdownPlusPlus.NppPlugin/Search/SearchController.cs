using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AIMarkdownPlusPlus.Core.Search;
using AIMarkdownPlusPlus.Core.Workspace;
using AIMarkdownPlusPlus.Infrastructure.Hosting;
using AIMarkdownPlusPlus.Infrastructure.Localization;
using AIMarkdownPlusPlus.Infrastructure.Modules;

namespace AIMarkdownPlusPlus.Search
{
    /// <summary>
    /// 검색어 → 단어 검색 → 결과 목록. Design Ref: workspace-search §4, §10
    ///
    /// 검색은 백그라운드에서 하고, 새 검색어가 오면 앞의 것을 취소한다. 결과는 UI 스레드에서 보낸다.
    /// 웹은 상대 경로만 보낸다. 열 때는 WorkspacePath.TryResolve로 폴더 안인지 확인한다.
    /// Query, Open, Invalidate는 UI 스레드에서 부른다.
    /// </summary>
    public sealed class SearchController
    {
        /// <summary>파일 목록은 이 시간 동안 다시 만들지 않는다. 감시가 바뀐 것을 알리면 바로 버린다.</summary>
        private static readonly TimeSpan FileListLifetime = TimeSpan.FromSeconds(30);

        private readonly ModuleContext _context;
        private readonly Func<WorkspacePath> _workspace;
        private readonly TextCache _cache;
        private readonly Action<Action> _background;

        private readonly object _filesLock = new object();
        private List<WorkspaceFile> _files;
        private string _filesRoot;
        private string _filesTypes;
        private DateTime _filesMadeUtc;

        private CancellationTokenSource _queryCancellation;
        private int _latestId;

        /// <param name="workspace">지금의 작업 폴더. 없으면 null.</param>
        /// <param name="background">검색을 돌릴 곳. 기본값은 스레드 풀이다. 테스트는 바로 실행하는 것을 준다.</param>
        public SearchController(ModuleContext context, Func<WorkspacePath> workspace, TextCache cache, Action<Action> background = null)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
            _cache = cache ?? throw new ArgumentNullException(nameof(cache));
            _background = background ?? (action => Task.Run(action));
        }

        /// <summary>
        /// 단어 결과를 만든 뒤에 부른다(뜻 검색이 이어 붙는 곳). 인자: 검색 번호, 검색어, 작업 폴더, 단어 결과, 취소.
        /// 백그라운드 스레드에서 불린다. Design Ref: workspace-search §11
        /// </summary>
        public Action<int, string, WorkspacePath, KeywordResult, CancellationToken> KeywordCompleted { get; set; }

        /// <summary>검색어를 받았다. id가 가장 큰 것만 결과를 보낸다.</summary>
        public void Query(string text, int id)
        {
            CancelQuery();
            _latestId = id;

            WorkspacePath workspace = _workspace();
            KeywordQuery query = KeywordQuery.Parse(text);
            if (workspace == null || !query.IsSearchable)
            {
                PostResults(id, "keyword", new object[0], 0, null);
                return;
            }

            var cancellation = new CancellationTokenSource();
            _queryCancellation = cancellation;
            string types = _context.Settings.Current.SearchFileExtensions;

            _background(() =>
            {
                try
                {
                    Stopwatch clock = Stopwatch.StartNew();
                    List<WorkspaceFile> files = Files(workspace, types, cancellation.Token);
                    KeywordResult result = KeywordSearch.Search(files, query, _cache.Get, cancellation.Token);
                    // 검색어와 경로는 남기지 않는다. Design Ref: workspace-search §12
                    Logger.Info("Keyword search: files=" + files.Count + ", hits=" + result.Total + ", ms=" + clock.ElapsedMilliseconds);

                    object[] items = result.Hits.Select(hit => (object)Item(hit, new[] { "keyword" }, null, null)).ToArray();
                    string note = result.Total > result.Hits.Count
                        ? UiText.T("앞의 {0}개만 보여 줍니다.", "Showing the first {0}.").Replace("{0}", result.Hits.Count.ToString())
                        : null;
                    _context.Ui.Post(() =>
                    {
                        if (id == _latestId && !cancellation.IsCancellationRequested) PostResults(id, "keyword", items, result.Total, note);
                    });

                    Action<int, string, WorkspacePath, KeywordResult, CancellationToken> next = KeywordCompleted;
                    if (next != null) next(id, text, workspace, result, cancellation.Token);
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception ex)
                {
                    Logger.Error("Keyword search failed", ex);
                    _context.Ui.Post(() =>
                    {
                        if (id == _latestId) PostResults(id, "keyword", new object[0], 0, UiText.T("검색하지 못했습니다.", "The search failed."));
                    });
                }
            });
        }

        /// <summary>결과의 파일을 연다. path는 작업 폴더 기준 상대 경로, line은 1부터(0이면 맨 위).</summary>
        public void Open(string path, int line)
        {
            WorkspacePath workspace = _workspace();
            string full;
            if (workspace == null || !workspace.TryResolve(path, out full))
            {
                Logger.Warn("Search: refused to open a path outside the work folder");
                return;
            }

            if (!_context.Host.OpenFile(full, Math.Max(0, line)))
            {
                _context.Dialogs.ShowError(UiText.T("파일을 열지 못했습니다.\r\n", "Could not open the file.\r\n") + full);
            }
        }

        /// <summary>파일 목록을 버린다. 파일이 생기거나 없어지거나 이름이 바뀌었을 때 부른다. 어느 스레드에서 불러도 된다.</summary>
        public void InvalidateFiles()
        {
            lock (_filesLock) _files = null;
        }

        /// <summary>파일 하나의 내용이 바뀌었다. 어느 스레드에서 불러도 된다.</summary>
        public void InvalidateFile(string fullPath)
        {
            _cache.Invalidate(fullPath);
            // 크기와 수정 시각도 목록에 있으므로 목록도 다시 만든다.
            InvalidateFiles();
        }

        /// <summary>작업 폴더가 바뀌었다. 하던 검색을 멈추고 목록과 캐시를 비운다.</summary>
        public void Reset()
        {
            CancelQuery();
            InvalidateFiles();
            _cache.Clear();
        }

        public void Shutdown()
        {
            CancelQuery();
        }

        /// <summary>결과 하나를 웹에 보낼 모양으로. 뜻 결과(heading, excerpt)도 같은 모양을 쓴다.</summary>
        internal static object Item(KeywordHit hit, string[] kinds, string heading, SearchLine excerpt)
        {
            return Item(hit.File, kinds, hit.Lines, heading, excerpt);
        }

        internal static object Item(WorkspaceFile file, string[] kinds, IReadOnlyList<SearchLine> lines, string heading, SearchLine excerpt)
        {
            return new
            {
                path = file.RelativePath,
                folder = file.Folder,
                name = file.Name,
                kinds,
                lines = (lines ?? new SearchLine[0]).Select(Line).ToArray(),
                heading,
                excerpt = excerpt == null ? null : Line(excerpt),
            };
        }

        private static object Line(SearchLine line)
        {
            return new
            {
                line = line.Line,
                text = line.Text,
                marks = line.Marks.Select(mark => new[] { mark.Start, mark.Length }).ToArray(),
            };
        }

        internal void PostResults(int id, string phase, object[] items, int total, string note)
        {
            if (!_context.Web.IsReady) return;
            _context.Web.Post("search.results", new { id, phase, items, total, note });
        }

        /// <summary>지금 검색 번호. 늦게 온 결과를 버릴 때 쓴다(UI 스레드).</summary>
        internal int LatestId => _latestId;

        private List<WorkspaceFile> Files(WorkspacePath workspace, string types, CancellationToken cancellation)
        {
            lock (_filesLock)
            {
                if (_files != null && string.Equals(_filesRoot, workspace.Root, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(_filesTypes, types, StringComparison.Ordinal) &&
                    DateTime.UtcNow - _filesMadeUtc < FileListLifetime)
                {
                    return _files;
                }
            }

            List<WorkspaceFile> files = WorkspaceScanner.ListFiles(workspace.Root, SearchFileTypes.Parse(types), cancellation);
            lock (_filesLock)
            {
                _files = files;
                _filesRoot = workspace.Root;
                _filesTypes = types;
                _filesMadeUtc = DateTime.UtcNow;
            }
            return files;
        }

        private void CancelQuery()
        {
            CancellationTokenSource cancellation = _queryCancellation;
            _queryCancellation = null;
            if (cancellation != null) cancellation.Cancel();
        }
    }
}
