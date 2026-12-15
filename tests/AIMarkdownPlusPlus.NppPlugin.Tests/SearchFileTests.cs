using System.IO;
using System.Text;
using AIMarkdownPlusPlus.Core.Search;
using AIMarkdownPlusPlus.Core.Workspace;
using AIMarkdownPlusPlus.Infrastructure.Settings;
using Xunit;

namespace AIMarkdownPlusPlus.NppPlugin.Tests
{
    /// <summary>Design Ref: workspace-search §4 - 검색할 확장자 설정.</summary>
    public class SearchFileTypesTests
    {
        [Fact]
        public void Extensions_are_cleaned_up_in_order()
        {
            Assert.Equal(new[] { "sql", "md", "c++" }, SearchFileTypes.Parse(" .SQL, *.md; md  c++ bad/ext ..\\x a.b").Extensions);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" , ; ")]
        [InlineData("../.., \\\\server")]
        public void Nothing_usable_means_the_default(string text)
        {
            Assert.Equal(new[] { "md", "markdown", "txt", "sql" }, SearchFileTypes.Parse(text).Extensions);
        }

        [Fact]
        public void Matching_uses_only_the_last_extension()
        {
            SearchFileTypes types = SearchFileTypes.Parse("sql");
            Assert.True(types.Includes(@"C:\a\B.SQL"));
            Assert.False(types.Includes("b.sql.bak"));
            Assert.False(types.Includes("sql"));
            Assert.False(types.Includes(null));
        }

        [Fact]
        public void The_settings_default_matches_the_core_default()
        {
            Assert.Equal(SearchFileTypes.Default, PluginSettings.DefaultSearchFileExtensions);
            Assert.Equal(SearchFileTypes.Default, new PluginSettings().SearchFileExtensions);

            var blank = new PluginSettings { SearchFileExtensions = "  " };
            blank.Normalize();
            Assert.Equal(SearchFileTypes.Default, blank.SearchFileExtensions);
        }
    }

    /// <summary>Design Ref: workspace-search §4, §5 - 문서 파일을 Notepad++처럼 읽는다.</summary>
    public sealed class TextFilesTests : TempFolderTests
    {
        [Theory]
        [InlineData(TextEncodingKind.Utf8)]
        [InlineData(TextEncodingKind.Utf8Bom)]
        [InlineData(TextEncodingKind.Utf16Le)]
        [InlineData(TextEncodingKind.Utf16Be)]
        [InlineData(TextEncodingKind.Ansi)]
        public void Encoding_round_trips(TextEncodingKind kind)
        {
            byte[] bytes = TextFiles.Encode("한글 abc\r\n", kind);
            DecodedText decoded = TextFiles.DecodeDetailed(bytes);

            Assert.Equal("한글 abc\r\n", decoded.Text);
            Assert.Equal(kind, decoded.Encoding);
        }

        [Fact]
        public void Ansi_refuses_characters_it_cannot_hold()
        {
            Assert.Null(TextFiles.Encode("emoji \U0001F600", TextEncodingKind.Ansi));
        }

        [Fact]
        public void Files_are_decoded_like_Notepad_plus_plus()
        {
            string folder = MakeFolder("notes");
            File.WriteAllText(Path.Combine(folder, "bom.md"), "BOM 한글", new UTF8Encoding(true));
            File.WriteAllText(Path.Combine(folder, "ansi.txt"), "ANSI 한글", Encoding.Default);
            File.WriteAllText(Path.Combine(folder, "utf16.md"), "UTF16 한글", Encoding.Unicode);

            Assert.Equal("BOM 한글", TextFiles.Read(Path.Combine(folder, "bom.md")));
            Assert.Equal("ANSI 한글", TextFiles.Read(Path.Combine(folder, "ansi.txt")));
            Assert.Equal("UTF16 한글", TextFiles.Read(Path.Combine(folder, "utf16.md")));
        }
    }
}
