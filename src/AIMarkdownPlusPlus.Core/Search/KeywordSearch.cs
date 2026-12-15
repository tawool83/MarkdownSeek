using System;
using System.Collections.Generic;
using System.Threading;
using AIMarkdownPlusPlus.Core.Workspace;

namespace AIMarkdownPlusPlus.Core.Search
{
    /// <summary>보여 줄 줄에서 강조할 곳. Start는 SearchLine.Text 안의 위치다.</summary>
    public struct TextMark
    {
        public TextMark(int start, int length)
        {
            Start = start;
            Length = length;
        }

        public int Start { get; }

        public int Length { get; }
    }

    /// <summary>결과에 보여 줄 한 줄. Line은 1부터 센다.</summary>
    public sealed class SearchLine
    {
        public SearchLine(int line, string text, IReadOnlyList<TextMark> marks)
        {
            Line = line;
            Text = text;
            Marks = marks ?? new TextMark[0];
        }

        public int Line { get; }

        public string Text { get; }

        public IReadOnlyList<TextMark> Marks { get; }
    }

    /// <summary>단어 검색에 맞은 문서 하나.</summary>
    public sealed class KeywordHit
    {
        public KeywordHit(WorkspaceFile file, int score, bool nameMatched, int matches, IReadOnlyList<SearchLine> lines)
        {
            File = file;
            Score = score;
            NameMatched = nameMatched;
            Matches = matches;
            Lines = lines;
        }

        public WorkspaceFile File { get; }

        /// <summary>단어 결과 안의 순서를 정하는 점수. §4의 식.</summary>
        public int Score { get; }

        /// <summary>단어가 하나라도 파일 이름에 맞았다.</summary>
        public bool NameMatched { get; }

        /// <summary>본문에 맞은 횟수.</summary>
        public int Matches { get; }

        /// <summary>처음 맞은 줄부터 최대 3줄.</summary>
        public IReadOnlyList<SearchLine> Lines { get; }
    }

    public sealed class KeywordResult
    {
        public KeywordResult(IReadOnlyList<KeywordHit> hits, int total)
        {
            Hits = hits;
            Total = total;
        }

        /// <summary>점수 순. 상한까지만.</summary>
        public IReadOnlyList<KeywordHit> Hits { get; }

        /// <summary>맞은 문서의 전체 수(상한을 넘은 것 포함).</summary>
        public int Total { get; }
    }

    /// <summary>
    /// 파일 이름과 본문에서 단어를 찾는다. Design Ref: workspace-search §4
    ///
    /// 점수 = 파일 이름에 맞은 단어 수 × 10 + 제목 줄(#)에 맞은 수 × 3 + 본문에 맞은 횟수(20까지).
    /// 같으면 최근에 고친 것이 위다. 네트워크도 디스크 쓰기도 하지 않는다.
    /// </summary>
    public static class KeywordSearch
    {
        public const int DefaultMaxResults = 200;
        public const long DefaultMaxFileBytes = 10L * 1024 * 1024;
        public const int MaxLinesPerHit = 3;
        public const int MaxLineLength = 120;
        private const int BodyCap = 20;

        /// <param name="read">파일 내용을 읽는다(보통 TextCache.Get). 읽을 수 없으면 null.</param>
        public static KeywordResult Search(
            IReadOnlyList<WorkspaceFile> files, KeywordQuery query, Func<WorkspaceFile, string> read,
            CancellationToken cancellation, int maxResults = DefaultMaxResults, long maxFileBytes = DefaultMaxFileBytes)
        {
            if (files == null) throw new ArgumentNullException(nameof(files));
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (read == null) throw new ArgumentNullException(nameof(read));

            var hits = new List<KeywordHit>();
            if (!query.IsSearchable) return new KeywordResult(hits, 0);

            foreach (WorkspaceFile file in files)
            {
                cancellation.ThrowIfCancellationRequested();
                KeywordHit hit = Match(file, query, read, maxFileBytes);
                if (hit != null) hits.Add(hit);
            }

            hits.Sort((a, b) =>
            {
                int byScore = b.Score.CompareTo(a.Score);
                if (byScore != 0) return byScore;
                int byTime = b.File.LastWriteUtc.CompareTo(a.File.LastWriteUtc);
                return byTime != 0 ? byTime : string.Compare(a.File.RelativePath, b.File.RelativePath, StringComparison.OrdinalIgnoreCase);
            });

            int total = hits.Count;
            if (hits.Count > maxResults) hits.RemoveRange(maxResults, hits.Count - maxResults);
            return new KeywordResult(hits, total);
        }

        private static KeywordHit Match(WorkspaceFile file, KeywordQuery query, Func<WorkspaceFile, string> read, long maxFileBytes)
        {
            IReadOnlyList<string> terms = query.Terms;
            var inName = new bool[terms.Count];
            int nameHits = 0;
            for (int i = 0; i < terms.Count; i++)
            {
                inName[i] = file.RelativePath.IndexOf(terms[i], StringComparison.OrdinalIgnoreCase) >= 0;
                if (inName[i]) nameHits++;
            }

            string text = file.Size <= maxFileBytes ? read(file) : null;
            var marks = new List<KeyValuePair<int, int>>();   // 본문 위치, 길이
            if (text != null)
            {
                for (int i = 0; i < terms.Count; i++)
                {
                    int found = 0;
                    int position = text.IndexOf(terms[i], 0, StringComparison.OrdinalIgnoreCase);
                    while (position >= 0)
                    {
                        found++;
                        marks.Add(new KeyValuePair<int, int>(position, terms[i].Length));
                        int next = position + Math.Max(1, terms[i].Length);
                        position = next < text.Length ? text.IndexOf(terms[i], next, StringComparison.OrdinalIgnoreCase) : -1;
                    }
                    // 단어마다 이름이나 본문 어딘가에 있어야 한다(AND).
                    if (found == 0 && !inName[i]) return null;
                }
            }
            else
            {
                for (int i = 0; i < terms.Count; i++) if (!inName[i]) return null;
            }

            // 이름에 맞은 단어는 파일 이름(경로의 마지막 부분)에 있을 때만 점수를 크게 준다.
            int fileNameHits = 0;
            string name = file.Name;
            int dot = name.LastIndexOf('.');
            string stem = dot > 0 ? name.Substring(0, dot) : name;
            foreach (string term in terms)
            {
                if (stem.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0) fileNameHits++;
            }

            marks.Sort((a, b) => a.Key != b.Key ? a.Key.CompareTo(b.Key) : b.Value.CompareTo(a.Value));
            var lines = new List<SearchLine>();
            int headingHits = 0;
            if (text != null && marks.Count > 0) headingHits = BuildLines(text, marks, lines);

            int score = fileNameHits * 10 + (nameHits - fileNameHits) * 2 + headingHits * 3 + Math.Min(marks.Count, BodyCap);
            return new KeywordHit(file, score, nameHits > 0, marks.Count, lines);
        }

        /// <summary>맞은 곳이 있는 줄을 앞에서부터 3개 만든다. 제목 줄에 맞은 수를 돌려준다.</summary>
        private static int BuildLines(string text, List<KeyValuePair<int, int>> marks, List<SearchLine> lines)
        {
            int headingHits = 0;
            int lineNumber = 1;
            int lineStart = 0;
            int scanned = 0;
            int index = 0;

            while (index < marks.Count)
            {
                int position = marks[index].Key;
                // 이 위치가 든 줄의 시작과 번호를 찾는다.
                for (; scanned < position; scanned++)
                {
                    if (text[scanned] == '\n')
                    {
                        lineNumber++;
                        lineStart = scanned + 1;
                    }
                }
                int lineEnd = text.IndexOf('\n', lineStart);
                if (lineEnd < 0) lineEnd = text.Length;

                var inLine = new List<TextMark>();
                int last = -1;
                for (; index < marks.Count && marks[index].Key < lineEnd; index++)
                {
                    int start = marks[index].Key - lineStart;
                    if (start < last) continue;   // 겹친 것은 앞의 것만
                    inLine.Add(new TextMark(start, marks[index].Value));
                    last = start + marks[index].Value;
                }

                string line = text.Substring(lineStart, lineEnd - lineStart);
                if (IsHeading(line)) headingHits += inLine.Count;
                if (lines.Count < MaxLinesPerHit) lines.Add(Snippet(lineNumber, line, inLine, MaxLineLength));
            }

            return headingHits;
        }

        private static bool IsHeading(string line)
        {
            int i = 0;
            while (i < line.Length && i < 3 && line[i] == ' ') i++;
            int hashes = 0;
            while (i < line.Length && line[i] == '#') { hashes++; i++; }
            return hashes >= 1 && hashes <= 6 && (i == line.Length || line[i] == ' ' || line[i] == '\t');
        }

        /// <summary>
        /// 한 줄을 보여 줄 길이로 자른다. 첫 강조가 보이도록 앞을 잘라 "…"를 붙이고, 강조 위치를 옮긴다.
        /// 의미 검색의 발췌도 이것을 쓴다.
        /// </summary>
        public static SearchLine Snippet(int lineNumber, string line, IReadOnlyList<TextMark> marks, int maxLength)
        {
            line = (line ?? "").TrimEnd('\r');
            int lead = 0;
            while (lead < line.Length && char.IsWhiteSpace(line[lead])) lead++;
            int end = line.Length;
            while (end > lead && char.IsWhiteSpace(line[end - 1])) end--;

            int from = lead;
            bool cutFront = false;
            int firstMark = marks != null && marks.Count > 0 ? marks[0].Start : lead;
            if (end - from > maxLength && firstMark - from > maxLength / 4)
            {
                from = Math.Max(lead, firstMark - maxLength / 4);
                cutFront = from > lead;
            }
            int to = Math.Min(end, from + maxLength);
            bool cutBack = to < end;

            string prefix = cutFront ? "…" : "";
            string body = line.Substring(from, Math.Max(0, to - from));
            var moved = new List<TextMark>();
            if (marks != null)
            {
                foreach (TextMark mark in marks)
                {
                    int start = mark.Start - from;
                    int stop = Math.Min(start + mark.Length, body.Length);
                    start = Math.Max(0, start);
                    if (stop <= start) continue;
                    moved.Add(new TextMark(start + prefix.Length, stop - start));
                }
            }
            return new SearchLine(lineNumber, prefix + body + (cutBack ? "…" : ""), moved);
        }
    }
}
