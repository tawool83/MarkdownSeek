using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MarkdownSeek.Core.Indexing;
using MarkdownSeek.Core.Providers;
using MarkdownSeek.Core.Search;
using MarkdownSeek.Core.Workspace;
using MarkdownSeek.Infrastructure.Hosting;
using MarkdownSeek.Infrastructure.Localization;
using MarkdownSeek.Infrastructure.Modules;

namespace MarkdownSeek.Search
{
    /// <summary>
    /// 검색어 → 단어 검색 → (색인이 있으면) 뜻 검색 → 합친 결과. Design Ref: workspace-search §4, §10, §11
    ///
    /// 단어 결과를 먼저 보내고(phase "keyword"), 뜻 검색이 끝나면 합친 목록을 다시 보낸다(phase "merged").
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
        /// 뜻 검색(검색어 → 가까운 문서). 색인이 없으면 null을 돌려준다. 없으면 단어 검색만 한다.
        /// 백그라운드 스레드에서 불린다. Design Ref: workspace-search §11
        /// </summary>
        public Func<string, IEnumerable<string>, CancellationToken, Task<List<SemanticHit>>> Semantic { get; set; }

        /// <summary>뜻 검색을 할 수 있는가(색인이 있다). 단어 결과에 "뜻 검색 중"을 붙일지 정한다.</summary>
        public Func<bool> SemanticReady { get; set; }

        /// <summary>합친 결과에 붙일 안내(예: 색인 중이라 뜻 결과가 덜 나올 수 있다). 없으면 null.</summary>
        public Func<string> SemanticNote { get; set; }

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
                    Func<string, IEnumerable<string>, CancellationToken, Task<List<SemanticHit>>> semantic = Semantic;
                    Func<bool> ready = SemanticReady;
                    bool pending = semantic != null && (ready == null || ready());
                    _context.Ui.Post(() =>
                    {
                        if (id == _latestId && !cancellation.IsCancellationRequested) PostResults(id, "keyword", items, result.Total, note, pending);
                    });

                    if (pending) SearchByMeaning(id, text, query, files, result, semantic, cancellation.Token);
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

        /// <summary>뜻 검색을 하고 단어 결과와 합쳐 보낸다. 백그라운드 스레드.</summary>
        private void SearchByMeaning(
            int id, string text, KeywordQuery query, List<WorkspaceFile> files, KeywordResult keyword,
            Func<string, IEnumerable<string>, CancellationToken, Task<List<SemanticHit>>> semantic, CancellationToken cancellation)
        {
            Stopwatch clock = Stopwatch.StartNew();
            List<SemanticHit> hits;
            string failure = null;
            try
            {
                // 단어로 맞은 문서도 유사도를 재어 모든 결과에 점수를 붙인다.
                hits = semantic(text.Trim(), keyword.Hits.Select(hit => hit.File.RelativePath).ToList(), cancellation).GetAwaiter().GetResult();
            }
            catch (ProviderException ex)
            {
                Logger.Warn("Meaning search failed: " + ex.Kind + (ex.StatusCode.HasValue ? " (HTTP " + ex.StatusCode + ")" : ""));
                hits = null;
                failure = UiText.T("뜻 검색을 하지 못해 단어 결과만 보여 줍니다.", "Meaning search failed, so only word results are shown.");
            }
            cancellation.ThrowIfCancellationRequested();

            if (hits == null)
            {
                // 색인이 없거나 실패했다. 단어 결과를 그대로 두고 "뜻 검색 중"만 거둔다.
                object[] keywordItems = keyword.Hits.Select(hit => (object)Item(hit, new[] { "keyword" }, null, null)).ToArray();
                _context.Ui.Post(() =>
                {
                    if (id == _latestId && !cancellation.IsCancellationRequested) PostResults(id, "merged", keywordItems, keyword.Total, failure);
                });
                return;
            }

            var byPath = new Dictionary<string, WorkspaceFile>(StringComparer.OrdinalIgnoreCase);
            foreach (WorkspaceFile file in files) byPath[file.RelativePath] = file;
            // 색인에는 있지만 지금은 없는 파일(지웠는데 아직 반영 전)은 뺀다.
            hits = hits.Where(hit => byPath.ContainsKey(hit.Path)).ToList();

            List<SemanticHit> inRange = hits.Where(hit => hit.InRange).ToList();
            List<MergedHit> merged = ResultMerger.OrderBySimilarity(ResultMerger.Merge(keyword.Hits, inRange), hits);
            var items = new List<object>();
            foreach (MergedHit hit in merged)
            {
                cancellation.ThrowIfCancellationRequested();
                var kinds = new List<string>();
                if (hit.Keyword != null) kinds.Add("keyword");
                if (hit.Semantic != null) kinds.Add("semantic");

                WorkspaceFile file = hit.Keyword != null ? hit.Keyword.File : byPath[hit.Path];
                IReadOnlyList<SearchLine> lines = hit.Keyword != null ? hit.Keyword.Lines : null;
                string heading = null;
                SearchLine excerpt = null;
                if (hit.Semantic != null && (lines == null || lines.Count == 0))
                {
                    // 단어가 맞은 줄이 없으면 뜻이 가까운 조각을 보여 준다.
                    heading = string.IsNullOrEmpty(hit.Semantic.Chunk.Heading) ? null : hit.Semantic.Chunk.Heading;
                    excerpt = ResultMerger.Excerpt(_cache.Get(file), hit.Semantic.Chunk, query.Terms);
                }
                items.Add(Item(file, kinds.ToArray(), lines, heading, excerpt, hit.Similarity));
            }

            int total = keyword.Total + merged.Count(hit => hit.Keyword == null);
            Func<string> noteSource = SemanticNote;
            string note = noteSource == null ? null : noteSource();
            if (keyword.Total > keyword.Hits.Count)
            {
                string limited = UiText.T("단어 결과는 앞의 {0}개만 합쳤습니다.", "Only the first {0} word results were merged.").Replace("{0}", keyword.Hits.Count.ToString());
                note = note == null ? limited : note + " " + limited;
            }

            // 검색어와 경로는 남기지 않는다. Design Ref: workspace-search §12
            // 점수는 범위 설정을 맞출 때 본다(글은 남기지 않는다).
            string scores = inRange.Count == 0 ? "" : string.Format(System.Globalization.CultureInfo.InvariantCulture,
                ", top={0:0.000}, lowest={1:0.000}", inRange[0].Score, inRange[inRange.Count - 1].Score);
            Logger.Info("Meaning search: hits=" + inRange.Count + scores + ", scored=" + (hits.Count - inRange.Count) + ", merged=" + merged.Count + ", ms=" + clock.ElapsedMilliseconds);
            object[] array = items.ToArray();
            _context.Ui.Post(() =>
            {
                if (id == _latestId && !cancellation.IsCancellationRequested) PostResults(id, "merged", array, total, note);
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

        /// <param name="similarity">질문과의 뜻 유사도. 뜻 검색을 하지 않았거나 색인에 없으면 null.</param>
        internal static object Item(WorkspaceFile file, string[] kinds, IReadOnlyList<SearchLine> lines, string heading, SearchLine excerpt, float? similarity = null)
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
                similarity = similarity.HasValue ? Math.Round(similarity.Value, 3) : (double?)null,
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

        /// <param name="pending">뜻 검색이 이어진다(웹이 "뜻 검색 중"을 보인다).</param>
        internal void PostResults(int id, string phase, object[] items, int total, string note, bool pending = false)
        {
            if (!_context.Web.IsReady) return;
            _context.Web.Post("search.results", new { id, phase, items, total, note, pending });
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
