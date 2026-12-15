using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using AIMarkdownPlusPlus.Infrastructure.Hosting;
using AIMarkdownPlusPlus.Infrastructure.Settings;
using Xunit;

namespace AIMarkdownPlusPlus.NppPlugin.Tests
{
    public class MarkdownSampleTests : TempFolderTests
    {
        private static string AssetSamples(string plugin)
        {
            string folder = Path.Combine(plugin, "assets", MarkdownSample.FolderName);
            Directory.CreateDirectory(folder);
            return folder;
        }

        [Fact]
        public void The_sample_is_copied_to_the_config_folder_and_edits_are_kept()
        {
            string plugin = MakeFolder("plugin");
            string config = MakeFolder("config");
            string samples = AssetSamples(plugin);
            File.WriteAllText(Path.Combine(samples, "markdown-guide.ko.md"), "# 예시");
            File.WriteAllText(Path.Combine(samples, MarkdownSample.ImageName), "<svg/>");

            string path = MarkdownSample.Prepare(plugin, config, english: false);

            Assert.Equal(Path.Combine(config, "samples", "markdown-guide.ko.md"), path);
            Assert.True(File.Exists(Path.Combine(config, "samples", MarkdownSample.ImageName)));

            // 사용자가 고친 사본은 다시 열어도 덮어쓰지 않는다.
            File.WriteAllText(path, "# 고친 것");
            MarkdownSample.Prepare(plugin, config, english: false);
            Assert.Equal("# 고친 것", File.ReadAllText(path));

            // 지우면 다시 만든다.
            File.Delete(path);
            MarkdownSample.Prepare(plugin, config, english: false);
            Assert.Equal("# 예시", File.ReadAllText(path));
        }

        [Fact]
        public void A_missing_original_gives_no_path()
        {
            Assert.Null(MarkdownSample.Prepare(MakeFolder("empty"), MakeFolder("config"), english: true));
        }

        [Fact]
        public void The_shipped_samples_cover_the_same_sections_in_both_languages()
        {
            string folder = Path.Combine(RepoRoot(), "src", "AIMarkdownPlusPlus.NppPlugin", "assets", "samples");
            string ko = File.ReadAllText(Path.Combine(folder, MarkdownSample.FileName(false)));
            string en = File.ReadAllText(Path.Combine(folder, MarkdownSample.FileName(true)));

            int[] Sections(string text) => Regex.Matches(text, @"^## (\d+)\.", RegexOptions.Multiline)
                .Cast<Match>().Select(m => int.Parse(m.Groups[1].Value)).ToArray();
            Assert.Equal(Sections(ko), Sections(en));
            Assert.True(Sections(ko).Length >= 10);

            // 문서가 가리키는 그림이 함께 있다.
            Assert.Contains(MarkdownSample.ImageName, ko);
            Assert.True(File.Exists(Path.Combine(folder, MarkdownSample.ImageName)));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Every_example_in_the_sample_renders(bool english)
        {
            string folder = Path.Combine(RepoRoot(), "src", "AIMarkdownPlusPlus.NppPlugin", "assets", "samples");
            string html = new AIMarkdownPlusPlus.Infrastructure.Markdown.MarkdownRenderer()
                .Render(File.ReadAllText(Path.Combine(folder, MarkdownSample.FileName(english))));

            foreach (string tag in new[] { "<h1", "<table", "<blockquote", "<del>", "<mark>", "<sub>", "<sup>", "<ins>",
                                           "type=\"checkbox\"", "class=\"footnotes\"", "<dl", "<abbr", "<hr", "<ol", "<pre" })
            {
                Assert.Contains(tag, html);
            }
            Assert.Contains("src=\"markdown-guide.svg\"", html);

            // 문서 안의 제목 링크가 실제 제목 id와 맞는다.
            foreach (Match link in Regex.Matches(html, "href=\"#([^\"]+)\""))
            {
                // 미리보기(viewer.js)처럼 %인코딩을 풀어 id를 찾는다.
                string id = System.Uri.UnescapeDataString(System.Net.WebUtility.HtmlDecode(link.Groups[1].Value));
                if (id.StartsWith("fn")) continue; // 각주는 Markdig가 짝을 맞춘다
                Assert.Contains("id=\"" + id + "\"", html);
            }
            Assert.DoesNotContain("<script", html);
        }

        [Fact]
        public void The_settings_button_saves_and_asks_for_the_sample()
        {
            using (var dialog = new SettingsDialog(new PluginSettings()))
            {
                Assert.False(dialog.OpenSampleRequested);
                dialog.RequestSample();
                Assert.True(dialog.OpenSampleRequested);
                Assert.Equal(DialogResult.OK, dialog.DialogResult);
            }
        }

        private static string RepoRoot()
        {
            string dir = System.AppContext.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "AIMarkdownPlusPlus.sln"))) dir = Path.GetDirectoryName(dir);
            return dir;
        }
    }
}
