using System;
using System.Collections.Generic;
using System.Linq;
using MarkdownSeek.Core.Indexing;
using MarkdownSeek.Core.Workspace;
using MarkdownSeek.Infrastructure.Abstractions;
using MarkdownSeek.Infrastructure.Hosting;
using MarkdownSeek.Infrastructure.Localization;
using MarkdownSeek.Infrastructure.Modules;
using MarkdownSeek.Infrastructure.Settings;

namespace MarkdownSeek.Search
{
    /// <summary>
    /// 색인 작업(IndexService)과 폴더 감시(FolderWatcher)를 플러그인에 잇는다. Design Ref: workspace-search §8, §9
    ///
    /// - 설정 → IndexOptions(키는 여기서만 푼다). 외부 주소면 처음 한 번 묻는다.
    /// - 작업 폴더가 바뀌면 색인과 감시를 그 폴더로 옮긴다. 색인 중이면 바꾸기 전에 묻는다(BeforeWorkspaceChange).
    /// - 상태는 1초에 한 번까지만 search.indexState로 보낸다.
    /// 공개 멤버는 UI 스레드에서 부른다.
    /// </summary>
    public sealed class IndexController
    {
        private const int StateIntervalMs = 1000;

        private readonly ModuleContext _context;
        private readonly IndexService _service;
        private readonly Func<string, FolderWatcher> _createWatcher;
        private readonly IUiTimer _timer;

        private FolderWatcher _watcher;
        private string _watchedRoot;
        private bool _continuePrevious;
        private bool _stateDirty;
        private bool _timerRunning;
        private string _declinedHost;
        private string _lastStatus;

        /// <param name="createWatcher">폴더 → 감시. 테스트는 null을 돌려주는 것을 준다.</param>
        public IndexController(ModuleContext context, IndexService service, Func<string, FolderWatcher> createWatcher = null)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _createWatcher = createWatcher ?? (root => new FolderWatcher(root));
            _timer = context.Ui.CreateTimer();

            _service.Log = line => Logger.Info(line);
            _service.Changed += snapshot => _context.Ui.Post(OnServiceChanged);
        }

        public IndexService Service => _service;

        /// <summary>감시가 파일이 생기거나 지워졌다고 알렸다(UI 스레드). 단어 검색의 파일 목록을 비울 때 쓴다.</summary>
        public event Action<IReadOnlyList<string>> FilesChanged;

        /// <summary>설정을 색인에 반영한다. 시작할 때와 설정이 바뀔 때 부른다.</summary>
        public void ApplySettings(PluginSettings settings)
        {
            var options = new IndexOptions
            {
                Enabled = settings.SemanticEnabled,
                BaseUrl = (settings.EmbeddingBaseUrl ?? "").Trim(),
                Model = (settings.EmbeddingModel ?? "").Trim(),
                Key = StoredKey(settings),
                MaxFileBytes = Math.Max(PluginSettings.MinIndexMaxFileKb, settings.IndexMaxFileKb) * 1024L,
                Extensions = settings.SearchFileExtensions,
            };

            if (options.Enabled && (options.Model.Length == 0 || !EmbeddingClient.IsValidBaseUrl(options.BaseUrl)))
            {
                Logger.Warn("Semantic search is on but the embedding server or model is not set");
                options.Enabled = false;
            }
            if (options.Enabled && !AcceptedExternal(options.BaseUrl, settings))
            {
                options.Enabled = false;
            }

            _service.Range = MarkdownSeek.Core.Indexing.SemanticRange.FromSettings(settings.SemanticRange, settings.SemanticGap, settings.SemanticMaxResults);
            _service.Configure(options);
        }

        /// <summary>
        /// 작업 폴더를 바꾸기 전에 부른다. 색인 중이면 이전 폴더를 어떻게 할지 묻는다. false면 바꾸지 않는다.
        /// Design Ref: workspace-search §8.3
        /// </summary>
        public bool BeforeWorkspaceChange(WorkspacePath next)
        {
            _continuePrevious = false;
            if (!_service.IsBusy) return true;

            IndexSnapshot state = _service.Current;
            string progress = state.Total > 0 ? " (" + (state.Done + state.Failed) + " / " + state.Total + ")" : "";
            int answer = _context.Dialogs.Choose(
                UiText.T("'" + state.Folder + "' 폴더를 색인하는 중입니다" + progress + ".\r\n작업 폴더를 바꾸면 이 색인을 어떻게 할까요?",
                         "The folder '" + state.Folder + "' is being indexed" + progress + ".\r\nWhat should happen to it if you change the work folder?"),
                new[]
                {
                    UiText.T("이전 폴더 색인 계속", "Keep indexing the previous folder"),
                    UiText.T("색인 중지", "Stop indexing"),
                    UiText.T("폴더 바꾸지 않음", "Don't change the folder"),
                });

            switch (answer)
            {
                case 0:
                    _continuePrevious = true;
                    return true;
                case 1:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>작업 폴더가 바뀌었다(설정 창이나 지정). 색인과 감시를 옮긴다.</summary>
        public void OnWorkspaceChanged(WorkspacePath workspace)
        {
            bool continuePrevious = _continuePrevious;
            _continuePrevious = false;
            _service.SetWorkspace(workspace, continuePrevious);
            Watch(workspace);
        }

        /// <summary>검색 패널의 단추. 처음부터 다시는 한 번 더 묻는다.</summary>
        public void Command(string action)
        {
            if (action == "rebuild" && !_context.Dialogs.Confirm(UiText.T(
                    "이 폴더의 색인을 지우고 처음부터 다시 만들까요?\r\n문서가 많으면 오래 걸립니다.",
                    "Delete this folder's index and build it again from scratch?\r\nThis takes a long time if there are many documents.")))
            {
                return;
            }
            if (action == "enable")
            {
                _context.App.OpenSettings();
                return;
            }
            _service.Command(action);
        }

        /// <summary>Notepad++에서 저장한 파일. 감시가 놓칠 수 있는 곳(네트워크 드라이브)을 위해 따로 알린다.</summary>
        public void OnFileSaved(string fullPath)
        {
            if (!string.IsNullOrEmpty(fullPath)) _service.FilesChanged(new[] { fullPath });
        }

        /// <summary>뜻 결과에 붙일 안내. 색인이 덜 됐으면 결과가 덜 나올 수 있다고 알린다. 어느 스레드에서 불러도 된다.</summary>
        public string SearchNote()
        {
            IndexSnapshot state = _service.Current;
            bool partial = state.Status == "running" || state.Status == "planning" || state.Status == "paused" || state.Status == "stopped";
            if (!partial || state.Waiting == 0) return null;
            return UiText.T("색인이 끝나지 않아 뜻 결과가 덜 나올 수 있습니다 (남은 파일 " + state.Waiting + "개).",
                            "Indexing is not finished, so some meaning results may be missing (" + state.Waiting + " files left).");
        }

        /// <summary>지금 상태를 바로 보낸다(패널이 준비됐을 때).</summary>
        public void PostState()
        {
            _stateDirty = false;
            if (!_context.Web.IsReady) return;
            _context.Web.Post("search.indexState", Describe(_service.Current));
        }

        public void Shutdown()
        {
            StopWatching();
            _timer.Dispose();
            _service.Dispose();
        }

        // ── 감시 ─────────────────────────────────────────────────────────────

        private void Watch(WorkspacePath workspace)
        {
            string root = workspace != null && workspace.Exists() ? workspace.Root : null;
            if (string.Equals(root, _watchedRoot, StringComparison.OrdinalIgnoreCase) && (_watcher != null || root == null)) return;

            StopWatching();
            if (root == null) return;

            try
            {
                FolderWatcher watcher = _createWatcher(root);
                if (watcher == null) return;
                watcher.Changed += paths =>
                {
                    _service.FilesChanged(paths);
                    _context.Ui.Post(() => RaiseFilesChanged(paths));
                };
                watcher.Renamed += (oldPath, newPath) =>
                {
                    _service.Renamed(oldPath, newPath);
                    _context.Ui.Post(() => RaiseFilesChanged(new[] { oldPath, newPath }));
                };
                watcher.Overflow += () =>
                {
                    Logger.Warn("Folder watcher lost events; the index will compare the whole folder");
                    _service.RescanAll();
                };
                watcher.Start();
                _watcher = watcher;
                _watchedRoot = root;
            }
            catch (Exception ex)
            {
                // 감시할 수 없는 폴더(일부 네트워크 경로). 시작할 때와 [다시 비교]의 전체 비교로 따라간다.
                Logger.Warn("Folder watcher could not start: " + ex.GetType().Name);
            }
        }

        private void StopWatching()
        {
            FolderWatcher watcher = _watcher;
            _watcher = null;
            _watchedRoot = null;
            if (watcher != null) watcher.Dispose();
        }

        private void RaiseFilesChanged(IReadOnlyList<string> paths)
        {
            Action<IReadOnlyList<string>> handler = FilesChanged;
            if (handler != null) handler(paths);
        }

        // ── 상태 보내기 ──────────────────────────────────────────────────────

        private void OnServiceChanged()
        {
            string status = _service.Current.Status;
            bool statusChanged = status != _lastStatus;
            _lastStatus = status;

            // 상태가 바뀌면 바로, 진행만 바뀌면 1초에 한 번.
            if (statusChanged || !_timerRunning)
            {
                PostState();
                StartTimer();
                return;
            }
            _stateDirty = true;
        }

        private void StartTimer()
        {
            _timerRunning = true;
            _timer.Start(StateIntervalMs, () =>
            {
                _timerRunning = false;
                if (!_stateDirty) return;
                PostState();
                StartTimer();
            });
        }

        internal static object Describe(IndexSnapshot state)
        {
            return new
            {
                status = state.Status,
                folder = state.Folder,
                model = state.Model,
                server = state.Server,
                dims = state.Dims,
                total = state.Total,
                done = state.Done,
                failed = state.Failed,
                waiting = state.Waiting,
                skipped = state.Skipped,
                chunks = state.Chunks,
                reused = state.Reused,
                embedded = state.Embedded,
                current = state.Current,
                currentChunk = state.CurrentChunk,
                currentChunks = state.CurrentChunks,
                elapsed = state.ElapsedSeconds,
                remaining = state.RemainingSeconds,
                indexedFiles = state.IndexedFiles,
                indexedChunks = state.IndexedChunks,
                indexModel = state.IndexModel,
                error = state.Error,
                failedFiles = state.FailedFiles.Select(item => new { path = item.Path, reason = item.Reason }).ToList(),
                waitingFiles = state.WaitingFiles,
                previous = state.Previous,
                previousDone = state.PreviousDone,
                previousTotal = state.PreviousTotal,
                searchable = state.Searchable,
            };
        }

        // ── 설정 ─────────────────────────────────────────────────────────────

        private static string StoredKey(PluginSettings settings)
        {
            string cipher;
            string plain;
            if (settings.ProtectedKeys == null || !settings.ProtectedKeys.TryGetValue(PluginSettings.EmbeddingKeyName, out cipher) ||
                string.IsNullOrEmpty(cipher))
            {
                return null;
            }
            if (SecretProtector.TryUnprotect(cipher, out plain)) return plain;

            Logger.Warn("The stored embedding key could not be decrypted (another Windows user or PC?)");
            return null;
        }

        /// <summary>
        /// 이 PC 밖의 주소면 문서가 밖으로 나간다는 것을 한 번 묻는다. 받은 호스트는 설정에 남긴다. Design Ref: workspace-search §8.1
        /// </summary>
        private bool AcceptedExternal(string baseUrl, PluginSettings settings)
        {
            if (EmbeddingClient.IsLocal(baseUrl)) return true;

            string host = new Uri(baseUrl).Host.ToLowerInvariant();
            if (settings.EmbeddingNoticeAccepted != null &&
                settings.EmbeddingNoticeAccepted.Any(item => string.Equals(item, host, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
            // 이번 실행에서 이미 거절했다. 설정이 바뀔 때마다 다시 묻지 않는다.
            if (string.Equals(_declinedHost, host, StringComparison.OrdinalIgnoreCase)) return false;

            bool accepted = _context.Dialogs.Confirm(UiText.T(
                "작업 폴더의 문서 전체가 " + host + "(으)로 전송됩니다. 계속할까요?\r\n\r\n아니오를 누르면 뜻 검색을 쓰지 않습니다(단어 검색은 그대로 됩니다).",
                "Every document in the work folder will be sent to " + host + ". Continue?\r\n\r\nIf you choose No, meaning search stays off (word search still works)."));
            if (!accepted)
            {
                _declinedHost = host;
                Logger.Info("Sending documents to an external embedding server was declined");
                return false;
            }

            _declinedHost = null;
            _context.Settings.Update(current =>
            {
                if (current.EmbeddingNoticeAccepted == null) current.EmbeddingNoticeAccepted = new List<string>();
                if (!current.EmbeddingNoticeAccepted.Contains(host, StringComparer.OrdinalIgnoreCase)) current.EmbeddingNoticeAccepted.Add(host);
            });
            return true;
        }
    }
}
