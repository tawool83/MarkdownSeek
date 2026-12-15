using System;
using System.Collections.Generic;
using System.Linq;

namespace AIMarkdownPlusPlus.Core.Indexing
{
    /// <summary>뜻 검색에 맞은 문서 하나. Chunk는 가장 가까운 조각이다.</summary>
    public sealed class SemanticHit
    {
        public SemanticHit(string path, float score, IndexedChunk chunk)
        {
            Path = path;
            Score = score;
            Chunk = chunk;
        }

        /// <summary>작업 폴더 기준 상대 경로("/").</summary>
        public string Path { get; }

        public float Score { get; }

        public IndexedChunk Chunk { get; }
    }

    /// <summary>
    /// 질문 벡터와 가장 가까운 문서들. Design Ref: workspace-search §5.4, §11
    ///
    /// 모든 조각과 내적 → 상위 100조각 → 문서로 묶는다(문서 점수 = 가장 높은 조각 점수) → 상위 30문서.
    /// 1위 점수의 80%에 못 미치는 문서는 뺀다(모델이 달라도 쓸 수 있는 상대 기준).
    /// </summary>
    public static class SemanticSearch
    {
        public const int TopChunks = 100;
        public const int TopDocuments = 30;
        public const float RelativeCutoff = 0.8f;

        public static List<SemanticHit> Search(
            IndexManifest manifest, VectorStore vectors, float[] query,
            int topChunks = TopChunks, int topDocuments = TopDocuments, float relativeCutoff = RelativeCutoff)
        {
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

            float top = hits[0].Score;
            if (top > 0) hits = hits.Where(hit => hit.Score >= top * relativeCutoff).ToList();
            if (hits.Count > topDocuments) hits.RemoveRange(topDocuments, hits.Count - topDocuments);
            return hits;
        }
    }
}
