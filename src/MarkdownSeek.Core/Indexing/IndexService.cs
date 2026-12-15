using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MarkdownSeek.Core.Providers;
using MarkdownSeek.Core.Workspace;

namespace MarkdownSeek.Core.Indexing
{
    /// <summary>색인 작업의 상태. Design Ref: workspace-search §8.1</summary>
    public enum IndexStatus
    {
        /// <summary>의미 검색이 꺼져 있거나 작업 폴더가 없다.</summary>
        Off,

        /// <summary>폴더와 색인 목록을 비교하는 중.</summary>
        Planning,

        Running,

        /// <summary>사용자가 잠시 멈췄다.</summary>
        Paused,

        /// <summary>사용자가 중지했다. 한 데까지 저장돼 있고 [계속]으로 이어 한다.</summary>
        Stopped,

        Done,

        /// <summary>색인의 모델과 설정의 모델이 다르다. 저절로 다시 하지 않는다.</summary>
        ModelChanged,

        /// <summary>임베딩 서버에 닿지 않거나 서버가 거절했다.</summary>
        Error,
    }

    /// <summary>색인 작업에 쓰는 설정. 설정 창의 값을 조립 지점이 옮겨 담는다.</summary>
    public sealed class IndexOptions
    {
        public bool Enabled { get; set; }

        public string BaseUrl { get; set; }

        public string Model { get; set; }

        /// <summary>평문 키. 없으면 null. 로그에 남기지 않는다.</summary>
        public string Key { get; set; }

        public long MaxFileBytes { get; set; } = 1024 * 1024;

        public string Extensions { get; set; }

        internal string Signature => Enabled + "|" + BaseUrl + "|" + Model + "|" + (Key ?? "").GetHashCode() + "|" + MaxFileBytes + "|" + Extensions;
    }

    /// <summary>실패한 파일 하나(상세 화면에 보인다).</summary>
    public sealed class IndexFailure
    {
        public string Path { get; set; }

        public string Reason { get; set; }
    }

    /// <summary>색인 상태의 한 장면. 웹에 그대로 보낸다. Design Ref: workspace-search §9 색인 상태 줄과 상세 화면</summary>
    public sealed class IndexSnapshot
    {
        public string Status { get; set; } = "off";

        public string Folder { get; set; }

        public string Root { get; set; }

        public string Model { get; set; }

        public string Server { get; set; }

        public int Dims { get; set; }

        /// <summary>이번 회차에 색인할 파일 수.</summary>
        public int Total { get; set; }

        public int Done { get; set; }

        public int Failed { get; set; }

        public int Waiting { get; set; }

        public int Skipped { get; set; }

        /// <summary>이번 회차에 만든 조각 수(다시 쓴 조각 포함).</summary>
        public int Chunks { get; set; }

        /// <summary>열쇠가 이미 있어 임베딩하지 않은 조각 수.</summary>
        public int Reused { get; set; }

        public int Embedded { get; set; }

        public string Current { get; set; }

        public int CurrentChunk { get; set; }

        public int CurrentChunks { get; set; }

        public int ElapsedSeconds { get; set; }

        /// <summary>남은 시간(초). 아직 계산할 수 없으면 null.</summary>
        public int? RemainingSeconds { get; set; }

        /// <summary>색인에 들어 있는 문서 수와 조각 수(전체).</summary>
        public int IndexedFiles { get; set; }

        public int IndexedChunks { get; set; }

        public string IndexModel { get; set; }

        public string Error { get; set; }

        public List<IndexFailure> FailedFiles { get; set; } = new List<IndexFailure>();

        public List<string> WaitingFiles { get; set; } = new List<string>();

        /// <summary>작업 폴더를 바꾼 뒤에도 이어 하는 이전 폴더. 없으면 null.</summary>
        public string Previous { get; set; }

        public int PreviousDone { get; set; }

        public int PreviousTotal { get; set; }

        /// <summary>뜻 검색을 할 수 있는가(색인이 있고 모델이 맞다).</summary>
        public bool Searchable { get; set; }
    }

    /// <summary>
    /// 색인 작업. 일꾼 스레드 하나가 한 번에 한 폴더를 색인한다. Design Ref: workspace-search §8
    ///
    /// - 시작할 때, 작업 폴더를 정했을 때, [다시 비교]에서 폴더 전체를 비교하고(IndexPlanner), 바뀐 파일만 색인한다.
    /// - 감시가 알려 준 변경(FilesChanged, Renamed)은 대기열에 넣는다. 이름 변경은 목록의 경로만 바꾼다.
    /// - 색인 목록(manifest)과 벡터는 일꾼만 고친다. 검색은 목록을 잠그고 읽는다.
    /// - 검색어 임베딩이 기다리고 있으면 다음 묶음을 보내기 전에 양보한다.
    /// 공개 메서드는 어느 스레드에서 불러도 된다. Changed는 일꾼 스레드에서 울린다.
    /// </summary>
    public sealed class IndexService : IDisposable
    {
        public const int BatchSize = 2;
        private const int SaveEveryMs = 5000;
        private const int ListLimit = 20;
        private const int RecentSamples = 20;
        private const int QueryCacheSize = 50;

        private sealed class Folder
        {
            public Folder(WorkspacePath workspace)
            {
                Workspace = workspace;
            }

            public readonly WorkspacePath Workspace;
            public string Directory;
            public IndexManifest Manifest;
            public VectorStore Vectors;
            public bool Loaded;
            public bool ModelMismatch;
            public bool NeedsScan = true;
            public bool Stopped;
            public string Error;
            public bool Retried;
            public bool Finished;
            public readonly HashSet<string> Changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public readonly LinkedList<WorkspaceFile> Queue = new LinkedList<WorkspaceFile>();
            public int Total, Done, Failed, Skipped, Chunks, Reused, Embedded;
            public string Current;
            public int CurrentChunk, CurrentChunks;
            public readonly Stopwatch Clock = new Stopwatch();
            public readonly Queue<KeyValuePair<long, long>> Recent = new Queue<KeyValuePair<long, long>>();   // 바이트, ms
            public DateTime LastSaveUtc;
            public bool Dirty;
        }

        private readonly string _indexRoot;
        private readonly Func<IndexOptions, Func<IReadOnlyList<string>, CancellationToken, Task<float[][]>>> _embedderFactory;
        private readonly ConcurrentQueue<Action> _ops = new ConcurrentQueue<Action>();
        private readonly AutoResetEvent _signal = new AutoResetEvent(false);
        private readonly Thread _thread;
        private readonly object _queryLock = new object();
        private readonly LinkedList<KeyValuePair<string, float[]>> _queryCache = new LinkedList<KeyValuePair<string, float[]>>();

        private volatile bool _disposed;
        private volatile bool _paused;
        private int _queriesWaiting;
        private IndexOptions _options;
        private Func<IReadOnlyList<string>, CancellationToken, Task<float[][]>> _embed;
        private Folder _active;
        private Folder _previous;
        private CancellationTokenSource _work = new CancellationTokenSource();
        private volatile IndexSnapshot _current = new IndexSnapshot();

        // 검색이 보는 지금 폴더. 일꾼이 바꾸고 검색 스레드가 읽는다.
        private volatile Folder _searchable;
        private volatile IndexOptions _searchOptions;

        /// <param name="indexRoot">색인을 두는 폴더({설정 폴더}\index). 작업 폴더마다 그 아래에 하위 폴더를 만든다.</param>
        /// <param name="embedderFactory">설정 → 임베딩 함수. 테스트는 가짜를 준다.</param>
        /// <param name="startThread">false면 일꾼 스레드를 만들지 않는다. 테스트가 RunUntilIdle을 직접 부른다.</param>
        public IndexService(
            string indexRoot,
            Func<IndexOptions, Func<IReadOnlyList<string>, CancellationToken, Task<float[][]>>> embedderFactory,
            bool startThread = true)
        {
            _indexRoot = indexRoot ?? throw new ArgumentNullException(nameof(indexRoot));
            _embedderFactory = embedderFactory ?? throw new ArgumentNullException(nameof(embedderFactory));
            if (!startThread) return;

            _thread = new Thread(Loop) { IsBackground = true, Name = "MarkdownSeek index", Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }

        /// <summary>상태가 바뀌었다. 일꾼 스레드에서 울린다. 받는 쪽이 UI 스레드로 넘기고 빈도를 줄인다.</summary>
        public event Action<IndexSnapshot> Changed;

        /// <summary>로그에 남길 한 줄(경로, 검색어, 내용은 넣지 않는다).</summary>
        public Action<string> Log { get; set; }

        /// <summary>서버에 닿지 않을 때 한 번 더 해 보기 전에 기다리는 시간. 테스트는 짧게 준다.</summary>
        public int RetryWaitMs { get; set; } = 30000;

        public IndexSnapshot Current => _current;

        /// <summary>지금 폴더의 색인이 진행 중이거나 멈춰 있는가(폴더를 바꿀 때 물어볼지 정한다).</summary>
        public bool IsBusy
        {
            get
            {
                string status = _current.Status;
                return status == "running" || status == "planning" || status == "paused";
            }
        }

        public void Configure(IndexOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            Post(() => ApplyOptions(options), interrupt: _options == null || _options.Signature != options.Signature);
        }

        /// <summary>작업 폴더가 바뀌었다. continuePrevious면 이전 폴더 색인을 끝까지 한 뒤에 새 폴더를 한다.</summary>
        public void SetWorkspace(WorkspacePath workspace, bool continuePrevious)
        {
            Post(() => ApplyWorkspace(workspace, continuePrevious), interrupt: !continuePrevious);
        }

        /// <summary>상태 줄과 상세 화면의 단추: pause, resume, stop, rescan, rebuild, retry.</summary>
        public void Command(string action)
        {
            switch (action)
            {
                case "pause":
                    _paused = true;
                    Interrupt();
                    Post(() => { });
                    break;
                case "resume":
                    _paused = false;
                    Post(() => { if (_active != null) _active.Stopped = false; });
                    break;
                case "stop":
                    Post(() =>
                    {
                        if (_active != null) _active.Stopped = true;
                        DropPrevious();
                    }, interrupt: true);
                    break;
                case "rescan":
                    Post(() => { if (_active != null) { _active.NeedsScan = true; _active.Stopped = false; } });
                    break;
                case "rebuild":
                    Post(Rebuild, interrupt: true);
                    break;
                case "retry":
                    Post(() =>
                    {
                        if (_active == null) return;
                        _active.Error = null;
                        _active.Retried = false;
                        _active.Stopped = false;
                    });
                    break;
            }
        }

        /// <summary>감시가 알려 준 바뀐 파일(만들기, 고치기, 지우기). 경로는 전체 경로.</summary>
        public void FilesChanged(IEnumerable<string> fullPaths)
        {
            List<string> paths = fullPaths.ToList();
            Post(() =>
            {
                foreach (Folder folder in Folders())
                {
                    foreach (string path in paths)
                    {
                        string relative = RelativeIn(folder, path);
                        if (relative != null) folder.Changed.Add(relative);
                    }
                }
            });
        }

        /// <summary>파일이나 폴더의 이름이 바뀌었다(이동 포함). 임베딩하지 않고 목록의 경로만 바꾼다.</summary>
        public void Renamed(string oldFullPath, string newFullPath)
        {
            Post(() =>
            {
                foreach (Folder folder in Folders()) ApplyRename(folder, oldFullPath, newFullPath);
            });
        }

        /// <summary>감시가 이벤트를 잃었다. 폴더 전체를 다시 비교한다.</summary>
        public void RescanAll()
        {
            Post(() => { foreach (Folder folder in Folders()) folder.NeedsScan = true; });
        }

        /// <summary>
        /// 뜻 검색. 색인이 없거나 모델이 다르면 null(단어 검색만 한다). 검색어 임베딩은 최근 50개를 기억한다.
        /// 서버 오류는 ProviderException으로 올린다.
        /// </summary>
        /// <summary>뜻 결과의 범위(설정). 색인과는 상관없어 바꿔도 다시 만들지 않는다.</summary>
        public SemanticRange Range { get; set; } = SemanticRange.Normal;

        public Task<List<SemanticHit>> SearchAsync(string query, CancellationToken cancellation)
        {
            return SearchAsync(query, null, cancellation);
        }

        /// <summary>
        /// 뜻 검색. 범위 안의 결과(InRange)에 더해, alsoScore의 문서 중 범위 밖인 것의 유사도(InRange=false)도 돌려준다.
        /// </summary>
        public async Task<List<SemanticHit>> SearchAsync(string query, IEnumerable<string> alsoScore, CancellationToken cancellation)
        {
            Folder folder = _searchable;
            IndexOptions options = _searchOptions;
            if (folder == null || options == null || !options.Enabled || folder.Vectors == null || folder.Vectors.Count == 0) return null;

            float[] vector = CachedQuery(options.Model, query);
            if (vector == null)
            {
                Func<IReadOnlyList<string>, CancellationToken, Task<float[][]>> embed = _embed;
                if (embed == null) return null;

                Interlocked.Increment(ref _queriesWaiting);
                try
                {
                    float[][] result = await embed(new[] { EmbeddingClient.QueryPrefix(options.Model) + query }, cancellation).ConfigureAwait(false);
                    vector = result[0];
                }
                finally
                {
                    Interlocked.Decrement(ref _queriesWaiting);
                }
                RememberQuery(options.Model, query, vector);
            }

            lock (folder.Manifest)
            {
                List<SemanticHit> hits = SemanticSearch.Search(folder.Manifest, folder.Vectors, vector, Range);
                if (alsoScore != null)
                {
                    var inRange = new HashSet<string>(hits.Select(hit => hit.Path), StringComparer.OrdinalIgnoreCase);
                    hits.AddRange(SemanticSearch.ScoreDocuments(folder.Manifest, folder.Vectors, vector, alsoScore.Where(path => !inRange.Contains(path))));
                }
                return hits;
            }
        }

        /// <summary>지금 폴더의 색인 목록에서 그 파일의 조각들(발췌를 만들 때 쓴다). 없으면 null.</summary>
        public IndexedFile Lookup(string relativePath)
        {
            Folder folder = _searchable;
            if (folder == null || folder.Manifest == null) return null;
            lock (folder.Manifest)
            {
                IndexedFile file;
                return folder.Manifest.Files.TryGetValue(relativePath, out file) ? file : null;
            }
        }

        /// <summary>대기 중인 일을 모두 이 스레드에서 한다. 테스트용이고, 일꾼 스레드도 이것을 부른다.</summary>
        public void RunUntilIdle()
        {
            while (!_disposed)
            {
                bool hadOps = !_ops.IsEmpty;
                DrainOps();
                bool worked;
                try
                {
                    worked = Step();
                }
                catch (OperationCanceledException)
                {
                    worked = true;   // 멈춤·중지·폴더 바꾸기. 상태를 다시 본다.
                    RenewWork();
                }
                // 할 일이 없는데 상태를 계속 보내지 않는다.
                if (worked || hadOps) Publish();
                if (!worked && _ops.IsEmpty) break;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Interrupt();
            _signal.Set();
            if (_thread != null) _thread.Join(3000);
            foreach (Folder folder in Folders()) Save(folder, force: true);
        }

        // ── 일꾼 ─────────────────────────────────────────────────────────────

        private void Loop()
        {
            while (!_disposed)
            {
                _signal.WaitOne(1000);
                try
                {
                    RunUntilIdle();
                }
                catch (Exception ex)
                {
                    Write("Index worker failed: " + ex.GetType().Name + ": " + ex.Message);
                    if (_active != null) _active.Error = ex.Message;
                    Publish();
                }
            }
        }

        private void Post(Action op, bool interrupt = false)
        {
            _ops.Enqueue(op);
            if (interrupt) Interrupt();
            _signal.Set();
        }

        private void Interrupt()
        {
            CancellationTokenSource work = _work;
            try
            {
                work.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private void RenewWork()
        {
            if (_work.IsCancellationRequested) _work = new CancellationTokenSource();
        }

        private void DrainOps()
        {
            Action op;
            while (_ops.TryDequeue(out op)) op();
            RenewWork();
        }

        private IEnumerable<Folder> Folders()
        {
            if (_previous != null) yield return _previous;
            if (_active != null) yield return _active;
        }

        /// <summary>한 가지 일을 한다. 할 일이 없으면 false.</summary>
        private bool Step()
        {
            IndexOptions options = _options;
            if (options == null || !options.Enabled || _paused) return false;

            if (_previous != null && !HasWork(_previous))
            {
                Save(_previous, force: true);
                Write("Previous folder finished");
                _previous = null;
            }

            Folder folder = _previous ?? _active;
            if (folder == null) return false;

            if (!folder.Loaded)
            {
                Load(folder, options);
                return true;
            }
            if (folder.ModelMismatch || folder.Error != null || folder.Stopped) return false;

            CancellationToken cancellation = _work.Token;
            if (folder.NeedsScan)
            {
                Scan(folder, options, cancellation);
                return true;
            }
            if (folder.Changed.Count > 0)
            {
                ApplyChanges(folder, options);
                return true;
            }
            if (folder.Queue.Count > 0)
            {
                IndexNext(folder, cancellation);
                return true;
            }
            if (!folder.Finished)
            {
                Finish(folder);
                return true;
            }
            return false;
        }

        private static bool HasWork(Folder folder)
        {
            return !folder.Loaded || (!folder.ModelMismatch && folder.Error == null && !folder.Stopped &&
                                      (folder.NeedsScan || folder.Changed.Count > 0 || folder.Queue.Count > 0));
        }

        private void ApplyOptions(IndexOptions options)
        {
            bool modelChanged = _options == null || !string.Equals(_options.Model, options.Model, StringComparison.Ordinal) ||
                                !string.Equals(_options.BaseUrl, options.BaseUrl, StringComparison.Ordinal) ||
                                !string.Equals(_options.Key, options.Key, StringComparison.Ordinal);
            bool scopeChanged = _options == null || _options.MaxFileBytes != options.MaxFileBytes ||
                                !string.Equals(_options.Extensions, options.Extensions, StringComparison.Ordinal);
            _options = options;
            _searchOptions = options;
            _embed = options.Enabled ? _embedderFactory(options) : null;

            foreach (Folder folder in Folders())
            {
                if (modelChanged)
                {
                    // 모델이 바뀌었으면 다시 읽어서 맞는지 본다. 서버 주소나 키가 바뀌었으면 오류를 지운다.
                    folder.Loaded = false;
                    folder.Error = null;
                    folder.Retried = false;
                }
                if (scopeChanged) folder.NeedsScan = true;
            }
        }

        private void ApplyWorkspace(WorkspacePath workspace, bool continuePrevious)
        {
            if (workspace != null && _active != null &&
                string.Equals(_active.Workspace.Root, workspace.Root, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (_previous != null && workspace != null &&
                string.Equals(_previous.Workspace.Root, workspace.Root, StringComparison.OrdinalIgnoreCase))
            {
                // 이어 하던 이전 폴더로 돌아왔다.
                Folder back = _previous;
                _previous = null;
                if (_active != null) Save(_active, force: true);
                _active = back;
                _searchable = back.Loaded && !back.ModelMismatch ? back : null;
                return;
            }

            if (_active != null)
            {
                Save(_active, force: true);
                if (continuePrevious && HasWork(_active))
                {
                    DropPrevious();
                    _previous = _active;
                    Write("Keeps indexing the previous folder");
                }
            }

            _active = workspace == null ? null : new Folder(workspace);
            _searchable = null;
        }

        private void DropPrevious()
        {
            if (_previous == null) return;
            Save(_previous, force: true);
            _previous = null;
        }

        private void Load(Folder folder, IndexOptions options)
        {
            folder.Directory = Path.Combine(_indexRoot, ChunkKey.FolderName(folder.Workspace.Root));
            string manifestPath = Path.Combine(folder.Directory, IndexManifest.FileName);
            string vectorPath = Path.Combine(folder.Directory, VectorStore.FileName);

            IndexManifest manifest = IndexManifest.Load(manifestPath);
            VectorStore vectors;
            try
            {
                vectors = VectorStore.Open(vectorPath);
            }
            catch (InvalidDataException)
            {
                // 벡터 파일이 깨졌다. 처음부터 한다.
                TryDelete(vectorPath);
                vectors = VectorStore.Open(vectorPath);
                manifest = null;
            }

            if (manifest == null || (manifest.Files.Count == 0 && manifest.Failed.Count == 0))
            {
                manifest = new IndexManifest { Root = folder.Workspace.Root, Model = options.Model, Dims = vectors.Dimensions };
            }
            folder.Manifest = manifest;
            folder.Vectors = vectors;
            folder.ModelMismatch = !SameModel(manifest.Model, options.Model);

            if (!folder.ModelMismatch)
            {
                // 목록이 가리키는데 벡터가 없는 파일(벡터 파일을 지웠다)은 다시 색인하도록 뺀다.
                lock (manifest)
                {
                    foreach (string path in manifest.Files.Where(file => file.Value.Chunks.Any(chunk => !vectors.Contains(chunk.Key)))
                                 .Select(file => file.Key).ToList())
                    {
                        manifest.Files.Remove(path);
                    }
                }
            }

            folder.Loaded = true;
            folder.Finished = false;
            if (folder == _active) _searchable = folder.ModelMismatch ? null : folder;
            Write("Index loaded: files=" + manifest.Files.Count + ", vectors=" + vectors.Count + (folder.ModelMismatch ? ", model differs" : ""));
        }

        private static bool SameModel(string indexModel, string settingModel)
        {
            if (string.IsNullOrEmpty(indexModel)) return true;
            return string.Equals(TrimTag(indexModel), TrimTag(settingModel), StringComparison.OrdinalIgnoreCase);
        }

        private static string TrimTag(string model)
        {
            model = (model ?? "").Trim();
            return model.EndsWith(":latest", StringComparison.OrdinalIgnoreCase) ? model.Substring(0, model.Length - 7) : model;
        }

        private void Scan(Folder folder, IndexOptions options, CancellationToken cancellation)
        {
            folder.Clock.Restart();
            Publish(folder, "planning");

            List<WorkspaceFile> files = WorkspaceScanner.ListFiles(folder.Workspace.Root, SearchFileTypes.Parse(options.Extensions), cancellation);
            IndexPlan plan;
            lock (folder.Manifest)
            {
                plan = IndexPlanner.Plan(folder.Manifest, files, IndexBuilder.HashFile, options.MaxFileBytes, cancellation);
                IndexPlanner.ApplyWithoutEmbedding(folder.Manifest, plan);
            }

            folder.Queue.Clear();
            foreach (WorkspaceFile file in plan.ToIndex) folder.Queue.AddLast(file);
            folder.NeedsScan = false;
            folder.Changed.Clear();
            folder.Finished = false;
            folder.Total = plan.ToIndex.Count;
            folder.Done = folder.Failed = folder.Chunks = folder.Reused = folder.Embedded = 0;
            folder.Skipped = plan.Skipped;
            folder.Dirty = true;
            Save(folder, force: true);

            Write("Index plan: files=" + files.Count + ", unchanged=" + plan.Unchanged + ", touched=" + plan.Touched.Count +
                  ", renamed=" + plan.Renamed.Count + ", removed=" + plan.Removed.Count + ", toIndex=" + plan.ToIndex.Count +
                  ", skipped=" + plan.Skipped + ", hashed=" + plan.Hashed);
        }

        private void ApplyChanges(Folder folder, IndexOptions options)
        {
            List<string> changed = folder.Changed.ToList();
            folder.Changed.Clear();
            SearchFileTypes types = SearchFileTypes.Parse(options.Extensions);
            if (folder.Finished)
            {
                // 다 끝난 뒤의 변경은 새 회차로 센다.
                folder.Finished = false;
                folder.Total = folder.Done = folder.Failed = folder.Chunks = folder.Reused = folder.Embedded = folder.Skipped = 0;
                folder.Clock.Restart();
            }

            foreach (string relative in changed)
            {
                string full = Path.Combine(folder.Workspace.Root, relative.Replace('/', '\\'));
                if (Directory.Exists(full))
                {
                    // 폴더가 통째로 들어왔다. 그 안의 파일은 이벤트가 없을 수 있다.
                    folder.NeedsScan = true;
                    continue;
                }

                var info = new FileInfo(full);
                bool usable = info.Exists && types.Includes(info.Name) && !Hidden(relative, info) && info.Length <= options.MaxFileBytes;
                if (!usable)
                {
                    lock (folder.Manifest) folder.Manifest.Remove(relative);
                    RemoveQueued(folder, relative);
                    folder.Dirty = true;
                    continue;
                }

                var file = new WorkspaceFile(relative, full, info.Length, info.LastWriteTimeUtc);
                IndexedFile known;
                lock (folder.Manifest) folder.Manifest.Files.TryGetValue(relative, out known);
                if (known != null && known.Size == file.Size && known.Modified == file.LastWriteUtc.Ticks) continue;

                RemoveQueued(folder, relative);
                folder.Queue.AddLast(file);
                folder.Total++;
            }
        }

        private static bool Hidden(string relative, FileInfo info)
        {
            if ((info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) return true;
            return relative.Split('/').Any(part => part.StartsWith(".", StringComparison.Ordinal));
        }

        private static void RemoveQueued(Folder folder, string relative)
        {
            LinkedListNode<WorkspaceFile> node = folder.Queue.First;
            while (node != null)
            {
                LinkedListNode<WorkspaceFile> next = node.Next;
                if (string.Equals(node.Value.RelativePath, relative, StringComparison.OrdinalIgnoreCase))
                {
                    folder.Queue.Remove(node);
                    folder.Total = Math.Max(0, folder.Total - 1);
                }
                node = next;
            }
        }

        private void ApplyRename(Folder folder, string oldFullPath, string newFullPath)
        {
            string oldRelative = RelativeIn(folder, oldFullPath);
            string newRelative = RelativeIn(folder, newFullPath);
            if (oldRelative == null && newRelative == null) return;
            if (oldRelative == null)
            {
                folder.Changed.Add(newRelative);   // 밖에서 들어왔다
                return;
            }
            if (newRelative == null)
            {
                folder.Changed.Add(oldRelative);   // 밖으로 나갔다 = 지움
                return;
            }
            if (!folder.Loaded)
            {
                folder.Changed.Add(oldRelative);
                folder.Changed.Add(newRelative);
                return;
            }

            int moved;
            lock (folder.Manifest) moved = folder.Manifest.Rename(oldRelative, newRelative);
            folder.Dirty = true;
            RemoveQueued(folder, oldRelative);
            Write("Index rename: moved=" + moved);

            // 목록에 없던 것(색인 전이거나 확장자가 바뀌어 대상이 된 것)과 확장자가 바뀌어 빠진 것은 변경으로 처리한다.
            if (moved == 0 || !Directory.Exists(newFullPath)) folder.Changed.Add(newRelative);
        }

        private string RelativeIn(Folder folder, string fullPath)
        {
            string relative = folder.Workspace.ToRelative(fullPath ?? "");
            if (relative.Length == 0 || string.Equals(relative, fullPath, StringComparison.Ordinal)) return null;
            return IndexManifest.Clean(relative);
        }

        private void IndexNext(Folder folder, CancellationToken cancellation)
        {
            WorkspaceFile file = folder.Queue.First.Value;
            if (!File.Exists(file.FullPath))
            {
                folder.Queue.RemoveFirst();
                folder.Total = Math.Max(0, folder.Total - 1);
                lock (folder.Manifest) folder.Manifest.Remove(file.RelativePath);
                return;
            }

            folder.Current = file.RelativePath;
            folder.CurrentChunk = folder.CurrentChunks = 0;
            Publish();

            var builder = new IndexBuilder(EmbedYielding) { BatchSize = BatchSize };
            builder.ChunkProgress = (done, total) =>
            {
                folder.CurrentChunk = done;
                folder.CurrentChunks = total;
                Publish();
            };

            Stopwatch clock = Stopwatch.StartNew();
            FileIndexResult result;
            try
            {
                result = builder.IndexAsync(folder.Manifest, folder.Vectors, file, cancellation).GetAwaiter().GetResult();
            }
            catch (ProviderException ex) when (ex.Retryable && !folder.Retried)
            {
                // 서버에 닿지 않는다. 30초 뒤 한 번 더. 기다리는 동안에도 멈춤·중지가 들린다.
                folder.Retried = true;
                Write("Index: embedding server unreachable (" + ex.Kind + "), retrying in 30 seconds");
                folder.Error = null;
                Publish();
                if (cancellation.WaitHandle.WaitOne(RetryWaitMs)) throw new OperationCanceledException(cancellation);
                return;
            }
            catch (ProviderException ex)
            {
                folder.Error = Describe(ex);
                Write("Index: stopped by an embedding server error (" + ex.Kind + (ex.StatusCode.HasValue ? ", HTTP " + ex.StatusCode : "") + ")");
                Save(folder, force: true);
                return;
            }
            finally
            {
                folder.Current = null;
            }

            folder.Retried = false;
            folder.Queue.RemoveFirst();
            folder.Dirty = true;
            folder.Chunks += result.Chunks;
            folder.Reused += result.Reused;
            folder.Embedded += result.Embedded;
            if (result.Failure != null) folder.Failed++;
            else folder.Done++;

            if (result.Embedded > 0)
            {
                folder.Recent.Enqueue(new KeyValuePair<long, long>(Math.Max(1, file.Size), clock.ElapsedMilliseconds));
                while (folder.Recent.Count > RecentSamples) folder.Recent.Dequeue();
            }
            Save(folder, force: folder.Queue.Count == 0);
        }

        /// <summary>검색어가 기다리고 있으면 먼저 보내게 한다.</summary>
        private async Task<float[][]> EmbedYielding(IReadOnlyList<string> texts, CancellationToken cancellation)
        {
            while (Volatile.Read(ref _queriesWaiting) > 0) await Task.Delay(100, cancellation).ConfigureAwait(false);
            Func<IReadOnlyList<string>, CancellationToken, Task<float[][]>> embed = _embed;
            if (embed == null) throw new OperationCanceledException();
            return await embed(texts, cancellation).ConfigureAwait(false);
        }

        private void Finish(Folder folder)
        {
            folder.Finished = true;
            folder.Clock.Stop();
            Save(folder, force: true);

            // 쓰지 않는 벡터가 많으면 정리한다.
            HashSet<string> keys;
            lock (folder.Manifest) keys = folder.Manifest.Keys();
            int unused = folder.Vectors.StoredRecords - keys.Count;
            if (unused >= 1000 && unused > folder.Vectors.StoredRecords * 3 / 10)
            {
                int removed = folder.Vectors.Compact(keys);
                Write("Index compacted: removed=" + removed);
            }

            Write("Index done: files=" + folder.Manifest.Files.Count + ", indexed=" + folder.Done + ", failed=" + folder.Failed +
                  ", chunks=" + folder.Chunks + ", reused=" + folder.Reused + ", embedded=" + folder.Embedded +
                  ", seconds=" + (int)folder.Clock.Elapsed.TotalSeconds);
        }

        private void Rebuild()
        {
            Folder folder = _active;
            if (folder == null) return;

            string directory = Path.Combine(_indexRoot, ChunkKey.FolderName(folder.Workspace.Root));
            TryDelete(Path.Combine(directory, IndexManifest.FileName));
            TryDelete(Path.Combine(directory, VectorStore.FileName));
            _active = new Folder(folder.Workspace);
            _searchable = null;
            Write("Index rebuilt from scratch");
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private void Save(Folder folder, bool force)
        {
            if (folder == null || !folder.Loaded || folder.Manifest == null || folder.ModelMismatch) return;
            if (!folder.Dirty && !force) return;
            if (!force && (DateTime.UtcNow - folder.LastSaveUtc).TotalMilliseconds < SaveEveryMs) return;

            try
            {
                lock (folder.Manifest)
                {
                    if (string.IsNullOrEmpty(folder.Manifest.Model) && _options != null) folder.Manifest.Model = _options.Model;
                    folder.Manifest.Save(Path.Combine(folder.Directory, IndexManifest.FileName));
                }
                folder.Dirty = false;
                folder.LastSaveUtc = DateTime.UtcNow;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Write("Index manifest could not be saved: " + ex.GetType().Name);
            }
        }

        private static string Describe(ProviderException error)
        {
            switch (error.Kind)
            {
                case ProviderErrorKind.Network:
                case ProviderErrorKind.Timeout:
                    return CoreText.T("임베딩 서버에 연결할 수 없습니다 (Ollama가 실행 중인지 확인해 주세요).",
                        "Cannot reach the embedding server (check that Ollama is running).");
                case ProviderErrorKind.ModelNotFound:
                    return CoreText.T("임베딩 모델이 서버에 없습니다. 'ollama pull 모델이름'으로 받아 주세요.",
                        "The embedding model is not on the server. Download it with 'ollama pull <model>'.");
                case ProviderErrorKind.Auth:
                    return CoreText.T("임베딩 서버가 키를 받지 않았습니다. 설정에서 API 키를 확인해 주세요.",
                        "The embedding server refused the key. Check the API key in the settings.");
                case ProviderErrorKind.Protocol:
                    return CoreText.T("임베딩 서버의 응답을 읽을 수 없습니다. 임베딩 모델인지 확인해 주세요.",
                        "The embedding server's reply could not be read. Check that the model is an embedding model.");
                default:
                    return CoreText.T("임베딩 서버 오류: ", "Embedding server error: ") + error.Kind +
                           (error.StatusCode.HasValue ? " (HTTP " + error.StatusCode + ")" : "");
            }
        }

        // ── 상태 ─────────────────────────────────────────────────────────────

        private void Publish(Folder working = null, string forcedStatus = null)
        {
            IndexSnapshot snapshot = Build(forcedStatus);
            _current = snapshot;
            Action<IndexSnapshot> handler = Changed;
            if (handler != null) handler(snapshot);
        }

        private IndexSnapshot Build(string forcedStatus)
        {
            IndexOptions options = _options;
            Folder folder = _active;
            var snapshot = new IndexSnapshot();
            if (options != null)
            {
                snapshot.Model = options.Model;
                snapshot.Server = options.BaseUrl;
            }
            if (folder == null || options == null || !options.Enabled)
            {
                snapshot.Status = "off";
                return snapshot;
            }

            snapshot.Folder = folder.Workspace.Name;
            snapshot.Root = folder.Workspace.Root;

            // 이전 폴더를 이어 하는 중이면 지금 폴더는 아직 기다린다.
            Folder working = _previous ?? folder;
            if (_previous != null)
            {
                snapshot.Previous = _previous.Workspace.Name;
                snapshot.PreviousDone = _previous.Done + _previous.Failed;
                snapshot.PreviousTotal = _previous.Total;
            }

            snapshot.Status = forcedStatus ?? StatusOf(folder);
            if (_previous != null && forcedStatus == null && !_paused) snapshot.Status = "running";
            snapshot.Error = folder.Error;
            snapshot.Total = folder.Total;
            snapshot.Done = folder.Done;
            snapshot.Failed = folder.Failed;
            snapshot.Waiting = folder.Queue.Count;
            snapshot.Skipped = folder.Skipped;
            snapshot.Chunks = folder.Chunks;
            snapshot.Reused = folder.Reused;
            snapshot.Embedded = folder.Embedded;
            snapshot.Current = working.Current;
            snapshot.CurrentChunk = working.CurrentChunk;
            snapshot.CurrentChunks = working.CurrentChunks;
            snapshot.ElapsedSeconds = (int)folder.Clock.Elapsed.TotalSeconds;
            snapshot.RemainingSeconds = Remaining(folder);
            snapshot.WaitingFiles = folder.Queue.Take(ListLimit).Select(file => file.RelativePath).ToList();
            snapshot.Searchable = _searchable == folder && folder.Vectors != null && folder.Vectors.Count > 0;

            if (folder.Manifest != null)
            {
                lock (folder.Manifest)
                {
                    snapshot.IndexedFiles = folder.Manifest.Files.Count;
                    snapshot.IndexedChunks = folder.Manifest.ChunkCount;
                    snapshot.IndexModel = folder.Manifest.Model;
                    snapshot.Dims = folder.Manifest.Dims;
                    snapshot.FailedFiles = folder.Manifest.Failed.Take(ListLimit)
                        .Select(item => new IndexFailure { Path = item.Key, Reason = item.Value.Reason }).ToList();
                    snapshot.Failed = Math.Max(snapshot.Failed, folder.Manifest.Failed.Count);
                }
            }
            return snapshot;
        }

        private string StatusOf(Folder folder)
        {
            if (_paused) return "paused";
            if (!folder.Loaded) return "planning";
            if (folder.ModelMismatch) return "modelChanged";
            if (folder.Error != null) return "error";
            if (folder.Stopped) return "stopped";
            if (folder.NeedsScan) return "planning";
            if (folder.Queue.Count > 0 || folder.Changed.Count > 0 || !folder.Finished) return "running";
            return "done";
        }

        private static int? Remaining(Folder folder)
        {
            if (folder.Recent.Count < 3 || folder.Queue.Count == 0) return null;
            long bytes = 0, ms = 0;
            foreach (KeyValuePair<long, long> sample in folder.Recent)
            {
                bytes += sample.Key;
                ms += sample.Value;
            }
            long waiting = folder.Queue.Sum(file => Math.Max(1, file.Size));
            return (int)(waiting * (double)ms / bytes / 1000);
        }

        // ── 검색어 임베딩 기억 ───────────────────────────────────────────────

        private float[] CachedQuery(string model, string query)
        {
            string key = model + "\n" + query;
            lock (_queryLock)
            {
                for (LinkedListNode<KeyValuePair<string, float[]>> node = _queryCache.First; node != null; node = node.Next)
                {
                    if (node.Value.Key != key) continue;
                    _queryCache.Remove(node);
                    _queryCache.AddFirst(node);
                    return node.Value.Value;
                }
            }
            return null;
        }

        private void RememberQuery(string model, string query, float[] vector)
        {
            lock (_queryLock)
            {
                _queryCache.AddFirst(new KeyValuePair<string, float[]>(model + "\n" + query, vector));
                while (_queryCache.Count > QueryCacheSize) _queryCache.RemoveLast();
            }
        }

        private void Write(string line)
        {
            Action<string> log = Log;
            if (log != null) log(line);
        }
    }
}
