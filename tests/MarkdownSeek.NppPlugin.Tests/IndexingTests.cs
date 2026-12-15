using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MarkdownSeek.Core.Indexing;
using MarkdownSeek.Core.Providers;
using MarkdownSeek.Core.Workspace;
using Newtonsoft.Json.Linq;
using Xunit;

namespace MarkdownSeek.NppPlugin.Tests
{
    /// <summary>글에서 정해지는 가짜 임베딩. 같은 낱말이 많을수록 가깝다. 부른 횟수와 보낸 글 수를 센다.</summary>
    internal sealed class FakeEmbedder
    {
        public const int Dims = 32;
        public int Calls;
        public int Texts;
        public Exception Throw;

        public Task<float[][]> Embed(IReadOnlyList<string> inputs, CancellationToken cancellation)
        {
            Calls++;
            Texts += inputs.Count;
            if (Throw != null) throw Throw;
            return Task.FromResult(inputs.Select(Vector).ToArray());
        }

        public static float[] Vector(string text)
        {
            var vector = new float[Dims];
            foreach (string word in (text ?? "").Split(new[] { ' ', '\n', '\r', '\t', '.', ',', '#', '>' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int hash = 17;
                foreach (char letter in word.ToLowerInvariant()) hash = hash * 31 + letter;
                vector[(hash & 0x7fffffff) % Dims] += 1;
            }
            vector[0] += 0.01f;
            return vector;
        }
    }

    /// <summary>Design Ref: workspace-search §5.1 - 조각 나누기.</summary>
    public class DocumentChunkerTests
    {
        private static string Words(int count, string word = "낱말")
        {
            return string.Join(" ", Enumerable.Repeat(word, count));
        }

        [Fact]
        public void Markdown_is_split_at_headings_with_the_heading_path()
        {
            string text = "# 운영\n" + Words(40) + "\n## 장애\n" + Words(40, "장애") + "\n## 배포\n" + Words(40, "배포") + "\n";

            List<DocumentChunk> chunks = DocumentChunker.Split(text, true);

            Assert.Equal(new[] { "운영", "운영 > 장애", "운영 > 배포" }, chunks.Select(chunk => chunk.Heading).ToArray());
            Assert.Equal(new[] { 1, 3, 5 }, chunks.Select(chunk => chunk.StartLine).ToArray());
            // 끝의 빈 줄은 조각에 넣지 않는다.
            Assert.Equal(new[] { 2, 4, 6 }, chunks.Select(chunk => chunk.EndLine).ToArray());
            Assert.StartsWith("운영 > 장애\n## 장애", chunks[1].EmbedText);
        }

        [Fact]
        public void A_hash_inside_a_code_fence_is_not_a_heading()
        {
            string text = "# 제목\n" + Words(30) + "\n```bash\n# 주석이다\necho hi\n```\n" + Words(30) + "\n";

            Assert.Single(DocumentChunker.Split(text, true));
        }

        [Fact]
        public void Front_matter_stays_with_the_first_chunk()
        {
            string text = "---\ntitle: x\n# not heading: y\n---\n" + Words(40) + "\n# 다음\n" + Words(40) + "\n";

            List<DocumentChunk> chunks = DocumentChunker.Split(text, true);

            Assert.Equal(2, chunks.Count);
            Assert.Contains("title: x", chunks[0].Body);
            Assert.Equal("", chunks[0].Heading);
        }

        [Fact]
        public void Short_sections_are_merged_into_the_next()
        {
            string text = "# 큰 제목\n짧다\n## 작은 제목\n" + Words(40) + "\n";

            DocumentChunk chunk = DocumentChunker.Split(text, true).Single();

            Assert.Equal("큰 제목 > 작은 제목", chunk.Heading);
            Assert.Equal(1, chunk.StartLine);
        }

        [Fact]
        public void A_long_section_is_cut_at_blank_lines_and_no_piece_is_too_long()
        {
            var paragraphs = Enumerable.Range(0, 12).Select(i => Words(60, "paragraph" + i));
            string text = "# 긴 절\n" + string.Join("\n\n", paragraphs) + "\n";

            List<DocumentChunk> chunks = DocumentChunker.Split(text, true);

            Assert.True(chunks.Count > 3);
            Assert.All(chunks, chunk => Assert.True(chunk.Body.Length <= DocumentChunker.MaxChars, chunk.Body.Length.ToString()));
            Assert.All(chunks, chunk => Assert.Equal("긴 절", chunk.Heading));
            // 줄 범위가 겹치지 않고 차례로 이어진다.
            for (int i = 1; i < chunks.Count; i++) Assert.True(chunks[i].StartLine > chunks[i - 1].EndLine);
        }

        [Fact]
        public void One_huge_line_is_cut_by_characters()
        {
            string text = new string('가', 3000);

            List<DocumentChunk> chunks = DocumentChunker.Split(text, false);

            Assert.Equal(3, chunks.Count);
            Assert.All(chunks, chunk => Assert.Equal(1, chunk.StartLine));
        }

        [Fact]
        public void Plain_text_is_gathered_by_paragraphs()
        {
            string text = string.Join("\n\n", Enumerable.Range(0, 5).Select(i => Words(50, "sentence" + i)));

            List<DocumentChunk> chunks = DocumentChunker.Split(text, false);

            Assert.True(chunks.Count >= 2);
            Assert.All(chunks, chunk => Assert.Equal("", chunk.Heading));
        }

        [Fact]
        public void An_empty_document_has_no_chunks()
        {
            Assert.Empty(DocumentChunker.Split("\n\n  \n", true));
        }

        [Fact]
        public void The_key_comes_from_the_text_only()
        {
            string text = "# 제목\n" + Words(40) + "\n";

            Assert.Equal(DocumentChunker.Split(text, true)[0].Key, DocumentChunker.Split(text.Replace("\n", "\r\n"), true)[0].Key);
            Assert.Equal(32, DocumentChunker.Split(text, true)[0].Key.Length);
            Assert.Equal(ChunkKey.Of("a"), ChunkKey.Of("a"));
            Assert.NotEqual(ChunkKey.Of("a"), ChunkKey.Of("b"));
        }
    }

    /// <summary>Design Ref: workspace-search §5.2 - vectors.bin과 manifest.json.</summary>
    public sealed class IndexStorageTests : TempFolderTests
    {
        private static KeyValuePair<string, float[]> Item(string text)
        {
            return new KeyValuePair<string, float[]>(ChunkKey.Of(text), FakeEmbedder.Vector(text));
        }

        [Fact]
        public void Vectors_survive_a_restart_and_are_unit_length()
        {
            string path = Path.Combine(MakeFolder("index"), VectorStore.FileName);
            VectorStore store = VectorStore.Open(path);
            store.Append(new[] { Item("장애 대응"), Item("배포 절차") });

            VectorStore reopened = VectorStore.Open(path);

            Assert.Equal(2, reopened.Count);
            Assert.Equal(FakeEmbedder.Dims, reopened.Dimensions);
            float[] vector;
            Assert.True(reopened.TryGet(ChunkKey.Of("장애 대응"), out vector));
            Assert.Equal(1.0, Math.Sqrt(vector.Sum(value => value * (double)value)), 4);
        }

        [Fact]
        public void A_cut_off_tail_is_ignored_and_cut_before_the_next_append()
        {
            string path = Path.Combine(MakeFolder("index"), VectorStore.FileName);
            VectorStore.Open(path).Append(new[] { Item("하나"), Item("둘") });
            using (var stream = new FileStream(path, FileMode.Open)) stream.SetLength(stream.Length - 10);

            VectorStore store = VectorStore.Open(path);
            Assert.Equal(1, store.Count);
            store.Append(new[] { Item("셋") });

            VectorStore reopened = VectorStore.Open(path);
            Assert.Equal(2, reopened.Count);
            Assert.True(reopened.Contains(ChunkKey.Of("셋")));
        }

        [Fact]
        public void A_different_dimension_is_refused()
        {
            VectorStore store = VectorStore.Open(Path.Combine(MakeFolder("index"), VectorStore.FileName));
            store.Append(new[] { Item("하나") });

            Assert.Throws<ArgumentException>(() => store.Append(new[] { new KeyValuePair<string, float[]>(ChunkKey.Of("x"), new float[3]) }));
        }

        [Fact]
        public void Compacting_keeps_only_the_keys_still_in_use()
        {
            string path = Path.Combine(MakeFolder("index"), VectorStore.FileName);
            VectorStore store = VectorStore.Open(path);
            store.Append(new[] { Item("하나"), Item("둘"), Item("셋") });

            int removed = store.Compact(new HashSet<string> { ChunkKey.Of("둘") });

            Assert.Equal(2, removed);
            VectorStore reopened = VectorStore.Open(path);
            Assert.Equal(1, reopened.Count);
            Assert.True(reopened.Contains(ChunkKey.Of("둘")));
        }

        [Fact]
        public void The_nearest_vectors_come_first()
        {
            VectorStore store = VectorStore.Open(Path.Combine(MakeFolder("index"), VectorStore.FileName));
            store.Append(new[] { Item("장애 장애 복구"), Item("배포 배포 배포"), Item("장애 배포") });

            List<KeyValuePair<string, float>> near = store.Nearest(FakeEmbedder.Vector("장애"), 2);

            Assert.Equal(ChunkKey.Of("장애 장애 복구"), near[0].Key);
            Assert.Equal(2, near.Count);
            Assert.True(near[0].Value >= near[1].Value);
        }

        [Fact]
        public void The_manifest_round_trips_and_ignores_path_case()
        {
            string path = Path.Combine(MakeFolder("index"), IndexManifest.FileName);
            var manifest = new IndexManifest { Root = @"C:\notes", Model = "bge-m3", Dims = 1024 };
            manifest.Files["운영/장애.md"] = new IndexedFile
            {
                Size = 10, Modified = 20, Sha256 = "ab",
                Chunks = { new IndexedChunk { Key = ChunkKey.Of("x"), Start = 1, End = 3, Heading = "제목" } },
            };
            manifest.Save(path);

            IndexManifest loaded = IndexManifest.Load(path);

            Assert.Equal("bge-m3", loaded.Model);
            Assert.True(loaded.Files.ContainsKey("운영/장애.MD"));
            Assert.Equal("제목", loaded.Files["운영/장애.md"].Chunks[0].Heading);
            Assert.False(File.Exists(path + ".tmp"));
        }

        [Fact]
        public void A_broken_manifest_reads_as_missing()
        {
            string path = Path.Combine(MakeFolder("index"), IndexManifest.FileName);
            File.WriteAllText(path, "{ broken");

            Assert.Null(IndexManifest.Load(path));
            Assert.True(File.Exists(path + ".bak"));
        }

        [Fact]
        public void Renaming_a_folder_moves_everything_under_it_and_nothing_else()
        {
            var manifest = new IndexManifest();
            foreach (string file in new[] { "운영/a.md", "운영/sub/b.md", "운영2/c.md", "d.md" }) manifest.Files[file] = new IndexedFile();

            Assert.Equal(2, manifest.Rename("운영", "ops"));

            Assert.Equal(new[] { "d.md", "ops/a.md", "ops/sub/b.md", "운영2/c.md" }, manifest.Files.Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray());
        }

        [Fact]
        public void The_folder_name_of_an_index_does_not_depend_on_case_or_a_trailing_slash()
        {
            Assert.Equal(ChunkKey.FolderName(@"C:\Notes"), ChunkKey.FolderName(@"c:\notes\"));
            Assert.NotEqual(ChunkKey.FolderName(@"C:\notes"), ChunkKey.FolderName(@"C:\notes2"));
            Assert.Equal(16, ChunkKey.FolderName(@"C:\notes").Length);
        }
    }

    /// <summary>
    /// Design Ref: workspace-search §5.3 - 바뀐 것 찾기의 모든 경우와 그때의 임베딩 수.
    /// 사용자 요구 1: 이름을 바꾸면 다시 색인하지 않는다. 요구 2: 추가와 삭제를 반영한다.
    /// </summary>
    public sealed class IndexPlannerTests : TempFolderTests
    {
        private readonly string _root;
        private readonly IndexManifest _manifest = new IndexManifest();
        private readonly VectorStore _vectors;
        private readonly FakeEmbedder _embedder = new FakeEmbedder();

        public IndexPlannerTests()
        {
            _root = MakeFolder("notes");
            _vectors = VectorStore.Open(Path.Combine(MakeFolder("index"), VectorStore.FileName));
        }

        private static string Doc(params string[] sections)
        {
            return string.Join("", sections.Select(section =>
                "# " + section + "\n" + string.Join(" ", Enumerable.Repeat(section + " 내용", 30)) + "\n"));
        }

        private void Write(string relative, string text)
        {
            string path = Path.Combine(_root, relative.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text, new UTF8Encoding(false));
        }

        private IndexPlan Sync()
        {
            List<WorkspaceFile> files = WorkspaceScanner.ListFiles(_root, null, CancellationToken.None);
            IndexPlan plan = IndexPlanner.Plan(_manifest, files, IndexBuilder.HashFile, 1024 * 1024, CancellationToken.None);
            IndexPlanner.ApplyWithoutEmbedding(_manifest, plan);
            var builder = new IndexBuilder(_embedder.Embed);
            foreach (WorkspaceFile file in plan.ToIndex) builder.IndexAsync(_manifest, _vectors, file, CancellationToken.None).GetAwaiter().GetResult();
            return plan;
        }

        private int EmbeddedBy(Action change)
        {
            change();
            int before = _embedder.Texts;
            Sync();
            return _embedder.Texts - before;
        }

        [Fact]
        public void Adding_files_embeds_their_chunks()
        {
            Write("a.md", Doc("장애", "배포"));
            Write("b.txt", "텍스트 " + string.Join(" ", Enumerable.Repeat("문단", 50)));

            IndexPlan plan = Sync();

            Assert.Equal(2, plan.ToIndex.Count);
            Assert.Equal(3, _embedder.Texts);
            Assert.Equal(2, _manifest.Files.Count);
            Assert.Equal(3, _manifest.ChunkCount);
        }

        [Fact]
        public void Nothing_changed_reads_and_embeds_nothing()
        {
            Write("a.md", Doc("장애"));
            Sync();

            IndexPlan plan = Sync();

            Assert.Equal(1, plan.Unchanged);
            Assert.Equal(0, plan.Hashed);
            Assert.Equal(1, _embedder.Texts);
        }

        [Fact]
        public void Only_the_time_changed_fixes_the_time_without_embedding()
        {
            Write("a.md", Doc("장애"));
            Sync();
            string path = Path.Combine(_root, "a.md");

            int embedded = EmbeddedBy(() => File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(1)));

            Assert.Equal(0, embedded);
            Assert.Equal(File.GetLastWriteTimeUtc(path).Ticks, _manifest.Files["a.md"].Modified);
        }

        [Fact]
        public void Renaming_or_moving_a_file_embeds_nothing()
        {
            Write("a.md", Doc("장애", "배포"));
            Sync();
            var keys = _manifest.Files["a.md"].Chunks.Select(chunk => chunk.Key).ToArray();

            int embedded = EmbeddedBy(() =>
            {
                Directory.CreateDirectory(Path.Combine(_root, "운영"));
                File.Move(Path.Combine(_root, "a.md"), Path.Combine(_root, "운영", "장애 기록.md"));
            });

            Assert.Equal(0, embedded);
            Assert.False(_manifest.Files.ContainsKey("a.md"));
            Assert.Equal(keys, _manifest.Files["운영/장애 기록.md"].Chunks.Select(chunk => chunk.Key).ToArray());
        }

        [Fact]
        public void A_renamed_file_is_paired_without_being_indexed()
        {
            Write("a.md", Doc("장애"));
            Sync();
            File.Move(Path.Combine(_root, "a.md"), Path.Combine(_root, "b.md"));

            IndexPlan plan = Sync();

            Assert.Single(plan.Renamed);
            Assert.Empty(plan.ToIndex);
            Assert.Empty(plan.Removed);
        }

        [Fact]
        public void Copying_a_file_embeds_nothing()
        {
            Write("a.md", Doc("장애", "배포"));
            Sync();

            int embedded = EmbeddedBy(() => File.Copy(Path.Combine(_root, "a.md"), Path.Combine(_root, "a 사본.md")));

            Assert.Equal(0, embedded);
            Assert.Equal(2, _manifest.Files.Count);
        }

        [Fact]
        public void Editing_one_section_embeds_only_that_section()
        {
            Write("a.md", Doc("장애", "배포", "회고"));
            Sync();

            int embedded = EmbeddedBy(() => Write("a.md", Doc("장애", "배포 바뀜", "회고")));

            Assert.Equal(1, embedded);
        }

        [Fact]
        public void Deleting_a_file_removes_it_without_embedding()
        {
            Write("a.md", Doc("장애"));
            Write("b.md", Doc("배포"));
            Sync();

            int embedded = EmbeddedBy(() => File.Delete(Path.Combine(_root, "b.md")));

            Assert.Equal(0, embedded);
            Assert.Equal(new[] { "a.md" }, _manifest.Files.Keys.ToArray());
        }

        [Fact]
        public void Renaming_and_editing_embeds_only_the_edited_section()
        {
            Write("a.md", Doc("장애", "배포", "회고"));
            Sync();

            int embedded = EmbeddedBy(() =>
            {
                File.Delete(Path.Combine(_root, "a.md"));
                Write("b.md", Doc("장애", "배포", "회고 바뀜"));
            });

            Assert.Equal(1, embedded);
            Assert.Equal(new[] { "b.md" }, _manifest.Files.Keys.ToArray());
        }

        [Fact]
        public void A_file_over_the_size_limit_is_skipped()
        {
            Write("big.md", Doc("장애"));
            List<WorkspaceFile> files = WorkspaceScanner.ListFiles(_root, null, CancellationToken.None);

            IndexPlan plan = IndexPlanner.Plan(_manifest, files, IndexBuilder.HashFile, 10, CancellationToken.None);

            Assert.Equal(1, plan.Skipped);
            Assert.Empty(plan.ToIndex);
        }

        [Fact]
        public void A_refused_file_is_recorded_and_tried_again_only_after_it_changes()
        {
            Write("a.md", Doc("장애"));
            _embedder.Throw = new ProviderException(ProviderErrorKind.TooLarge, 400);
            Sync();
            Assert.True(_manifest.Failed.ContainsKey("a.md"));

            _embedder.Throw = null;
            Assert.Equal(0, EmbeddedBy(() => { }));
            Assert.Equal(1, EmbeddedBy(() => Write("a.md", Doc("장애 고침"))));
            Assert.False(_manifest.Failed.ContainsKey("a.md"));
        }

        [Fact]
        public void A_server_that_cannot_be_reached_stops_the_whole_run()
        {
            Write("a.md", Doc("장애"));
            _embedder.Throw = new ProviderException(ProviderErrorKind.Network);

            Assert.Throws<ProviderException>(() => Sync());
            Assert.Empty(_manifest.Files);
            Assert.Empty(_manifest.Failed);
        }

        [Fact]
        public void The_meaning_range_caps_the_number_of_documents()
        {
            for (int i = 0; i < 12; i++) Write("장애" + i + ".md", Doc("장애 복구", "장애 원인"));
            Sync();
            float[] query = FakeEmbedder.Vector("장애 복구 내용");

            Assert.Equal(5, SemanticSearch.Search(_manifest, _vectors, query, SemanticRange.Narrow).Count);
            Assert.Equal(10, SemanticSearch.Search(_manifest, _vectors, query).Count);
            Assert.Equal(12, SemanticSearch.Search(_manifest, _vectors, query, SemanticRange.Wide).Count);
        }

        [Fact]
        public void Only_documents_within_the_gap_from_the_top_score_are_kept()
        {
            Write("장애.md", Doc("장애 복구", "장애 원인"));
            Write("배포.md", Doc("배포 절차"));
            Sync();
            float[] query = FakeEmbedder.Vector("장애 복구 내용");

            List<SemanticHit> all = SemanticSearch.Search(_manifest, _vectors, query, new SemanticRange(2f, 30));
            Assert.Equal(2, all.Count);
            float gap = all[0].Score - all[1].Score;

            // 차이보다 조금 좁으면 2위가 빠지고, 조금 넓으면 남는다.
            Assert.Single(SemanticSearch.Search(_manifest, _vectors, query, new SemanticRange(gap * 0.9f, 30)));
            Assert.Equal(2, SemanticSearch.Search(_manifest, _vectors, query, new SemanticRange(gap * 1.1f, 30)).Count);
        }

        [Theory]
        [InlineData("narrow", 5)]
        [InlineData("normal", 10)]
        [InlineData("wide", 30)]
        [InlineData("", 10)]
        [InlineData("unknown", 10)]
        public void Range_names_map_to_presets(string name, int max)
        {
            Assert.Equal(max, SemanticRange.FromName(name).MaxDocuments);
        }

        [Fact]
        public void Semantic_search_groups_chunks_by_document_and_drops_distant_ones()
        {
            Write("장애.md", Doc("장애 복구", "장애 원인"));
            Write("배포.md", Doc("배포 절차"));
            Write("장애 사본.md", Doc("장애 복구", "장애 원인"));
            Sync();

            List<SemanticHit> hits = SemanticSearch.Search(_manifest, _vectors, FakeEmbedder.Vector("장애 복구 내용"));

            Assert.Equal(new[] { "장애 사본.md", "장애.md" }, hits.Select(hit => hit.Path).OrderBy(path => path, StringComparer.Ordinal).ToArray());
            Assert.All(hits, hit => Assert.Equal("장애 복구", hit.Chunk.Heading));
        }
    }

    /// <summary>Design Ref: workspace-search §7 - 임베딩 서버. 가짜 서버로만 시험한다.</summary>
    public class EmbeddingClientTests
    {
        private sealed class Server : HttpMessageHandler
        {
            public readonly List<string> Urls = new List<string>();
            public readonly List<string> Bodies = new List<string>();
            public readonly List<string> Auth = new List<string>();
            public Func<string, HttpResponseMessage> Reply;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
            {
                Urls.Add(request.RequestUri.ToString());
                Bodies.Add(request.Content == null ? null : await request.Content.ReadAsStringAsync());
                Auth.Add(request.Headers.Authorization == null ? null : request.Headers.Authorization.ToString());
                return Reply(request.RequestUri.AbsolutePath);
            }
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string body)
        {
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }

        private static EmbeddingClient Client(Server server, string key = null)
        {
            var sender = new HttpSender(server, (time, cancellation) => Task.CompletedTask);
            return new EmbeddingClient(sender, "http://localhost:11434/v1/", "bge-m3", key);
        }

        [Fact]
        public async Task Embeddings_come_back_in_input_order()
        {
            var server = new Server
            {
                Reply = path => Json(HttpStatusCode.OK,
                    "{\"data\":[{\"index\":1,\"embedding\":[0,1]},{\"index\":0,\"embedding\":[1,0]}]}"),
            };

            float[][] vectors = await Client(server, "k").EmbedAsync(new[] { "가", "나" }, CancellationToken.None);

            Assert.Equal(new[] { 1f, 0f }, vectors[0]);
            Assert.Equal(new[] { 0f, 1f }, vectors[1]);
            Assert.Equal("http://localhost:11434/v1/embeddings", server.Urls[0]);
            JObject body = JObject.Parse(server.Bodies[0]);
            Assert.Equal("bge-m3", (string)body["model"]);
            Assert.Equal(new[] { "가", "나" }, body["input"].Values<string>().ToArray());
            Assert.Equal("Bearer k", server.Auth[0]);
        }

        [Theory]
        [InlineData(404, "{\"error\":\"model \\\"x\\\" not found, try pulling it first\"}", ProviderErrorKind.ModelNotFound)]
        [InlineData(400, "{\"error\":{\"message\":\"\\\"bge-m3\\\" does not support chat\"}}", ProviderErrorKind.InvalidRequest)]
        [InlineData(401, "{}", ProviderErrorKind.Auth)]
        [InlineData(400, "{\"error\":\"input exceeds the context length\"}", ProviderErrorKind.TooLarge)]
        public async Task Errors_are_classified(int status, string body, ProviderErrorKind kind)
        {
            var server = new Server { Reply = path => Json((HttpStatusCode)status, body) };

            ProviderException error = await Assert.ThrowsAsync<ProviderException>(
                () => Client(server).EmbedAsync(new[] { "가" }, CancellationToken.None));

            Assert.Equal(kind, error.Kind);
        }

        [Fact]
        public async Task Ollama_lists_only_embedding_models()
        {
            var server = new Server
            {
                Reply = path => path == "/api/tags"
                    ? Json(HttpStatusCode.OK, "{\"models\":[{\"name\":\"qwen3:8b\",\"capabilities\":[\"completion\"]},{\"name\":\"bge-m3:latest\",\"capabilities\":[\"embedding\"]}]}")
                    : Json(HttpStatusCode.NotFound, "{}"),
            };

            IReadOnlyList<EmbeddingModelInfo> models = await Client(server).ListModelsAsync(CancellationToken.None);

            Assert.Equal(new[] { "bge-m3:latest" }, models.Select(model => model.Name).ToArray());
            Assert.True(models[0].IsEmbedding);
            Assert.Equal("http://localhost:11434/api/tags", server.Urls[0]);
        }

        [Fact]
        public async Task Other_servers_list_every_model_without_knowing_the_kind()
        {
            var server = new Server
            {
                Reply = path => path == "/v1/models"
                    ? Json(HttpStatusCode.OK, "{\"data\":[{\"id\":\"text-embedding-3-small\"},{\"id\":\"gpt-x\"}]}")
                    : Json(HttpStatusCode.NotFound, "not here"),
            };

            IReadOnlyList<EmbeddingModelInfo> models = await Client(server).ListModelsAsync(CancellationToken.None);

            Assert.Equal(new[] { "gpt-x", "text-embedding-3-small" }, models.Select(model => model.Name).ToArray());
            Assert.All(models, model => Assert.Null(model.IsEmbedding));
            Assert.True(EmbeddingClient.LooksLikeEmbeddingModel("text-embedding-3-small"));
            Assert.False(EmbeddingClient.LooksLikeEmbeddingModel("gpt-x"));
        }

        [Theory]
        [InlineData("http://localhost:11434/v1", true)]
        [InlineData("http://127.0.0.1:1234/v1", true)]
        [InlineData("http://[::1]:11434/v1", true)]
        [InlineData("https://api.openai.com/v1", false)]
        [InlineData("http://192.168.0.5:11434/v1", false)]
        [InlineData("not a url", false)]
        public void Local_addresses_are_recognized(string url, bool local)
        {
            Assert.Equal(local, EmbeddingClient.IsLocal(url));
        }

        [Fact]
        public void Query_prefixes_follow_the_model()
        {
            Assert.Equal("", EmbeddingClient.QueryPrefix("bge-m3"));
            Assert.StartsWith("task: search result", EmbeddingClient.QueryPrefix("embeddinggemma:300m"));
            Assert.StartsWith("Instruct:", EmbeddingClient.QueryPrefix("qwen3-embedding:0.6b"));
        }
    }
}
