using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using AIMarkdownPlusPlus.Core.Indexing;
using AIMarkdownPlusPlus.Core.Providers;
using AIMarkdownPlusPlus.Core.Workspace;
using Xunit;

namespace AIMarkdownPlusPlus.NppPlugin.Tests
{
    /// <summary>Design Ref: workspace-search §8 - 색인 작업. 일꾼 스레드 없이 RunUntilIdle로 돌린다.</summary>
    public sealed class IndexServiceTests : TempFolderTests
    {
        private readonly string _root;
        private readonly string _other;
        private readonly string _indexRoot;
        private readonly FakeEmbedder _embedder = new FakeEmbedder();
        private readonly List<IndexService> _services = new List<IndexService>();

        public IndexServiceTests()
        {
            _root = MakeFolder("notes");
            _other = MakeFolder("other");
            _indexRoot = MakeFolder("index");
        }

        private static string Doc(string topic)
        {
            return "# " + topic + "\n" + string.Join(" ", Enumerable.Repeat(topic + " 내용", 30)) + "\n";
        }

        private string Write(string root, string relative, string text)
        {
            string path = Path.Combine(root, relative.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text, new UTF8Encoding(false));
            return path;
        }

        private static IndexOptions Options(string model = "bge-m3", bool enabled = true)
        {
            return new IndexOptions { Enabled = enabled, BaseUrl = "http://localhost:11434/v1", Model = model, MaxFileBytes = 1024 * 1024, Extensions = "md, txt" };
        }

        private static WorkspacePath Workspace(string root)
        {
            WorkspacePath workspace;
            string reason;
            Assert.True(WorkspacePath.TryCreate(root, out workspace, out reason), reason);
            return workspace;
        }

        private IndexService Start(string root = null, IndexOptions options = null)
        {
            var service = new IndexService(_indexRoot, ignored => _embedder.Embed, startThread: false) { RetryWaitMs = 1 };
            _services.Add(service);
            service.Configure(options ?? Options());
            service.SetWorkspace(Workspace(root ?? _root), continuePrevious: false);
            service.RunUntilIdle();
            return service;
        }

        private static List<SemanticHit> Search(IndexService service, string query)
        {
            return service.SearchAsync(query, CancellationToken.None).GetAwaiter().GetResult();
        }

        protected override void BeforeDelete()
        {
            foreach (IndexService service in _services) service.Dispose();
        }

        [Fact]
        public void Indexes_the_folder_and_finds_documents_by_meaning()
        {
            Write(_root, "장애.md", Doc("장애"));
            Write(_root, "배포.md", Doc("배포"));

            IndexService service = Start();

            IndexSnapshot state = service.Current;
            Assert.Equal("done", state.Status);
            Assert.Equal(2, state.IndexedFiles);
            Assert.Equal(2, state.Done);
            Assert.True(state.Searchable);

            List<SemanticHit> hits = Search(service, "장애 내용");
            Assert.Equal("장애.md", hits[0].Path);
        }

        [Fact]
        public void A_restart_reuses_the_stored_index_without_embedding()
        {
            Write(_root, "장애.md", Doc("장애"));
            Start().Dispose();
            int before = _embedder.Texts;

            IndexService again = Start();

            Assert.Equal(before, _embedder.Texts);
            Assert.Equal("done", again.Current.Status);
            Assert.Equal(1, again.Current.IndexedFiles);
        }

        [Fact]
        public void A_rename_moves_the_entry_without_embedding_again()
        {
            string old = Write(_root, "장애.md", Doc("장애"));
            IndexService service = Start();
            int before = _embedder.Texts;

            string renamed = Path.Combine(_root, "운영", "장애 대응.md");
            Directory.CreateDirectory(Path.GetDirectoryName(renamed));
            File.Move(old, renamed);
            service.Renamed(old, renamed);
            service.RunUntilIdle();

            Assert.Equal(before, _embedder.Texts);
            Assert.Equal("운영/장애 대응.md", Search(service, "장애 내용")[0].Path);
        }

        [Fact]
        public void A_folder_rename_moves_every_file_inside()
        {
            Write(_root, "운영/장애.md", Doc("장애"));
            Write(_root, "운영/배포.md", Doc("배포"));
            IndexService service = Start();
            int before = _embedder.Texts;

            string oldFolder = Path.Combine(_root, "운영");
            string newFolder = Path.Combine(_root, "운영 문서");
            Directory.Move(oldFolder, newFolder);
            service.Renamed(oldFolder, newFolder);
            service.RunUntilIdle();

            Assert.Equal(before, _embedder.Texts);
            Assert.NotNull(service.Lookup("운영 문서/장애.md"));
            Assert.NotNull(service.Lookup("운영 문서/배포.md"));
            Assert.Null(service.Lookup("운영/장애.md"));
        }

        [Fact]
        public void Added_and_deleted_files_follow_the_watcher()
        {
            Write(_root, "장애.md", Doc("장애"));
            IndexService service = Start();

            string added = Write(_root, "배포.md", Doc("배포"));
            service.FilesChanged(new[] { added });
            service.RunUntilIdle();
            Assert.NotNull(service.Lookup("배포.md"));
            Assert.Equal(2, service.Current.IndexedFiles);

            string removed = Path.Combine(_root, "장애.md");
            File.Delete(removed);
            service.FilesChanged(new[] { removed });
            service.RunUntilIdle();
            Assert.Null(service.Lookup("장애.md"));
            Assert.Equal(1, service.Current.IndexedFiles);
            Assert.DoesNotContain(Search(service, "장애 내용"), hit => hit.Path == "장애.md");
        }

        [Fact]
        public void Files_that_are_not_searched_are_left_out()
        {
            Write(_root, "장애.md", Doc("장애"));
            IndexService service = Start();

            string image = Write(_root, "그림.png", "not a document");
            service.FilesChanged(new[] { image });
            service.RunUntilIdle();

            Assert.Equal(1, service.Current.IndexedFiles);
            Assert.Null(service.Lookup("그림.png"));
        }

        [Fact]
        public void A_different_model_stops_meaning_search_until_rebuilt()
        {
            Write(_root, "장애.md", Doc("장애"));
            Start().Dispose();

            IndexService service = Start(options: Options("nomic-embed-text"));
            Assert.Equal("modelChanged", service.Current.Status);
            Assert.Equal("bge-m3", service.Current.IndexModel);
            Assert.Null(Search(service, "장애"));

            service.Command("rebuild");
            service.RunUntilIdle();
            Assert.Equal("done", service.Current.Status);
            Assert.Equal("nomic-embed-text", service.Current.IndexModel);
            Assert.NotNull(Search(service, "장애"));
        }

        [Fact]
        public void The_latest_tag_is_the_same_model()
        {
            Write(_root, "장애.md", Doc("장애"));
            Start().Dispose();

            IndexService service = Start(options: Options("bge-m3:latest"));
            Assert.Equal("done", service.Current.Status);
        }

        [Fact]
        public void A_server_error_stops_and_retry_continues()
        {
            Write(_root, "장애.md", Doc("장애"));
            _embedder.Throw = new ProviderException(ProviderErrorKind.Auth, 401);

            IndexService service = Start();
            Assert.Equal("error", service.Current.Status);
            Assert.False(string.IsNullOrEmpty(service.Current.Error));

            _embedder.Throw = null;
            service.Command("retry");
            service.RunUntilIdle();
            Assert.Equal("done", service.Current.Status);
            Assert.Equal(1, service.Current.IndexedFiles);
        }

        [Fact]
        public void An_unreachable_server_is_tried_once_more_before_stopping()
        {
            Write(_root, "장애.md", Doc("장애"));
            _embedder.Throw = new ProviderException(ProviderErrorKind.Network);

            IndexService service = Start();

            Assert.Equal("error", service.Current.Status);
            Assert.Equal(2, _embedder.Calls);
        }

        [Fact]
        public void Pause_holds_the_work_and_resume_finishes_it()
        {
            Write(_root, "장애.md", Doc("장애"));
            var service = new IndexService(_indexRoot, ignored => _embedder.Embed, startThread: false);
            _services.Add(service);
            service.Configure(Options());
            service.Command("pause");
            service.SetWorkspace(Workspace(_root), false);
            service.RunUntilIdle();
            Assert.Equal(0, _embedder.Calls);
            Assert.Equal("paused", service.Current.Status);
            Assert.True(service.IsBusy);

            service.Command("resume");
            service.RunUntilIdle();
            Assert.Equal("done", service.Current.Status);
            Assert.False(service.IsBusy);
        }

        [Fact]
        public void The_previous_folder_can_be_finished_after_a_change()
        {
            Write(_root, "장애.md", Doc("장애"));
            Write(_other, "배포.md", Doc("배포"));
            var service = new IndexService(_indexRoot, ignored => _embedder.Embed, startThread: false);
            _services.Add(service);
            service.Configure(Options());
            service.Command("pause");
            service.SetWorkspace(Workspace(_root), false);
            service.RunUntilIdle();

            service.SetWorkspace(Workspace(_other), continuePrevious: true);
            service.Command("resume");
            service.RunUntilIdle();

            Assert.Equal("other", service.Current.Folder);
            Assert.NotNull(service.Lookup("배포.md"));
            var previous = IndexManifest.Load(Path.Combine(_indexRoot, ChunkKey.FolderName(Workspace(_root).Root), IndexManifest.FileName));
            Assert.True(previous.Files.ContainsKey("장애.md"));
        }

        [Fact]
        public void Stopping_on_a_change_leaves_the_previous_folder_alone()
        {
            Write(_root, "장애.md", Doc("장애"));
            Write(_other, "배포.md", Doc("배포"));
            var service = new IndexService(_indexRoot, ignored => _embedder.Embed, startThread: false);
            _services.Add(service);
            service.Configure(Options());
            service.Command("pause");
            service.SetWorkspace(Workspace(_root), false);
            service.RunUntilIdle();

            service.SetWorkspace(Workspace(_other), continuePrevious: false);
            service.Command("resume");
            service.RunUntilIdle();

            Assert.Equal(1, _embedder.Texts);
            Assert.False(File.Exists(Path.Combine(_indexRoot, ChunkKey.FolderName(Workspace(_root).Root), IndexManifest.FileName)));
        }

        [Fact]
        public void Query_vectors_are_remembered()
        {
            Write(_root, "장애.md", Doc("장애"));
            IndexService service = Start();
            int before = _embedder.Calls;

            Search(service, "장애 대응");
            Search(service, "장애 대응");

            Assert.Equal(before + 1, _embedder.Calls);
        }

        [Fact]
        public void Turned_off_means_no_work_and_no_meaning_search()
        {
            Write(_root, "장애.md", Doc("장애"));
            IndexService service = Start(options: Options(enabled: false));

            Assert.Equal("off", service.Current.Status);
            Assert.Equal(0, _embedder.Calls);
            Assert.Null(Search(service, "장애"));
        }

        [Fact]
        public void Files_over_the_size_limit_are_skipped()
        {
            Write(_root, "장애.md", Doc("장애"));
            Write(_root, "큰 파일.md", new string('가', 5000));
            IndexOptions options = Options();
            options.MaxFileBytes = 2048;

            IndexService service = Start(options: options);

            Assert.Equal(1, service.Current.IndexedFiles);
            Assert.Equal(1, service.Current.Skipped);
        }
    }

    /// <summary>Design Ref: workspace-search §8.2 - 폴더 감시.</summary>
    public sealed class FolderWatcherTests : TempFolderTests
    {
        [Fact]
        public void Changes_are_collected_and_renames_come_at_once()
        {
            string root = MakeFolder("watched");
            var changed = new List<string>();
            var renamed = new List<string>();
            var gotRename = new ManualResetEventSlim();
            var gotChange = new ManualResetEventSlim();
            using (var watcher = new FolderWatcher(root, delayMs: 100))
            {
                watcher.Changed += paths =>
                {
                    lock (changed) changed.AddRange(paths);
                    gotChange.Set();
                };
                watcher.Renamed += (oldPath, newPath) =>
                {
                    lock (renamed) renamed.Add(Path.GetFileName(oldPath) + ">" + Path.GetFileName(newPath));
                    gotRename.Set();
                };
                watcher.Start();

                string file = Path.Combine(root, "a.md");
                File.WriteAllText(file, "hello");
                Assert.True(gotChange.Wait(5000), "변경 알림이 오지 않았습니다.");

                File.Move(file, Path.Combine(root, "b.md"));
                Assert.True(gotRename.Wait(5000), "이름 변경 알림이 오지 않았습니다.");

                Directory.CreateDirectory(Path.Combine(root, ".git"));
                File.WriteAllText(Path.Combine(root, ".git", "HEAD"), "x");
                Thread.Sleep(400);
                watcher.Flush();
            }

            lock (changed)
            {
                Assert.Contains(changed, path => Path.GetFileName(path) == "a.md");
                Assert.DoesNotContain(changed, path => path.Contains("\\.git"));
            }
            lock (renamed) Assert.Contains("a.md>b.md", renamed);
        }
    }
}
