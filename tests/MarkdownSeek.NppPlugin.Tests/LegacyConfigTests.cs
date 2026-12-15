using System.IO;
using MarkdownSeek.Infrastructure.Hosting;
using Xunit;

namespace MarkdownSeek.NppPlugin.Tests
{
    public class LegacyConfigTests : TempFolderTests
    {
        [Fact]
        public void Settings_index_and_samples_move_from_the_old_name_once()
        {
            string config = MakeFolder("config");
            string old = Path.Combine(config, LegacyConfig.LegacyName);
            Directory.CreateDirectory(Path.Combine(old, "index", "abc"));
            Directory.CreateDirectory(Path.Combine(old, "WebView2"));
            Directory.CreateDirectory(Path.Combine(old, "chats"));
            File.WriteAllText(Path.Combine(old, "settings.json"), "{ \"Theme\": 2 }");
            File.WriteAllText(Path.Combine(old, "index", "abc", "vectors.bin"), "v");
            File.WriteAllText(Path.Combine(old, "plugin.log"), "log");

            Assert.True(LegacyConfig.MigrateIfNeeded(config, "MarkdownSeek"));

            string now = Path.Combine(config, "MarkdownSeek");
            Assert.Equal("{ \"Theme\": 2 }", File.ReadAllText(Path.Combine(now, "settings.json")));
            Assert.True(File.Exists(Path.Combine(now, "index", "abc", "vectors.bin")));
            Assert.False(Directory.Exists(Path.Combine(now, "WebView2")));
            Assert.False(Directory.Exists(Path.Combine(now, "chats")));
            Assert.False(File.Exists(Path.Combine(now, "plugin.log")));
            Assert.True(File.Exists(Path.Combine(old, "settings.json"))); // 옛 폴더는 그대로

            // 새 폴더가 생긴 뒤에는 다시 옮기지 않는다(새 설정을 덮지 않는다).
            File.WriteAllText(Path.Combine(now, "settings.json"), "{ }");
            Assert.False(LegacyConfig.MigrateIfNeeded(config, "MarkdownSeek"));
            Assert.Equal("{ }", File.ReadAllText(Path.Combine(now, "settings.json")));
        }

        [Fact]
        public void Nothing_happens_without_an_old_folder()
        {
            string config = MakeFolder("config");
            Assert.False(LegacyConfig.MigrateIfNeeded(config, "MarkdownSeek"));
            Assert.False(Directory.Exists(Path.Combine(config, "MarkdownSeek")));
        }
    }
}
