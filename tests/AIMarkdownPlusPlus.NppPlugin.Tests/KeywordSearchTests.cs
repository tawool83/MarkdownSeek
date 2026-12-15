using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using AIMarkdownPlusPlus.Core.Search;
using AIMarkdownPlusPlus.Core.Workspace;
using Xunit;

namespace AIMarkdownPlusPlus.NppPlugin.Tests
{
    /// <summary>Design Ref: workspace-search §4 - 검색어 해석.</summary>
    public class KeywordQueryTests
    {
        [Fact]
        public void Words_are_split_on_spaces_and_quotes_make_a_phrase()
        {
            Assert.Equal(new[] { "장애", "대응 절차", "DB" }, KeywordQuery.Parse("  장애 \"대응   절차\" DB ").Terms);
        }

        [Fact]
        public void Repeated_words_count_once_regardless_of_case()
        {
            Assert.Equal(new[] { "Index" }, KeywordQuery.Parse("Index index INDEX").Terms);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("a")]
        [InlineData("장")]
        [InlineData("\"\"")]
        public void Too_short_is_not_searched(string text)
        {
            Assert.False(KeywordQuery.Parse(text).IsSearchable);
        }

        [Fact]
        public void Two_letters_are_enough()
        {
            Assert.True(KeywordQuery.Parse("장애").IsSearchable);
            Assert.True(KeywordQuery.Parse("a b").IsSearchable);
        }

        [Fact]
        public void An_unclosed_quote_still_makes_a_phrase()
        {
            Assert.Equal(new[] { "x", "y z" }, KeywordQuery.Parse("x \"y z").Terms);
        }
    }

    /// <summary>Design Ref: workspace-search §4 - 단어 검색.</summary>
    public sealed class KeywordSearchTests : TempFolderTests
    {
        private readonly string _root;

        public KeywordSearchTests()
        {
            _root = MakeFolder("notes");
        }

        private void Write(string relative, string text, DateTime? time = null)
        {
            string path = Path.Combine(_root, relative.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text, new UTF8Encoding(false));
            if (time.HasValue) File.SetLastWriteTimeUtc(path, time.Value);
        }

        private KeywordResult Search(string text, int max = KeywordSearch.DefaultMaxResults)
        {
            List<WorkspaceFile> files = WorkspaceScanner.ListFiles(_root, SearchFileTypes.DefaultTypes, CancellationToken.None);
            var cache = new TextCache();
            return KeywordSearch.Search(files, KeywordQuery.Parse(text), cache.Get, CancellationToken.None, max);
        }

        [Fact]
        public void All_words_must_be_somewhere_in_the_name_or_the_text()
        {
            Write("a.md", "DB 장애가 났다.\n복구했다.\n");
            Write("b.md", "장애만 있다.\n");
            Write("db/c.md", "장애 기록\n");   // DB는 폴더 이름에 있다

            string[] found = Search("장애 db").Hits.Select(hit => hit.File.RelativePath).OrderBy(path => path).ToArray();

            Assert.Equal(new[] { "a.md", "db/c.md" }, found);
        }

        [Fact]
        public void A_phrase_must_appear_as_written()
        {
            Write("a.md", "대응 절차를 따른다.\n");
            Write("b.md", "절차와 대응\n");

            Assert.Equal(new[] { "a.md" }, Search("\"대응 절차\"").Hits.Select(hit => hit.File.RelativePath).ToArray());
        }

        [Fact]
        public void The_file_name_ranks_above_headings_and_headings_above_the_body()
        {
            DateTime same = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            Write("body.md", "본문에 장애가 있다.\n", same);
            Write("heading.md", "# 장애 대응\n내용\n", same);
            Write("장애-기록.md", "내용\n", same);

            Assert.Equal(new[] { "장애-기록.md", "heading.md", "body.md" },
                Search("장애").Hits.Select(hit => hit.File.RelativePath).ToArray());
        }

        [Fact]
        public void Ties_go_to_the_most_recently_changed()
        {
            Write("old.md", "장애\n", new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            Write("new.md", "장애\n", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

            Assert.Equal("new.md", Search("장애").Hits[0].File.RelativePath);
        }

        [Fact]
        public void At_most_three_lines_are_shown_with_line_numbers_and_marks()
        {
            Write("a.md", "첫 줄\n장애 하나\n둘째 장애와 또 장애\n없음\n장애 셋\n장애 넷\n");

            KeywordHit hit = Search("장애").Hits.Single();

            Assert.Equal(new[] { 2, 3, 5 }, hit.Lines.Select(line => line.Line).ToArray());
            Assert.Equal(5, hit.Matches);
            SearchLine second = hit.Lines[1];
            Assert.Equal("둘째 장애와 또 장애", second.Text);
            Assert.Equal(new[] { 3, 9 }, second.Marks.Select(mark => mark.Start).ToArray());
            Assert.All(second.Marks, mark => Assert.Equal("장애", second.Text.Substring(mark.Start, mark.Length)));
        }

        [Fact]
        public void Matching_ignores_case_and_marks_the_text_as_written()
        {
            Write("a.md", "Index Tuning\n");

            SearchLine line = Search("index").Hits.Single().Lines.Single();

            Assert.Equal("Index", line.Text.Substring(line.Marks[0].Start, line.Marks[0].Length));
        }

        [Fact]
        public void A_long_line_is_cut_so_the_first_mark_shows()
        {
            string line = new string('가', 300) + " 장애 " + new string('나', 300);
            SearchLine snippet = KeywordSearch.Snippet(7, line, new[] { new TextMark(301, 2) }, 120);

            Assert.StartsWith("…", snippet.Text);
            Assert.EndsWith("…", snippet.Text);
            Assert.True(snippet.Text.Length <= 122);
            Assert.Equal("장애", snippet.Text.Substring(snippet.Marks[0].Start, snippet.Marks[0].Length));
        }

        [Fact]
        public void Other_extensions_hidden_files_and_dot_folders_are_not_searched()
        {
            Write("a.md", "장애\n");
            Write("b.csv", "장애\n");
            Write(".git/c.md", "장애\n");
            Write("d.md", "장애\n");
            File.SetAttributes(Path.Combine(_root, "d.md"), FileAttributes.Hidden);

            Assert.Equal(new[] { "a.md" }, Search("장애").Hits.Select(hit => hit.File.RelativePath).ToArray());
        }

        [Fact]
        public void Results_are_capped_but_the_total_is_kept()
        {
            for (int i = 0; i < 5; i++) Write("n" + i + ".md", "장애\n");

            KeywordResult result = Search("장애", max: 2);

            Assert.Equal(2, result.Hits.Count);
            Assert.Equal(5, result.Total);
        }

        [Fact]
        public void The_folder_and_name_of_a_file_come_from_its_relative_path()
        {
            Write("운영/2026/장애.md", "x\n");

            WorkspaceFile file = WorkspaceScanner.ListFiles(_root, null, CancellationToken.None).Single();

            Assert.Equal("운영/2026/장애.md", file.RelativePath);
            Assert.Equal("운영/2026/", file.Folder);
            Assert.Equal("장애.md", file.Name);
            Assert.Equal(Path.Combine(_root, "운영", "2026", "장애.md"), file.FullPath);
        }

        [Fact]
        public void Cancelling_stops_the_search()
        {
            Write("a.md", "장애\n");
            var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            List<WorkspaceFile> files = WorkspaceScanner.ListFiles(_root, null, CancellationToken.None);

            Assert.ThrowsAny<OperationCanceledException>(
                () => KeywordSearch.Search(files, KeywordQuery.Parse("장애"), file => "장애", cancellation.Token));
        }
    }

    /// <summary>Design Ref: workspace-search §4 - 파일 내용 캐시.</summary>
    public sealed class TextCacheTests : TempFolderTests
    {
        [Fact]
        public void A_file_is_read_again_only_when_its_size_or_time_changes()
        {
            string folder = MakeFolder("cache");
            string path = Path.Combine(folder, "a.md");
            File.WriteAllText(path, "처음");
            var cache = new TextCache();
            DateTime time = File.GetLastWriteTimeUtc(path);
            long size = new FileInfo(path).Length;

            Assert.Equal("처음", cache.Get(path, size, time));
            File.WriteAllText(path, "나중");
            // 목록의 크기와 시각이 같으면 캐시를 믿는다(감시가 Invalidate로 알려 준다).
            Assert.Equal("처음", cache.Get(path, size, time));
            Assert.Equal("나중", cache.Get(path, size, time.AddSeconds(1)));

            cache.Invalidate(path);
            Assert.Equal(0, cache.Count);
        }

        [Fact]
        public void A_missing_file_reads_as_null()
        {
            Assert.Null(new TextCache().Get(Path.Combine(Temp, "none.md"), 1, DateTime.UtcNow));
        }

        [Fact]
        public void Old_entries_are_dropped_past_the_limit()
        {
            string folder = MakeFolder("limit");
            var cache = new TextCache(maxChars: 100);
            for (int i = 0; i < 10; i++)
            {
                string path = Path.Combine(folder, i + ".md");
                File.WriteAllText(path, new string('x', 20));
                cache.Get(path, 20, File.GetLastWriteTimeUtc(path));
            }

            Assert.True(cache.Count <= 5);
        }
    }
}
