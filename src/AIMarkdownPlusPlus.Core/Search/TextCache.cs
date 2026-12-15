using System;
using System.Collections.Generic;
using System.IO;
using AIMarkdownPlusPlus.Core.Workspace;

namespace AIMarkdownPlusPlus.Core.Search
{
    /// <summary>
    /// 파일 내용 캐시. 크기와 수정 시각이 그대로면 다시 읽지 않는다. Design Ref: workspace-search §4
    ///
    /// 상한(글자 수)을 넘으면 가장 오래 쓰지 않은 것부터 버린다. 여러 스레드에서 불러도 된다.
    /// </summary>
    public sealed class TextCache
    {
        /// <summary>기본 상한: 1억 글자(약 200MB).</summary>
        public const long DefaultMaxChars = 100L * 1000 * 1000;

        private sealed class Entry
        {
            public long Size;
            public DateTime LastWriteUtc;
            public string Text;
            public long Used;
        }

        private readonly object _lock = new object();
        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        private readonly long _maxChars;
        private long _chars;
        private long _clock;

        public TextCache(long maxChars = DefaultMaxChars)
        {
            _maxChars = maxChars;
        }

        /// <summary>지금 들고 있는 파일 수.</summary>
        public int Count
        {
            get { lock (_lock) return _entries.Count; }
        }

        /// <summary>파일 내용. 읽을 수 없으면 null.</summary>
        public string Get(WorkspaceFile file)
        {
            if (file == null) throw new ArgumentNullException(nameof(file));
            return Get(file.FullPath, file.Size, file.LastWriteUtc);
        }

        /// <summary>파일 내용. 크기와 시각은 목록을 만들 때의 값이다. 읽을 수 없으면 null.</summary>
        public string Get(string fullPath, long size, DateTime lastWriteUtc)
        {
            lock (_lock)
            {
                Entry entry;
                if (_entries.TryGetValue(fullPath, out entry) && entry.Size == size && entry.LastWriteUtc == lastWriteUtc)
                {
                    entry.Used = ++_clock;
                    return entry.Text;
                }
            }

            string text;
            try
            {
                text = TextFiles.Read(fullPath);
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }

            lock (_lock)
            {
                Remove(fullPath);
                if (text.Length > _maxChars / 4) return text;   // 너무 큰 것은 들고 있지 않는다

                _entries[fullPath] = new Entry { Size = size, LastWriteUtc = lastWriteUtc, Text = text, Used = ++_clock };
                _chars += text.Length;
                Trim();
            }
            return text;
        }

        /// <summary>그 파일을 잊는다. 감시가 바뀐 것을 알려 줄 때 부른다.</summary>
        public void Invalidate(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return;
            lock (_lock) Remove(fullPath);
        }

        public void Clear()
        {
            lock (_lock)
            {
                _entries.Clear();
                _chars = 0;
            }
        }

        private void Remove(string fullPath)
        {
            Entry old;
            if (_entries.TryGetValue(fullPath, out old))
            {
                _chars -= old.Text.Length;
                _entries.Remove(fullPath);
            }
        }

        private void Trim()
        {
            if (_chars <= _maxChars) return;

            var order = new List<KeyValuePair<string, Entry>>(_entries);
            order.Sort((a, b) => a.Value.Used.CompareTo(b.Value.Used));
            long target = _maxChars * 8 / 10;
            foreach (KeyValuePair<string, Entry> item in order)
            {
                if (_chars <= target) break;
                _chars -= item.Value.Text.Length;
                _entries.Remove(item.Key);
            }
        }
    }
}
