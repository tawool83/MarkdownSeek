using System;
using System.Collections.Generic;
using System.Linq;
using AIMarkdownPlusPlus.Core.Indexing;
using AIMarkdownPlusPlus.Core.Search;
using AIMarkdownPlusPlus.Core.Workspace;
using Xunit;

namespace AIMarkdownPlusPlus.NppPlugin.Tests
{
    /// <summary>Design Ref: workspace-search §11 - 단어 결과와 뜻 결과 합치기.</summary>
    public class ResultMergerTests
    {
        private static KeywordHit Word(string path, bool nameMatched = false)
        {
            var file = new WorkspaceFile(path, @"C:\w\" + path.Replace('/', '\\'), 10, DateTime.UtcNow);
            return new KeywordHit(file, 1, nameMatched, 1, new SearchLine[0]);
        }

        private static SemanticHit Meaning(string path, float score = 0.9f)
        {
            return new SemanticHit(path, score, new IndexedChunk { Start = 1, End = 1 });
        }

        [Fact]
        public void A_document_in_both_lists_rises_to_the_top()
        {
            List<MergedHit> merged = ResultMerger.Merge(
                new[] { Word("a.md"), Word("b.md") },
                new[] { Meaning("c.md"), Meaning("b.md") });

            Assert.Equal(new[] { "b.md", "a.md", "c.md" }, merged.Select(hit => hit.Path).ToArray());
            Assert.NotNull(merged[0].Keyword);
            Assert.NotNull(merged[0].Semantic);
            Assert.Equal(1.0 / 62 + 1.0 / 62, merged[0].Score, 6);
        }

        [Fact]
        public void File_name_matches_stay_on_top_in_word_order()
        {
            List<MergedHit> merged = ResultMerger.Merge(
                new[] { Word("x.md"), Word("장애.md", nameMatched: true), Word("장애 정리.md", nameMatched: true) },
                new[] { Meaning("x.md"), Meaning("y.md") });

            Assert.Equal(new[] { "장애.md", "장애 정리.md", "x.md", "y.md" }, merged.Select(hit => hit.Path).ToArray());
            Assert.True(merged[0].Pinned);
            Assert.False(merged[2].Pinned);
        }

        [Fact]
        public void Paths_are_compared_without_case()
        {
            List<MergedHit> merged = ResultMerger.Merge(new[] { Word("Notes/A.md") }, new[] { Meaning("notes/a.md") });

            Assert.Single(merged);
        }

        [Fact]
        public void The_excerpt_is_the_first_text_line_of_the_chunk()
        {
            string text = "# 제목\r\n\r\n## 장애 대응\r\n서버가 멈추면 장애 기록을 남긴다.\r\n다음 줄\r\n";
            SearchLine line = ResultMerger.Excerpt(text, new IndexedChunk { Start = 3, End = 5 }, new[] { "장애" });

            Assert.Equal(4, line.Line);
            Assert.Equal("서버가 멈추면 장애 기록을 남긴다.", line.Text);
            Assert.Equal(new[] { 8 }, line.Marks.Select(mark => mark.Start).ToArray());
        }

        [Fact]
        public void A_chunk_with_only_a_heading_shows_the_heading()
        {
            SearchLine line = ResultMerger.Excerpt("# 제목만\n", new IndexedChunk { Start = 1, End = 1 }, null);

            Assert.Equal(1, line.Line);
            Assert.Equal("# 제목만", line.Text);
        }

        [Fact]
        public void A_long_line_is_cut_around_the_first_match()
        {
            string text = new string('가', 300) + " 장애 " + new string('나', 300);
            SearchLine line = ResultMerger.Excerpt(text, new IndexedChunk { Start = 1, End = 1 }, new[] { "장애" });

            Assert.True(line.Text.Length <= 162);
            Assert.StartsWith("…", line.Text);
            Assert.Equal("장애", line.Text.Substring(line.Marks[0].Start, line.Marks[0].Length));
        }
    }
}
