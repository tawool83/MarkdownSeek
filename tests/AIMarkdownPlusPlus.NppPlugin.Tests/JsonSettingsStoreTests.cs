using System;
using System.IO;
using AIMarkdownPlusPlus.Infrastructure.Settings;
using Xunit;

namespace AIMarkdownPlusPlus.NppPlugin.Tests
{
    public sealed class JsonSettingsStoreTests : IDisposable
    {
        private readonly string _directory;

        public JsonSettingsStoreTests()
        {
            _directory = Path.Combine(Path.GetTempPath(), "aimdpp-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
        }

        public void Dispose()
        {
            try { Directory.Delete(_directory, true); } catch (IOException) { }
        }

        private string SettingsPath => Path.Combine(_directory, JsonSettingsStore.FileName);

        [Fact]
        public void Starts_with_defaults_when_there_is_no_file()
        {
            var store = new JsonSettingsStore(_directory);

            Assert.Equal(ThemeMode.FollowNpp, store.Current.Theme);
            Assert.True(store.Current.SyncScroll);
            Assert.False(store.Current.SemanticEnabled);
            Assert.Equal(PluginSettings.CurrentSchemaVersion, store.Current.SchemaVersion);
            Assert.Equal(new[] { 5, 5, 5, 5 }, store.Current.PdfMarginsMm);
            Assert.False(File.Exists(SettingsPath));
        }

        [Fact]
        public void Toolbar_icons_are_on_by_default_even_for_an_old_settings_file()
        {
            // 이 항목이 생기기 전의 설정 파일에는 값이 없다. 기본값(넣기)을 따른다.
            File.WriteAllText(SettingsPath, "{ \"SyncScroll\": false }");
            Assert.True(new JsonSettingsStore(_directory).Current.ToolbarIcons);

            new JsonSettingsStore(_directory).Update(settings => settings.ToolbarIcons = false);
            Assert.False(new JsonSettingsStore(_directory).Current.ToolbarIcons);
        }

        [Fact]
        public void Update_saves_and_a_new_store_reads_the_same_values()
        {
            var store = new JsonSettingsStore(_directory);
            store.Update(settings =>
            {
                settings.Theme = ThemeMode.Dark;
                settings.CustomCss = "body { color: red; }";
                settings.FileExtensions = "md,markdown";
                settings.PdfMarginsMm = new[] { 10, 20, 30, 40 };
                settings.SemanticEnabled = true;
            });

            PluginSettings reloaded = new JsonSettingsStore(_directory).Current;

            Assert.Equal(ThemeMode.Dark, reloaded.Theme);
            Assert.Equal("body { color: red; }", reloaded.CustomCss);
            Assert.Equal("md,markdown", reloaded.FileExtensions);
            Assert.Equal(new[] { 10, 20, 30, 40 }, reloaded.PdfMarginsMm);
            Assert.True(reloaded.SemanticEnabled);
            Assert.False(File.Exists(SettingsPath + ".tmp"));
        }

        [Fact]
        public void Update_raises_Changed_with_the_new_settings()
        {
            var store = new JsonSettingsStore(_directory);
            PluginSettings seen = null;
            store.Changed += settings => seen = settings;

            store.Update(settings => settings.SyncScroll = false);

            Assert.NotNull(seen);
            Assert.False(seen.SyncScroll);
        }

        [Theory]
        [InlineData("{ this is not json")]
        [InlineData("")]
        [InlineData("null")]
        [InlineData("[1,2]")]
        public void A_broken_file_is_backed_up_and_defaults_are_used(string content)
        {
            File.WriteAllText(SettingsPath, content);

            var store = new JsonSettingsStore(_directory);

            Assert.Equal(ThemeMode.FollowNpp, store.Current.Theme);
            Assert.False(File.Exists(SettingsPath));
            Assert.Equal(content, File.ReadAllText(SettingsPath + ".bak"));
        }

        [Fact]
        public void Unknown_fields_are_ignored_and_missing_fields_keep_defaults()
        {
            File.WriteAllText(SettingsPath, "{ \"Theme\": \"Light\", \"SomethingFromTheFuture\": 1 }");

            var store = new JsonSettingsStore(_directory);

            Assert.Equal(ThemeMode.Light, store.Current.Theme);
            Assert.True(store.Current.SyncScroll);
            Assert.True(File.Exists(SettingsPath));
        }

        [Fact]
        public void A_version_1_file_with_the_removed_tab_setting_is_read_and_upgraded()
        {
            // Design Ref: workspace-chat §3.3 — ActiveTab은 없어졌다. 이관 코드 없이 읽을 때 버려진다.
            File.WriteAllText(SettingsPath,
                "{ \"SchemaVersion\": 1, \"ActiveTab\": \"chat\", \"CustomCss\": \"h1{}\" }");

            var store = new JsonSettingsStore(_directory);
            Assert.Equal("h1{}", store.Current.CustomCss);
            Assert.Equal("", store.Current.WorkFolder);

            store.Update(settings => settings.SyncScroll = false);

            string saved = File.ReadAllText(SettingsPath);
            Assert.DoesNotContain("ActiveTab", saved);
            Assert.Equal(PluginSettings.CurrentSchemaVersion, new JsonSettingsStore(_directory).Current.SchemaVersion);
        }

        [Fact]
        public void A_version_3_file_from_the_chat_era_keeps_the_extensions_and_drops_the_chat_settings()
        {
            // Design Ref: workspace-search §6 — 채팅 설정은 버리고, "AI가 읽을 확장자"는 검색할 확장자로 옮긴다.
            File.WriteAllText(SettingsPath,
                "{ \"SchemaVersion\": 3, \"AiEnabled\": true, \"AiProvider\": \"claude\", \"ClaudeModel\": \"m\", " +
                "\"ToolFileExtensions\": \"md, csv\", \"ToolReadLines\": 500, " +
                "\"ProtectedKeys\": { \"claude\": \"c\", \"embedding\": \"e\" }, \"AiNoticeAccepted\": [\"api.anthropic.com\"], " +
                "\"WorkFolder\": \"C:\\\\notes\" }");

            var store = new JsonSettingsStore(_directory);
            Assert.Equal("md, csv", store.Current.SearchFileExtensions);
            Assert.Equal(@"C:\notes", store.Current.WorkFolder);
            Assert.False(store.Current.SemanticEnabled);
            Assert.Equal(new[] { PluginSettings.EmbeddingKeyName }, store.Current.ProtectedKeys.Keys);

            store.Update(settings => settings.SyncScroll = false);

            string saved = File.ReadAllText(SettingsPath);
            foreach (string removed in new[] { "AiEnabled", "AiProvider", "ClaudeModel", "ToolFileExtensions", "ToolReadLines", "AiNoticeAccepted", "claude" })
            {
                Assert.DoesNotContain(removed, saved);
            }
            Assert.Equal("md, csv", new JsonSettingsStore(_directory).Current.SearchFileExtensions);
        }

        [Fact]
        public void The_old_extensions_do_not_override_a_version_4_value()
        {
            File.WriteAllText(SettingsPath,
                "{ \"SchemaVersion\": 4, \"SearchFileExtensions\": \"md\", \"ToolFileExtensions\": \"txt\" }");

            Assert.Equal("md", new JsonSettingsStore(_directory).Current.SearchFileExtensions);
        }

        [Fact]
        public void The_work_folder_is_trimmed_but_not_checked_when_read()
        {
            // 폴더가 잠시 없을 수 있다(연결이 끊긴 드라이브). 쓸 수 있는지는 쓸 때 본다. Design Ref: workspace-chat §3.3
            File.WriteAllText(SettingsPath, "{ \"WorkFolder\": \"  Z:\\\\gone\\\\notes  \" }");
            Assert.Equal(@"Z:\gone\notes", new JsonSettingsStore(_directory).Current.WorkFolder);

            File.WriteAllText(SettingsPath, "{ \"WorkFolder\": null }");
            Assert.Equal("", new JsonSettingsStore(_directory).Current.WorkFolder);
        }

        [Fact]
        public void Unusable_values_are_normalized()
        {
            File.WriteAllText(SettingsPath,
                "{ \"PdfMarginsMm\": [1, 2], \"CustomCss\": null, \"Theme\": 99 }");

            PluginSettings settings = new JsonSettingsStore(_directory).Current;

            Assert.Equal(new[] { 5, 5, 5, 5 }, settings.PdfMarginsMm);
            Assert.Equal("", settings.CustomCss);
            Assert.Equal(ThemeMode.FollowNpp, settings.Theme);
        }

        [Fact]
        public void Margins_are_clamped_on_update()
        {
            var store = new JsonSettingsStore(_directory);

            store.Update(settings => settings.PdfMarginsMm = new[] { -5, 500, 10, 0 });

            Assert.Equal(new[] { 0, 100, 10, 0 }, store.Current.PdfMarginsMm);
        }
    }
}
