using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AIMarkdownPlusPlus.Core.Providers;
using AIMarkdownPlusPlus.Core.Search;
using AIMarkdownPlusPlus.Core.Workspace;

namespace AIMarkdownPlusPlus.Core.Indexing
{
    /// <summary>파일 하나를 색인한 결과.</summary>
    public sealed class FileIndexResult
    {
        public int Chunks { get; internal set; }

        /// <summary>새로 임베딩한 조각 수.</summary>
        public int Embedded { get; internal set; }

        /// <summary>열쇠가 이미 있어 다시 쓴 조각 수(이름 변경·복사·고치지 않은 절).</summary>
        public int Reused { get; internal set; }

        /// <summary>파일 탓으로 실패했다(읽을 수 없음, 서버가 그 글을 거절함). 다음 파일로 간다.</summary>
        public string Failure { get; internal set; }
    }

    /// <summary>
    /// 파일 하나를 색인한다: 읽기 → 나누기 → 없는 열쇠만 임베딩 → 벡터 덧붙이기 → 목록 고치기.
    /// Design Ref: workspace-search §5, §8.1
    ///
    /// 서버에 닿지 않는 실패(연결, 시간, 인증, 모델 없음)는 ProviderException으로 올려 보낸다(색인 전체를 멈출 일이다).
    /// 그 글만의 실패(너무 김, 잘못된 요청)와 파일을 읽지 못한 것은 Failure에 담아 돌려준다.
    /// </summary>
    public sealed class IndexBuilder
    {
        public const int DefaultBatchSize = 8;

        private readonly Func<IReadOnlyList<string>, CancellationToken, Task<float[][]>> _embed;

        public IndexBuilder(Func<IReadOnlyList<string>, CancellationToken, Task<float[][]>> embed)
        {
            _embed = embed ?? throw new ArgumentNullException(nameof(embed));
        }

        /// <summary>
        /// 한 번에 보낼 조각 수. CPU에서는 묶어도 크게 빨라지지 않으므로 작게 두면 검색어가 덜 기다린다.
        /// </summary>
        public int BatchSize { get; set; } = DefaultBatchSize;

        /// <summary>조각 하나를 임베딩할 때마다(완료 수, 전체 수).</summary>
        public Action<int, int> ChunkProgress { get; set; }

        /// <summary>파일의 SHA-256. 읽지 못하면 null.</summary>
        public static string HashFile(WorkspaceFile file)
        {
            try
            {
                return ChunkKey.HashBytes(File.ReadAllBytes(file.FullPath));
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        public async Task<FileIndexResult> IndexAsync(IndexManifest manifest, VectorStore vectors, WorkspaceFile file, CancellationToken cancellation)
        {
            var result = new FileIndexResult();
            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(file.FullPath);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return Fail(manifest, file, result, CoreText.T("파일을 읽을 수 없습니다.", "The file could not be read."));
            }

            string text = TextFiles.Decode(bytes);
            List<DocumentChunk> chunks = DocumentChunker.Split(text, DocumentChunker.IsMarkdown(file.Name));
            result.Chunks = chunks.Count;

            // 이미 있는 열쇠는 다시 쓴다. 같은 파일 안에서 같은 조각이 둘이면 한 번만 보낸다.
            var missing = new List<DocumentChunk>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (DocumentChunk chunk in chunks)
            {
                if (vectors.Contains(chunk.Key)) result.Reused++;
                else if (seen.Add(chunk.Key)) missing.Add(chunk);
            }

            int done = 0;
            for (int start = 0; start < missing.Count; start += BatchSize)
            {
                cancellation.ThrowIfCancellationRequested();
                List<DocumentChunk> batch = missing.Skip(start).Take(BatchSize).ToList();
                float[][] embedded;
                try
                {
                    embedded = await _embed(batch.Select(chunk => chunk.EmbedText).ToList(), cancellation).ConfigureAwait(false);
                }
                catch (ProviderException ex) when (ex.Kind == ProviderErrorKind.TooLarge || ex.Kind == ProviderErrorKind.InvalidRequest)
                {
                    // 그 글을 서버가 받지 않는다. 이 파일만 건너뛴다. 이미 덧붙인 조각은 남아도 해가 없다.
                    return Fail(manifest, file, result, CoreText.T("임베딩 서버가 이 파일의 글을 받지 않았습니다", "The embedding server refused this file's text") + " (" + ex.Kind + ")");
                }

                if (embedded == null || embedded.Length != batch.Count) throw new ProviderException(ProviderErrorKind.Protocol);
                if (vectors.Dimensions > 0 && embedded[0].Length != vectors.Dimensions)
                {
                    // 같은 이름으로 다른 모델이 걸렸다. 색인을 계속하면 섞인다.
                    throw new ProviderException(ProviderErrorKind.Protocol) { ServerMessage = "dimensions changed" };
                }

                var items = new List<KeyValuePair<string, float[]>>();
                for (int i = 0; i < batch.Count; i++) items.Add(new KeyValuePair<string, float[]>(batch[i].Key, embedded[i]));
                vectors.Append(items);
                lock (manifest)
                {
                    if (manifest.Dims == 0) manifest.Dims = vectors.Dimensions;
                }

                done += batch.Count;
                result.Embedded += batch.Count;
                Action<int, int> progress = ChunkProgress;
                if (progress != null) progress(done, missing.Count);
            }

            var indexed = new IndexedFile
            {
                Size = file.Size,
                Modified = file.LastWriteUtc.Ticks,
                Sha256 = ChunkKey.HashBytes(bytes),
                Chunks = chunks.Select(chunk => new IndexedChunk
                {
                    Key = chunk.Key,
                    Start = chunk.StartLine,
                    End = chunk.EndLine,
                    Heading = chunk.Heading,
                }).ToList(),
            };
            // 검색이 같은 목록을 읽는다. 고치는 동안은 잠근다.
            lock (manifest)
            {
                manifest.Failed.Remove(file.RelativePath);
                manifest.Files[file.RelativePath] = indexed;
            }
            return result;
        }

        private static FileIndexResult Fail(IndexManifest manifest, WorkspaceFile file, FileIndexResult result, string reason)
        {
            lock (manifest)
            {
                manifest.Files.Remove(file.RelativePath);
                manifest.Failed[file.RelativePath] = new FailedFile { Reason = reason, Size = file.Size, Modified = file.LastWriteUtc.Ticks };
            }
            result.Failure = reason;
            return result;
        }
    }
}
