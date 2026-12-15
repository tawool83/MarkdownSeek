using System;
using System.Collections.Generic;
using System.Linq;

namespace MarkdownSeek.Core.Indexing
{
    /// <summary>뜻 검색에 맞은 문서 하나. Chunk는 가장 가까운 조각이다.</summary>
    public sealed class SemanticHit
    {
        public SemanticHit(string path, float score, IndexedChunk chunk, bool inRange = true)
        {
            Path = path;
            Score = score;
            Chunk = chunk;
            InRange = inRange;
        }

        /// <summary>
        /// 뜻 결과 범위 안에 들어 뜻 결과로 보인다. false이면 단어로 맞은 문서의 유사도만 잰 것이다(점수 표시와 정렬에만 쓴다).
        /// </summary>
        public bool InRange { get; }

        /// <summary>작업 폴더 기준 상대 경로("/").</summary>
        public string Path { get; }

        public float Score { get; }

        public IndexedChunk Chunk { get; }
    }

    /// <summary>
    /// 뜻 결과를 얼마나 넓게 보일지. 1위 점수에서 Gap 안쪽의 문서만, 많아야 MaxDocuments개.
    ///
    /// 처음에는 "1위의 80% 이상"이었는데, bge-m3 같은 모델은 상관없는 문서도 코사인 0.45~0.5쯤이 나와
    /// 1위가 0.6이면 거의 모든 문서가 통과했다. 점수 차이로 자르면 모델의 점수 분포가 눌려 있어도 맞는다.
    /// </summary>
    public sealed class SemanticRange
    {
        public SemanticRange(float gap, int maxDocuments)
        {
            Gap = gap;
            MaxDocuments = maxDocuments;
        }

        public float Gap { get; }

        public int MaxDocuments { get; }

        public static SemanticRange Narrow { get; } = new SemanticRange(0.04f, 5);
        public static SemanticRange Normal { get; } = new SemanticRange(0.08f, 10);
        public static SemanticRange Wide { get; } = new SemanticRange(0.15f, 30);

        public const float MinGap = 0.01f;
        public const float MaxGap = 0.5f;
        public const int MinDocuments = 1;
        public const int MaxDocumentsLimit = 100;

        /// <summary>미리 정한 범위("narrow", "normal", "wide"). 모르는 값은 보통.</summary>
        public static SemanticRange FromName(string name)
        {
            switch ((name ?? "").Trim().ToLowerInvariant())
            {
                case "narrow": return Narrow;
                case "wide": return Wide;
                default: return Normal;
            }
        }

        /// <summary>설정값. "custom"이면 gap과 max를 허용 범위로 잘라 쓰고, 아니면 미리 정한 범위.</summary>
        public static SemanticRange FromSettings(string name, double gap, int max)
        {
            if ((name ?? "").Trim().ToLowerInvariant() != "custom") return FromName(name);
            float clampedGap = (float)Math.Max(MinGap, Math.Min(MaxGap, double.IsNaN(gap) ? Normal.Gap : gap));
            int clampedMax = Math.Max(MinDocuments, Math.Min(MaxDocumentsLimit, max));
            return new SemanticRange(clampedGap, clampedMax);
        }
    }

    /// <summary>
    /// 질문 벡터와 가장 가까운 문서들. Design Ref: workspace-search §5.4, §11
    ///
    /// 모든 조각과 내적 → 상위 100조각 → 문서로 묶는다(문서 점수 = 가장 높은 조각 점수)
    /// → 1위 점수에서 range.Gap 안쪽만 → 많아야 range.MaxDocuments개.
    /// </summary>
    public static class SemanticSearch
    {
        public const int TopChunks = 100;

        /// <summary>
        /// 정해 준 문서들의 유사도(가장 가까운 조각의 내적). 단어로 맞았지만 뜻 범위 밖인 문서에 점수를 붙일 때 쓴다.
        /// 색인에 없는 문서는 빠진다. 결과의 InRange는 false다.
        /// </summary>
        public static List<SemanticHit> ScoreDocuments(IndexManifest manifest, VectorStore vectors, float[] query, IEnumerable<string> paths)
        {
            var hits = new List<SemanticHit>();
            if (manifest == null || vectors == null || query == null || paths == null) return hits;

            float[] unit = VectorStore.Normalize(query);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in paths)
            {
                IndexedFile file;
                if (path == null || !seen.Add(path) || !manifest.Files.TryGetValue(path, out file)) continue;

                SemanticHit best = null;
                foreach (IndexedChunk chunk in file.Chunks)
                {
                    float[] vector;
                    if (!vectors.TryGet(chunk.Key, out vector) || vector.Length != unit.Length) continue;
                    float dot = 0;
                    for (int i = 0; i < vector.Length; i++) dot += vector[i] * unit[i];
                    if (best == null || dot > best.Score) best = new SemanticHit(path, dot, chunk, false);
                }
                if (best != null) hits.Add(best);
            }
            return hits;
        }

        public static List<SemanticHit> Search(
            IndexManifest manifest, VectorStore vectors, float[] query,
            SemanticRange range = null, int topChunks = TopChunks)
        {
            range = range ?? SemanticRange.Normal;
            var hits = new List<SemanticHit>();
            if (manifest == null || vectors == null || query == null) return hits;

            // 열쇠 → 그 열쇠를 쓰는 (경로, 조각). 같은 내용이 여러 파일에 있으면 모두 나온다.
            var owners = new Dictionary<string, List<KeyValuePair<string, IndexedChunk>>>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, IndexedFile> file in manifest.Files)
            {
                foreach (IndexedChunk chunk in file.Value.Chunks)
                {
                    List<KeyValuePair<string, IndexedChunk>> list;
                    if (!owners.TryGetValue(chunk.Key, out list)) owners[chunk.Key] = list = new List<KeyValuePair<string, IndexedChunk>>();
                    list.Add(new KeyValuePair<string, IndexedChunk>(file.Key, chunk));
                }
            }
            if (owners.Count == 0) return hits;

            var best = new Dictionary<string, SemanticHit>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, float> near in vectors.Nearest(query, topChunks, new HashSet<string>(owners.Keys)))
            {
                foreach (KeyValuePair<string, IndexedChunk> owner in owners[near.Key])
                {
                    SemanticHit known;
                    if (!best.TryGetValue(owner.Key, out known) || known.Score < near.Value)
                    {
                        best[owner.Key] = new SemanticHit(owner.Key, near.Value, owner.Value);
                    }
                }
            }

            hits = best.Values.OrderByDescending(hit => hit.Score).ThenBy(hit => hit.Path, StringComparer.OrdinalIgnoreCase).ToList();
            if (hits.Count == 0) return hits;

            float floor = hits[0].Score - range.Gap;
            // 이 함수의 결과는 모두 범위 안이다. 범위 밖 문서의 유사도는 ScoreDocuments로 잰다.
            hits = hits.Where(hit => hit.Score >= floor).ToList();
            if (hits.Count > range.MaxDocuments) hits.RemoveRange(range.MaxDocuments, hits.Count - range.MaxDocuments);
            return hits;
        }
    }
}
