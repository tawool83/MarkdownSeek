using System;
using System.IO;
using System.Text;
using MarkdownSeek.Infrastructure.Localization;
using Xunit;

namespace MarkdownSeek.NppPlugin.Tests
{
    /// <summary>언어 "자동"은 Notepad++의 언어(nativeLang.xml)를 따른다.</summary>
    public class NppLanguageTests : IDisposable
    {
        private readonly string _settings;
        private readonly string _pluginConfig;

        public NppLanguageTests()
        {
            _settings = Path.Combine(Path.GetTempPath(), "mdseek-lang-" + Guid.NewGuid().ToString("N"));
            _pluginConfig = Path.Combine(_settings, "plugins", "Config", "MarkdownSeek");
            Directory.CreateDirectory(_pluginConfig);
        }

        public void Dispose()
        {
            try { Directory.Delete(_settings, true); } catch (IOException) { }
        }

        private void WriteNativeLang(string name, string file)
        {
            File.WriteAllText(Path.Combine(_settings, NppLanguage.FileName),
                "<?xml version=\"1.0\" encoding=\"utf-8\" ?>\n<!-- note -->\n<NotepadPlus>\n\t<Native-Langue name=\"" + name +
                "\" filename=\"" + file + "\" version=\"8.5.5\">\n\t\t<Menu />\n\t</Native-Langue>\n</NotepadPlus>\n",
                new UTF8Encoding(false));
        }

        [Fact]
        public void English_notepad_plus_plus_gives_english()
        {
            WriteNativeLang("English", "english.xml");
            Assert.Equal("en", NppLanguage.FromPluginConfigDirectory(_pluginConfig));
        }

        [Fact]
        public void Korean_notepad_plus_plus_gives_korean()
        {
            WriteNativeLang("한국어", "korean.xml");
            Assert.Equal("ko", NppLanguage.FromPluginConfigDirectory(_pluginConfig));
        }

        [Fact]
        public void Other_languages_give_english()
        {
            WriteNativeLang("Deutsch", "german.xml");
            Assert.Equal("en", NppLanguage.FromPluginConfigDirectory(_pluginConfig));
        }

        [Fact]
        public void Without_a_language_file_notepad_plus_plus_is_english()
        {
            Assert.Equal("en", NppLanguage.FromPluginConfigDirectory(_pluginConfig));
        }

        [Fact]
        public void A_broken_file_is_unknown()
        {
            File.WriteAllText(Path.Combine(_settings, NppLanguage.FileName), "<NotepadPlus><Native-Langue");
            Assert.Null(NppLanguage.FromPluginConfigDirectory(_pluginConfig));
        }

        [Theory]
        [InlineData("auto", "en", "en")]
        [InlineData("auto", "ko", "ko")]
        [InlineData("ko", "en", "ko")]
        [InlineData("en", "ko", "en")]
        public void Automatic_follows_notepad_plus_plus_and_a_chosen_language_wins(string setting, string npp, string expected)
        {
            Assert.Equal(expected, UiText.Resolve(setting, npp));
        }
    }
}
