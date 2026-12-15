using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MarkdownSeek.Core.Indexing;
using MarkdownSeek.Core.Providers;
using System.IO;
using System.Linq;
using System.Text;
using MarkdownSeek.Core.Search;
using MarkdownSeek.Core.Workspace;
using MarkdownSeek.Infrastructure.Modules;
using MarkdownSeek.Infrastructure.Settings;
using MarkdownSeek.Search;
using Newtonsoft.Json.Linq;
using Xunit;
using W = MarkdownSeek.NppPlugin.Tests.WorkspaceControllerTests;

namespace MarkdownSeek.NppPlugin.Tests
{
    /// <summary>검색어 → 결과, 결과 열기. Design Ref: workspace-search §4, §10</summary>
    public sealed class SearchControllerTests : TempFolderTests
    {
        private readonly List<string> _events = new List<string>();
        private readonly W.FakeHost _host = new W.FakeHost();
        private readonly W.FakeDialogs _dialogs = new W.FakeDialogs();
        private readonly W.FakeWeb _web;
        private readonly JsonSettingsStore _settings;
        private readonly string _root;
        private WorkspacePath _workspace;

        public SearchControllerTests()
        {
            _web = new W.FakeWeb(_events);
            _settings = new JsonSettingsStore(MakeFolder("config"));
            _root = MakeFolder("notes");
            File.WriteAllText(Path.Combine(_root, "장애.md"), "# 장애 대응\n첫 단계\n", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(_root, "other.md"), "다른 글\n", new UTF8Encoding(false));
            string reason;
            Assert.True(WorkspacePath.TryCreate(_root, out _workspace, out reason));
        }

        private SearchController NewController()
        {
            var context = new ModuleContext(
                _host, new W.FakeEditor(), _web, new W.FakePage(), _settings, new W.FakeClipboard(), _dialogs, new W.FakeUi());
            return new SearchController(context, () => _workspace, new TextCache(), action => action());
        }

        [Fact]
        public void A_query_posts_keyword_results_with_relative_paths()
        {
            NewController().Query("장애", 7);

            JObject results = _web.Last("search.results");
            Assert.Equal(7, (int)results["id"]);
            Assert.Equal("keyword", (string)results["phase"]);
            Assert.Equal(1, (int)results["total"]);
            JToken item = results["items"].Single();
            Assert.Equal("장애.md", (string)item["path"]);
            Assert.Equal("", (string)item["folder"]);
            Assert.Equal(new[] { "keyword" }, item["kinds"].Values<string>().ToArray());
            Assert.Equal(1, (int)item["lines"][0]["line"]);
            Assert.Equal(new[] { 2, 2 }, item["lines"][0]["marks"][0].Values<int>().ToArray());
        }

        [Fact]
        public void A_short_query_or_no_work_folder_gives_an_empty_list()
        {
            SearchController controller = NewController();
            controller.Query("장", 1);
            Assert.Empty(_web.Last("search.results")["items"]);

            _workspace = null;
            controller.Query("장애", 2);
            Assert.Empty(_web.Last("search.results")["items"]);
        }

        [Fact]
        public void A_result_opens_at_its_line()
        {
            NewController().Open("장애.md", 2);

            Assert.Equal(new[] { Path.Combine(_root, "장애.md") + ":2" }, _host.OpenedFiles);
        }

        [Theory]
        [InlineData("..\\secret.md")]
        [InlineData("C:\\Windows\\win.ini")]
        [InlineData("\\\\server\\share\\a.md")]
        [InlineData("")]
        public void A_path_outside_the_work_folder_is_not_opened(string path)
        {
            NewController().Open(path, 1);

            Assert.Empty(_host.OpenedFiles);
        }

        [Fact]
        public void A_new_file_shows_up_after_the_list_is_invalidated()
        {
            SearchController controller = NewController();
            controller.Query("새글", 1);
            Assert.Empty(_web.Last("search.results")["items"]);

            File.WriteAllText(Path.Combine(_root, "새글.md"), "x");
            controller.InvalidateFiles();
            controller.Query("새글", 2);

            Assert.Single(_web.Last("search.results")["items"]);
        }

        private static Task<List<SemanticHit>> Hits(params SemanticHit[] hits)
        {
            return Task.FromResult(hits.ToList());
        }

        [Fact]
        public void Meaning_results_are_merged_after_the_word_results()
        {
            File.WriteAllText(Path.Combine(_root, "운영.md"), "# 운영\n\n서버가 멈추면 먼저 로그를 본다.\n", new UTF8Encoding(false));
            SearchController controller = NewController();
            controller.Semantic = (text, scored, cancellation) => Hits(
                new SemanticHit("운영.md", 0.9f, new IndexedChunk { Key = "k", Start = 1, End = 3, Heading = "운영" }),
                new SemanticHit("장애.md", 0.8f, new IndexedChunk { Key = "j", Start = 1, End = 2, Heading = "장애 대응" }));

            controller.Query("장애", 3);

            List<JObject> results = _web.Posts.Where(post => post.Key == "search.results").Select(post => post.Value).ToList();
            Assert.Equal(new[] { "keyword", "merged" }, results.Select(result => (string)result["phase"]).ToArray());
            Assert.True((bool)results[0]["pending"]);
            Assert.False((bool)results[1]["pending"]);

            JObject merged = results[1];
            Assert.Equal(2, (int)merged["total"]);
            JToken[] items = merged["items"].ToArray();
            // 뜻 유사도 내림차순. 유사도가 결과마다 붙는다.
            Assert.Equal("운영.md", (string)items[0]["path"]);
            Assert.Equal(0.9, (double)items[0]["similarity"], 3);
            Assert.Equal(new[] { "semantic" }, items[0]["kinds"].Values<string>().ToArray());
            Assert.Equal("운영", (string)items[0]["heading"]);
            Assert.Equal(3, (int)items[0]["excerpt"]["line"]);
            Assert.Equal("서버가 멈추면 먼저 로그를 본다.", (string)items[0]["excerpt"]["text"]);
            Assert.Equal("장애.md", (string)items[1]["path"]);
            Assert.Equal(0.8, (double)items[1]["similarity"], 3);
            Assert.Equal(new[] { "keyword", "semantic" }, items[1]["kinds"].Values<string>().ToArray());
        }

        [Fact]
        public void Word_results_outside_the_meaning_range_still_get_a_similarity_and_are_sorted_by_it()
        {
            File.WriteAllText(Path.Combine(_root, "운영.md"), "# 운영\n\n장애가 나면 로그를 본다.\n", new UTF8Encoding(false));
            SearchController controller = NewController();
            List<string> asked = null;
            controller.Semantic = (text, scored, cancellation) =>
            {
                asked = scored.ToList();
                return Hits(
                    new SemanticHit("운영.md", 0.7f, new IndexedChunk { Key = "k", Start = 1, End = 3 }),
                    new SemanticHit("장애.md", 0.4f, new IndexedChunk { Key = "j", Start = 1, End = 2 }, inRange: false));
            };

            controller.Query("장애", 1);

            Assert.Contains("장애.md", asked);
            JToken[] items = _web.Last("search.results")["items"].ToArray();
            Assert.Equal(new[] { "운영.md", "장애.md" }, items.Select(item => (string)item["path"]).ToArray());
            // 범위 밖이면 "뜻" 표시는 없지만 유사도는 있다.
            Assert.Equal(new[] { "keyword" }, items[1]["kinds"].Values<string>().ToArray());
            Assert.Equal(0.4, (double)items[1]["similarity"], 3);
            Assert.Equal(2, (int)_web.Last("search.results")["total"]);
        }

        [Fact]
        public void Word_results_have_no_similarity_before_the_meaning_search()
        {
            NewController().Query("장애", 1);

            Assert.Equal(JTokenType.Null, _web.Last("search.results")["items"][0]["similarity"].Type);
        }

        [Fact]
        public void Without_an_index_only_word_results_are_sent()
        {
            SearchController controller = NewController();
            controller.Semantic = (text, scored, cancellation) => Task.FromResult<List<SemanticHit>>(null);
            controller.SemanticReady = () => false;

            controller.Query("장애", 1);

            Assert.Equal(1, _web.Count("search.results"));
            Assert.False((bool)_web.Last("search.results")["pending"]);
        }

        [Fact]
        public void A_failed_meaning_search_keeps_the_word_results()
        {
            SearchController controller = NewController();
            controller.Semantic = (text, scored, cancellation) => { throw new ProviderException(ProviderErrorKind.Network); };

            controller.Query("장애", 1);

            JObject last = _web.Last("search.results");
            Assert.Equal("merged", (string)last["phase"]);
            Assert.Single(last["items"]);
            Assert.False(string.IsNullOrEmpty((string)last["note"]));
        }

        [Fact]
        public void Files_that_are_gone_are_left_out_of_meaning_results()
        {
            SearchController controller = NewController();
            controller.Semantic = (text, scored, cancellation) => Hits(new SemanticHit("지운 파일.md", 0.9f, new IndexedChunk { Start = 1, End = 1 }));

            controller.Query("장애", 1);

            Assert.DoesNotContain("지운 파일.md", _web.Last("search.results").ToString());
        }

        [Fact]
        public void The_range_picked_in_the_search_panel_is_saved_and_sent_back()
        {
            var module = new SearchModule();
            module.Initialize(new ModuleContext(
                _host, new W.FakeEditor(), _web, new W.FakePage(), _settings, new W.FakeClipboard(), _dialogs, new W.FakeUi()));
            _settings.Changed += module.OnSettingsChanged;

            _web.Send("search.setRange", new { range = "narrow" });

            Assert.Equal("narrow", _settings.Current.SemanticRange);
            Assert.Equal("narrow", (string)_web.Last("search.range")["value"]);
            // 색인이 없으면(뜻 검색을 못 하면) 선택 칸을 숨긴다.
            Assert.False((bool)_web.Last("search.range")["available"]);

            // 직접 지정 값은 웹에서 바꾸지 않는다(설정 창에서만).
            _web.Send("search.setRange", new { range = "custom" });
            Assert.Equal("narrow", _settings.Current.SemanticRange);
        }

        [Fact]
        public void The_web_page_never_gets_full_paths()
        {
            NewController().Query("장애", 1);

            Assert.DoesNotContain(_root, _web.Last("search.results").ToString());
        }
    }
}
