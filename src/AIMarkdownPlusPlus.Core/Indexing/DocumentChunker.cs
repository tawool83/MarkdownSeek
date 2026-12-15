using System;
using System.Collections.Generic;
using System.Text;

namespace AIMarkdownPlusPlus.Core.Indexing
{
    /// <summary>문서의 한 조각. 줄 번호는 1부터, End는 마지막 줄을 포함한다.</summary>
    public sealed class DocumentChunk
    {
        public DocumentChunk(string heading, int startLine, int endLine, string body)
        {
            Heading = heading ?? "";
            StartLine = startLine;
            EndLine = endLine;
            Body = body;
            EmbedText = Heading.Length == 0 ? body : Heading + "\n" + body;
            Key = ChunkKey.Of(EmbedText);
        }

        /// <summary>제목 경로. "큰 제목 > 작은 제목". 없으면 빈 문자열.</summary>
        public string Heading { get; }

        public int StartLine { get; }

        public int EndLine { get; }

        public string Body { get; }

        /// <summary>임베딩에 보내는 글 = 제목 경로 한 줄 + 본문. 파일 경로는 넣지 않는다.</summary>
        public string EmbedText { get; }

        public string Key { get; }
    }

    /// <summary>
    /// 문서를 임베딩할 조각으로 나눈다. Design Ref: workspace-search §5.1
    ///
    /// md: #~###### 제목에서 나눈다(코드 펜스 안의 #은 제목이 아니다). 앞머리(---)는 첫 조각에 붙는다.
    /// 1,200자를 넘는 절은 빈 줄에서, 그래도 넘으면 줄에서 나눈다. 80자보다 짧은 절은 다음 절과 합친다.
    /// 그 밖의 글: 빈 줄 단위로 모아 1,200자까지.
    /// </summary>
    public static class DocumentChunker
    {
        public const int MaxChars = 1200;
        public const int MinChars = 80;

        private sealed class Section
        {
            public string Heading;
            public int Start;   // 0부터
            public int End;     // 포함
            public int Length;
        }

        public static bool IsMarkdown(string fileName)
        {
            string name = (fileName ?? "").ToLowerInvariant();
            return name.EndsWith(".md", StringComparison.Ordinal) || name.EndsWith(".markdown", StringComparison.Ordinal);
        }

        public static List<DocumentChunk> Split(string text, bool markdown)
        {
            string[] lines = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            List<Section> sections = markdown ? MarkdownSections(lines) : new List<Section> { Whole(lines) };
            sections = MergeShort(sections);

            var chunks = new List<DocumentChunk>();
            foreach (Section section in sections) AddPieces(lines, section, chunks);
            return chunks;
        }

        private static Section Whole(string[] lines)
        {
            return new Section { Heading = "", Start = 0, End = lines.Length - 1, Length = Length(lines, 0, lines.Length - 1) };
        }

        private static List<Section> MarkdownSections(string[] lines)
        {
            var sections = new List<Section>();
            var titles = new string[7];
            var current = new Section { Heading = "", Start = 0 };
            string fence = null;
            int i = 0;

            // 앞머리는 첫 절에 그대로 둔다(제목으로 보지 않는다).
            if (lines.Length > 0 && lines[0].Trim() == "---")
            {
                for (int j = 1; j < lines.Length; j++)
                {
                    string trimmed = lines[j].Trim();
                    if (trimmed == "---" || trimmed == "...")
                    {
                        i = j + 1;
                        break;
                    }
                }
            }

            for (; i < lines.Length; i++)
            {
                string line = lines[i];
                string marker = FenceMarker(line);
                if (fence != null)
                {
                    if (marker != null && marker[0] == fence[0] && marker.Length >= fence.Length && line.Trim().Length == marker.Length) fence = null;
                    continue;
                }
                if (marker != null)
                {
                    fence = marker;
                    continue;
                }

                int level;
                string title;
                if (!TryHeading(line, out level, out title)) continue;

                if (i > current.Start || sections.Count > 0 || current.Heading.Length > 0)
                {
                    current.End = i - 1;
                    if (current.End >= current.Start) sections.Add(current);
                }

                titles[level] = title;
                for (int deeper = level + 1; deeper < titles.Length; deeper++) titles[deeper] = null;
                var path = new List<string>();
                for (int k = 1; k <= level; k++) if (!string.IsNullOrEmpty(titles[k])) path.Add(titles[k]);
                current = new Section { Heading = string.Join(" > ", path), Start = i };
            }

            current.End = lines.Length - 1;
            if (current.End >= current.Start) sections.Add(current);
            foreach (Section section in sections) section.Length = Length(lines, section.Start, section.End);
            return sections;
        }

        /// <summary>짧은 절은 다음 절과 합친다. 다음 절이 이 절의 하위면 다음 절의 제목 경로를 쓴다.</summary>
        private static List<Section> MergeShort(List<Section> sections)
        {
            var result = new List<Section>();
            Section carry = null;
            foreach (Section section in sections)
            {
                Section next = section;
                if (carry != null)
                {
                    bool child = carry.Heading.Length == 0 || next.Heading.StartsWith(carry.Heading, StringComparison.Ordinal);
                    next = new Section
                    {
                        Heading = child ? next.Heading : carry.Heading,
                        Start = carry.Start,
                        End = next.End,
                        Length = carry.Length + next.Length,
                    };
                    carry = null;
                }

                if (next.Length < MinChars) carry = next;
                else result.Add(next);
            }
            if (carry != null)
            {
                // 마지막 절이 짧으면 앞 절에 붙인다. 앞 절이 없으면 그대로 둔다.
                if (result.Count > 0 && result[result.Count - 1].Length + carry.Length <= MaxChars)
                {
                    Section last = result[result.Count - 1];
                    last.End = carry.End;
                    last.Length += carry.Length;
                }
                else
                {
                    result.Add(carry);
                }
            }
            return result;
        }

        /// <summary>절 하나를 1,200자 이하 조각들로. 빈 줄에서 먼저 나누고, 그래도 크면 줄에서, 줄 하나가 크면 글자에서 자른다.</summary>
        private static void AddPieces(string[] lines, Section section, List<DocumentChunk> chunks)
        {
            var body = new StringBuilder();
            int pieceStart = -1;
            int pieceEnd = -1;

            Action flush = () =>
            {
                string text = body.ToString().Trim();
                body.Clear();
                if (text.Length > 0) chunks.Add(new DocumentChunk(section.Heading, pieceStart + 1, pieceEnd + 1, text));
                pieceStart = -1;
            };
            Action<int, string> add = (line, text) =>
            {
                if (pieceStart < 0) pieceStart = line;
                pieceEnd = line;
                body.Append(text).Append('\n');
            };

            int i = section.Start;
            while (i <= section.End)
            {
                if (lines[i].Trim().Length == 0)
                {
                    if (body.Length > 0) body.Append('\n');
                    i++;
                    continue;
                }

                // 문단: 빈 줄이 나올 때까지의 줄들.
                int end = i;
                int length = 0;
                while (end <= section.End && lines[end].Trim().Length > 0)
                {
                    length += lines[end].Length + 1;
                    end++;
                }

                if (body.Length > 0 && body.Length + length > MaxChars) flush();

                if (length <= MaxChars)
                {
                    for (int line = i; line < end; line++) add(line, lines[line]);
                }
                else
                {
                    // 큰 문단은 줄 단위로, 큰 줄은 글자 단위로.
                    for (int line = i; line < end; line++)
                    {
                        string text = lines[line];
                        if (body.Length > 0 && body.Length + text.Length + 1 > MaxChars) flush();
                        while (text.Length > MaxChars)
                        {
                            add(line, text.Substring(0, MaxChars));
                            flush();
                            text = text.Substring(MaxChars);
                        }
                        add(line, text);
                    }
                }
                i = end;
            }
            flush();
        }

        private static int Length(string[] lines, int start, int end)
        {
            int length = 0;
            for (int i = start; i <= end && i < lines.Length; i++) length += lines[i].Trim().Length;
            return length;
        }

        private static string FenceMarker(string line)
        {
            int i = 0;
            while (i < line.Length && i < 3 && line[i] == ' ') i++;
            if (i >= line.Length || (line[i] != '`' && line[i] != '~')) return null;
            char letter = line[i];
            int start = i;
            while (i < line.Length && line[i] == letter) i++;
            return i - start >= 3 ? new string(letter, i - start) : null;
        }

        private static bool TryHeading(string line, out int level, out string title)
        {
            level = 0;
            title = null;
            int i = 0;
            while (i < line.Length && i < 3 && line[i] == ' ') i++;
            int hashes = 0;
            while (i < line.Length && line[i] == '#') { hashes++; i++; }
            if (hashes < 1 || hashes > 6) return false;
            if (i < line.Length && line[i] != ' ' && line[i] != '\t') return false;

            level = hashes;
            title = line.Substring(i).Trim().TrimEnd('#').Trim();
            return true;
        }
    }
}
