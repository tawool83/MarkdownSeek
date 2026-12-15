using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace AIMarkdownPlusPlus.Core.Indexing
{
    /// <summary>
    /// 작업 폴더를 지켜본다. Design Ref: workspace-search §8.2 (사용자 요구 2: 추가·삭제, 지속 감시)
    ///
    /// - 만들기·고치기·지우기는 경로별로 3초 모았다가 Changed로 한 번에 알린다(저장 한 번에 이벤트가 여러 개 온다).
    /// - 이름 바꾸기(파일, 폴더)는 모으지 않고 바로 Renamed로 알린다.
    /// - 버퍼가 넘쳐 이벤트를 잃으면 Overflow로 알린다(폴더 전체를 다시 비교할 때다).
    /// - "."으로 시작하는 폴더 안(.git 등)은 버린다. 문서인지는 받는 쪽이 판단한다(확장자 설정이 바뀔 수 있다).
    /// 알림은 스레드 풀에서 온다.
    /// </summary>
    public sealed class FolderWatcher : IDisposable
    {
        public const int DefaultDelayMs = 3000;

        private readonly string _root;
        private readonly FileSystemWatcher _watcher;
        private readonly Timer _timer;
        private readonly int _delayMs;
        private readonly object _lock = new object();
        private readonly HashSet<string> _pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _disposed;

        public FolderWatcher(string root, int delayMs = DefaultDelayMs)
        {
            _root = (root ?? throw new ArgumentNullException(nameof(root))).TrimEnd('\\', '/');
            _delayMs = delayMs;
            _timer = new Timer(state => Flush(), null, Timeout.Infinite, Timeout.Infinite);
            _watcher = new FileSystemWatcher(_root)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite,
                InternalBufferSize = 64 * 1024,
            };
            _watcher.Created += (sender, e) => Add(e.FullPath);
            _watcher.Changed += (sender, e) =>
            {
                // 폴더의 "고침"은 안의 파일이 바뀌었다는 뜻이고, 그 파일의 이벤트가 따로 온다. 폴더째 다시 비교하지 않는다.
                if (Directory.Exists(e.FullPath)) return;
                Add(e.FullPath);
            };
            _watcher.Deleted += (sender, e) => Add(e.FullPath);
            _watcher.Renamed += OnRenamed;
            _watcher.Error += (sender, e) =>
            {
                Action overflow = Overflow;
                if (overflow != null) overflow();
            };
        }

        /// <summary>모은 변경(전체 경로). 같은 경로는 한 번만.</summary>
        public event Action<IReadOnlyList<string>> Changed;

        /// <summary>(이전 전체 경로, 새 전체 경로).</summary>
        public event Action<string, string> Renamed;

        public event Action Overflow;

        public void Start()
        {
            _watcher.EnableRaisingEvents = true;
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
            }
            _watcher.EnableRaisingEvents = false;
            _watcher.Dispose();
            _timer.Dispose();
        }

        /// <summary>모아 둔 것을 지금 알린다. 테스트와 종료 때 쓴다.</summary>
        public void Flush()
        {
            List<string> paths;
            lock (_lock)
            {
                if (_pending.Count == 0) return;
                paths = _pending.ToList();
                _pending.Clear();
            }
            Action<IReadOnlyList<string>> changed = Changed;
            if (changed != null) changed(paths);
        }

        private void Add(string fullPath)
        {
            if (Ignored(fullPath)) return;
            lock (_lock)
            {
                if (_disposed) return;
                _pending.Add(fullPath);
                _timer.Change(_delayMs, Timeout.Infinite);
            }
        }

        private void OnRenamed(object sender, RenamedEventArgs e)
        {
            bool oldIgnored = Ignored(e.OldFullPath);
            bool newIgnored = Ignored(e.FullPath);
            if (oldIgnored && newIgnored) return;
            if (oldIgnored || newIgnored)
            {
                // 숨은 폴더로 들어가거나 나왔다: 지우기나 만들기로 본다.
                Add(oldIgnored ? e.FullPath : e.OldFullPath);
                return;
            }

            // 앞서 모아 둔 이전 경로의 변경은 새 경로로 옮긴다.
            lock (_lock)
            {
                if (_pending.Remove(e.OldFullPath)) _pending.Add(e.FullPath);
            }
            Action<string, string> renamed = Renamed;
            if (renamed != null) renamed(e.OldFullPath, e.FullPath);
        }

        private bool Ignored(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath) || fullPath.Length <= _root.Length) return true;
            string relative = fullPath.Substring(_root.Length).TrimStart('\\', '/');
            foreach (string part in relative.Split('\\', '/'))
            {
                if (part.StartsWith(".", StringComparison.Ordinal)) return true;
            }
            // 편집기들이 저장할 때 잠깐 만드는 파일.
            string name = Path.GetFileName(relative);
            return name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || name.EndsWith("~", StringComparison.Ordinal);
        }
    }
}
