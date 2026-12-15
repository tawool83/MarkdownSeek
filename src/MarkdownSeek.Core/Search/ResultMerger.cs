using System;
using System.Collections.Generic;
using System.Linq;
using MarkdownSeek.Core.Indexing;

namespace MarkdownSeek.Core.Search
{
    /// <summary>단어 결과와 뜻 결과를 합친 문서 하나. 둘 중 하나는 없을 수 있다.</summary>
    public sealed class MergedHit
    {
        public MergedHit(string path, KeywordHit keyword, SemanticHit semantic, double score, bool pinned)
        {
            Path = path;
            Keyword = keyword;
            Semantic = semantic;
            Score = score;
            Pinned = pinned;
        }

        public string Path { get; }

        public KeywordHit Keyword { get; }

        public SemanticHit Semantic { get; }

        /// <summary>RRF 점수.</summary>
        public double Score { get; }

        /// <summary>파일 이름에 검색어가 맞아 위에 고정했다.</summary>
        public bool Pinned { get; }

        /// <summary>질문과의 뜻 유사도(가장 가까운 조각). 색인에 없으면 null.</summary>
        public float? Similarity { get; internal set; }
    }

    /// <summary>
    /// 단어 검색과 뜻 검색의 순위를 합친다. Design Ref: workspace-search §11
    ///
    /// 점수는 RRF: 각 목록에서의 순위 r(1부터)에 대해 1/(60+r)을 더한다. 두 목록의 점수 척도가 달라도 섞을 수 있다.
    /// 파일 이름이 검색어에 맞은 단어 결과는 사람이 찾던 파일일 가능성이 가장 높으므로 단어 순서 그대로 맨 위에 둔다.
    /// </summary>
    public static class ResultMerger
    {
        public const int RankConstant = 60;

        public static List<MergedHit> Merge(IReadOnlyList<KeywordHit> keyword, IReadOnlyList<SemanticHit> semantic, int maxResults = KeywordSearch.DefaultMaxResults)
        {
            keyword = keyword ?? new KeywordHit[0];
            semantic = semantic ?? new SemanticHit[0];

            var scores = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var keywordByPath = new Dictionary<string, KeywordHit>(StringComparer.OrdinalIgnoreCase);
            var semanticByPath = new Dictionary<string, SemanticHit>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();

            for (int i = 0; i < keyword.Count; i++)
            {
                string path = keyword[i].File.RelativePath;
                if (keywordByPath.ContainsKey(path)) continue;
                keywordByPath[path] = keyword[i];
                Add(scores, order, path, i);
            }
            for (int i = 0; i < semantic.Count; i++)
            {
                string path = semantic[i].Path;
                if (semanticByPath.ContainsKey(path)) continue;
                semanticByPath[path] = semantic[i];
                Add(scores, order, path, i);
            }

            var pinned = new List<MergedHit>();
            var rest = new List<MergedHit>();
            foreach (string path in order)
            {
                KeywordHit word;
                SemanticHit meaning;
                keywordByPath.TryGetValue(path, out word);
                semanticByPath.TryGetValue(path, out meaning);
                bool pin = word != null && word.NameMatched;
                var hit = new MergedHit(path, word, meaning, scores[path], pin);
                (pin ? pinned : rest).Add(hit);
            }

            // 고정한 것은 단어 순서 그대로. 나머지는 점수 순, 같으면 먼저 나온 순(단어 결과가 앞).
            List<MergedHit> merged = pinned
                .Concat(rest.Select((hit, index) => new { hit, index })
                    .OrderByDescending(item => item.hit.Score)
                    .ThenBy(item => item.index)
                    .Select(item => item.hit))
                .ToList();
            if (merged.Count > maxResults) merged.RemoveRange(maxResults, merged.Count - maxResults);
            return merged;
        }

        /// <summary>
        /// 결과마다 뜻 유사도를 붙이고 유사도 내림차순으로 다시 놓는다. 같으면 원래 순서, 유사도가 없는 문서(색인 전)는 뒤에.
        /// similarity는 뜻 결과와 ScoreDocuments의 결과를 합친 것이다.
        /// </summary>
        public static List<MergedHit> OrderBySimilarity(IReadOnlyList<MergedHit> merged, IEnumerable<SemanticHit> similarity)
        {
            var byPath = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            foreach (SemanticHit hit in similarity ?? new SemanticHit[0])
            {
                float known;
                if (!byPath.TryGetValue(hit.Path, out known) || known < hit.Score) byPath[hit.Path] = hit.Score;
            }

            var ordered = new List<MergedHit>();
            foreach (MergedHit hit in merged ?? new MergedHit[0])
            {
                float score;
                hit.Similarity = byPath.TryGetValue(hit.Path, out score) ? score : (float?)null;
                ordered.Add(hit);
            }
            return ordered
                .Select((hit, index) => new { hit, index })
                .OrderBy(item => item.hit.Similarity.HasValue ? 0 : 1)
                .ThenByDescending(item => item.hit.Similarity ?? 0f)
                .ThenBy(item => item.index)
                .Select(item => item.hit)
                .ToList();
        }

        private static void Add(Dictionary<string, double> scores, List<string> order, string path, int index)
        {
            double score;
            if (!scores.TryGetValue(path, out score)) order.Add(path);
            scores[path] = score + 1.0 / (RankConstant + index + 1);
        }

        /// <summary>
        /// 뜻 결과의 발췌: 조각의 줄 범위에서 제목이 아닌 첫 글 줄. 검색어 낱말이 있으면 강조한다.
        /// text는 파일 전체, 줄 번호는 1부터. 보여 줄 줄이 없으면 null.
        /// </summary>
        public static SearchLine Excerpt(string text, IndexedChunk chunk, IReadOnlyList<string> terms, int maxLength = 160)
        {
            if (string.IsNullOrEmpty(text) || chunk == null) return null;

            string[] lines = text.Split('\n');
            int start = Math.Max(1, chunk.Start);
            int end = Math.Min(lines.Length, Math.Max(start, chunk.End));
            int fallback = 0;
            for (int number = start; number <= end; number++)
            {
                string line = lines[number - 1].TrimEnd('\r').Trim();
                if (line.Length == 0 || line.StartsWith("```", StringComparison.Ordinal) || line == "---") continue;
                if (line.StartsWith("#", StringComparison.Ordinal))
                {
                    if (fallback == 0) fallback = number;
                    continue;
                }
                return Snippet(number, line, terms, maxLength);
            }
            return fallback == 0 ? null : Snippet(fallback, lines[fallback - 1].TrimEnd('\r').Trim(), terms, maxLength);
        }

        private static SearchLine Snippet(int number, string line, IReadOnlyList<string> terms, int maxLength)
        {
            var marks = new List<TextMark>();
            foreach (string term in terms ?? new string[0])
            {
                if (string.IsNullOrEmpty(term)) continue;
                int at = 0;
                while ((at = line.IndexOf(term, at, StringComparison.OrdinalIgnoreCase)) >= 0)
                {
                    marks.Add(new TextMark(at, term.Length));
                    at += term.Length;
                }
            }

            // 겹치는 강조는 앞의 것을 남긴다.
            var ordered = new List<TextMark>();
            int covered = 0;
            foreach (TextMark mark in marks.OrderBy(mark => mark.Start).ThenByDescending(mark => mark.Length))
            {
                if (mark.Start < covered) continue;
                ordered.Add(mark);
                covered = mark.Start + mark.Length;
            }
            return KeywordSearch.Snippet(number, line, ordered, maxLength);
        }
    }
}
