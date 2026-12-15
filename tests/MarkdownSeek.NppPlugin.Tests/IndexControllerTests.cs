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
using MarkdownSeek.Infrastructure.Abstractions;
using MarkdownSeek.Infrastructure.Modules;
using MarkdownSeek.Infrastructure.Settings;
using MarkdownSeek.Search;
using Newtonsoft.Json.Linq;
using Xunit;
using W = MarkdownSeek.NppPlugin.Tests.WorkspaceControllerTests;

namespace MarkdownSeek.NppPlugin.Tests
{
    /// <summary>색인을 플러그인에 잇는 부분. Design Ref: workspace-search §8.1 외부 주소 확인, §8.3 폴더 변경 질문, §9 상태</summary>
    public sealed class IndexControllerTests : TempFolderTests
    {
        private readonly List<string> _events = new List<string>();
        private readonly W.FakeDialogs _dialogs = new W.FakeDialogs();
        private readonly W.FakeWeb _web;
        private readonly JsonSettingsStore _settings;
        private readonly FakeEmbedder _embedder = new FakeEmbedder();
        private readonly IndexService _service;
        private readonly IndexController _controller;
        private readonly string _root;
        private readonly string _other;

        public IndexControllerTests()
        {
            _web = new W.FakeWeb(_events);
            _settings = new JsonSettingsStore(MakeFolder("config"));
            _root = MakeFolder("notes");
            _other = MakeFolder("other");
            File.WriteAllText(Path.Combine(_root, "장애.md"), "# 장애\n" + string.Join(" ", Enumerable.Repeat("장애 내용", 30)), new UTF8Encoding(false));

            _service = new IndexService(MakeFolder("index"), options => _embedder.Embed, startThread: false);
            var context = new ModuleContext(
                new W.FakeHost(), new W.FakeEditor(), _web, new W.FakePage(), _settings, new W.FakeClipboard(), _dialogs, new W.FakeUi());
            _controller = new IndexController(context, _service, root => null);
        }

        protected override void BeforeDelete()
        {
            _controller.Shutdown();
        }

        private static WorkspacePath Workspace(string root)
        {
            WorkspacePath workspace;
            string reason;
            Assert.True(WorkspacePath.TryCreate(root, out workspace, out reason), reason);
            return workspace;
        }

        private void TurnOn(string url = PluginSettings.DefaultEmbeddingBaseUrl)
        {
            _settings.Update(settings =>
            {
                settings.SemanticEnabled = true;
                settings.EmbeddingBaseUrl = url;
            });
            _controller.ApplySettings(_settings.Current);
        }

        /// <summary>색인을 멈춰 두어 "색인 중"으로 만든다.</summary>
        private void Busy()
        {
            TurnOn();
            _service.Command("pause");
            _controller.OnWorkspaceChanged(Workspace(_root));
            _service.RunUntilIdle();
            Assert.True(_service.IsBusy);
        }

        [Fact]
        public void A_local_server_is_used_without_asking()
        {
            TurnOn();
            _controller.OnWorkspaceChanged(Workspace(_root));
            _service.RunUntilIdle();

            Assert.Empty(_dialogs.Confirms);
            Assert.Equal("done", _service.Current.Status);
        }

        [Fact]
        public void An_external_server_is_asked_once_and_remembered()
        {
            TurnOn("https://embed.example.com/v1");
            _controller.OnWorkspaceChanged(Workspace(_root));
            _service.RunUntilIdle();

            Assert.Single(_dialogs.Confirms);
            Assert.Contains("embed.example.com", _dialogs.Confirms[0]);
            Assert.Contains("embed.example.com", _settings.Current.EmbeddingNoticeAccepted);
            Assert.Equal("done", _service.Current.Status);

            _controller.ApplySettings(_settings.Current);
            Assert.Single(_dialogs.Confirms);
        }

        [Fact]
        public void Declining_an_external_server_keeps_meaning_search_off()
        {
            _dialogs.ConfirmAnswer = false;
            TurnOn("https://embed.example.com/v1");
            _controller.OnWorkspaceChanged(Workspace(_root));
            _service.RunUntilIdle();

            Assert.Equal("off", _service.Current.Status);
            Assert.Equal(0, _embedder.Calls);
            Assert.Empty(_settings.Current.EmbeddingNoticeAccepted);
        }

        [Fact]
        public void Nothing_is_asked_when_no_index_is_running()
        {
            Assert.True(_controller.BeforeWorkspaceChange(Workspace(_other)));
            Assert.Empty(_dialogs.Choices);
        }

        [Theory]
        [InlineData(0, true)]
        [InlineData(1, true)]
        [InlineData(2, false)]
        [InlineData(-1, false)]
        public void A_running_index_asks_before_the_folder_changes(int answer, bool changes)
        {
            Busy();
            _dialogs.ChooseAnswer = answer;

            Assert.Equal(changes, _controller.BeforeWorkspaceChange(Workspace(_other)));
            Assert.Single(_dialogs.Choices);
            Assert.Contains("notes", _dialogs.Choices[0]);
        }

        [Fact]
        public void Keeping_the_previous_index_finishes_it_first()
        {
            Busy();
            _dialogs.ChooseAnswer = 0;
            Assert.True(_controller.BeforeWorkspaceChange(Workspace(_other)));

            _controller.OnWorkspaceChanged(Workspace(_other));
            _service.Command("resume");
            _service.RunUntilIdle();

            Assert.True(_embedder.Texts > 0);
            Assert.Equal("other", _service.Current.Folder);
        }

        [Fact]
        public void The_folder_is_not_changed_when_the_user_says_so()
        {
            var dialogs = new W.FakeDialogs { FolderToPick = _other };
            var settings = new JsonSettingsStore(MakeFolder("config2"));
            var context = new ModuleContext(
                new W.FakeHost(), new W.FakeEditor(), _web, new W.FakePage(), settings, new W.FakeClipboard(), dialogs, new W.FakeUi(),
                null, null, new W.FakeFolderPanel(_events));
            var workspace = new WorkspaceController(context, action => action(), (root, cancellation) => null)
            {
                BeforeChange = next => false,
            };

            workspace.Pick();

            Assert.Null(workspace.Current);
            Assert.Equal("", settings.Current.WorkFolder);
        }

        [Fact]
        public void The_state_goes_to_the_panel_with_lower_case_names()
        {
            TurnOn();
            _controller.OnWorkspaceChanged(Workspace(_root));
            _service.RunUntilIdle();
            _controller.PostState();

            JObject state = _web.Last("search.indexState");
            Assert.Equal("done", (string)state["status"]);
            Assert.Equal("notes", (string)state["folder"]);
            Assert.Equal(1, (int)state["indexedFiles"]);
            Assert.True((bool)state["searchable"]);
            Assert.Equal(FakeEmbedder.Dims, (int)state["dims"]);
        }

        [Fact]
        public void Rebuilding_asks_first()
        {
            TurnOn();
            _controller.OnWorkspaceChanged(Workspace(_root));
            _service.RunUntilIdle();
            int before = _embedder.Texts;

            _dialogs.ConfirmAnswer = false;
            _controller.Command("rebuild");
            _service.RunUntilIdle();
            Assert.Equal(before, _embedder.Texts);

            _dialogs.ConfirmAnswer = true;
            _controller.Command("rebuild");
            _service.RunUntilIdle();
            Assert.True(_embedder.Texts > before);
        }
    }

    /// <summary>설정 창의 뜻 검색 칸. Design Ref: workspace-search §6, §7</summary>
    public class EmbeddingSettingsTests
    {
        private sealed class FakeProbe : IEmbeddingProbe
        {
            public EmbeddingConnectionInfo Asked;
            public EmbeddingConnectionResult Result = new EmbeddingConnectionResult();

            public Task<EmbeddingConnectionResult> CheckAsync(EmbeddingConnectionInfo info, CancellationToken cancellation)
            {
                Asked = info;
                return Task.FromResult(Result);
            }
        }

        [Fact]
        public void The_search_tab_shows_how_to_get_ollama_and_the_model()
        {
            var opened = new System.Collections.Generic.List<string>();
            using (var dialog = new SettingsDialog(new PluginSettings(), null, opened.Add))
            {
                // 모델 받기 명령은 모델 칸을 따라간다.
                Assert.Equal("ollama pull " + PluginSettings.DefaultEmbeddingModel, dialog.PullCommandText);
                dialog.EmbeddingModelText = "nomic-embed-text";
                Assert.Equal("ollama pull nomic-embed-text", dialog.PullCommandText);
                dialog.EmbeddingModelText = "";
                Assert.Equal("ollama pull " + PluginSettings.DefaultEmbeddingModel, dialog.PullCommandText);

                Assert.Contains("Ollama", dialog.VisibleText());
                dialog.OpenLink(SettingsDialog.OllamaDownloadUrl);
            }
            Assert.Equal(new[] { "https://ollama.com/download" }, opened);
        }

        [Fact]
        public void Picking_a_preset_fills_the_numbers_and_editing_them_switches_to_custom()
        {
            var settings = new PluginSettings();
            using (var dialog = new SettingsDialog(settings))
            {
                dialog.SemanticRangeValue = "narrow";
                Assert.Equal(0.04m, dialog.SemanticGapValue);
                Assert.Equal(5m, dialog.SemanticMaxValue);

                dialog.SemanticGapValue = 0.06m;
                Assert.Equal("custom", dialog.SemanticRangeValue);
                dialog.SemanticMaxValue = 7m;
                dialog.ApplyTo(settings);
            }
            Assert.Equal("custom", settings.SemanticRange);
            Assert.Equal(0.06, settings.SemanticGap, 3);
            Assert.Equal(7, settings.SemanticMaxResults);

            using (var dialog = new SettingsDialog(settings))
            {
                Assert.Equal("custom", dialog.SemanticRangeValue);
                Assert.Equal(0.06m, dialog.SemanticGapValue);
                Assert.Equal(7m, dialog.SemanticMaxValue);
            }
        }

        [Theory]
        [InlineData("custom", 0.06, 7, 0.06f, 7)]
        [InlineData("custom", 9.0, 500, 0.5f, 100)]
        [InlineData("custom", 0.0, 0, 0.01f, 1)]
        [InlineData("narrow", 0.3, 50, 0.04f, 5)]
        public void Custom_range_numbers_are_clamped(string name, double gap, int max, float expectedGap, int expectedMax)
        {
            MarkdownSeek.Core.Indexing.SemanticRange range = MarkdownSeek.Core.Indexing.SemanticRange.FromSettings(name, gap, max);
            Assert.Equal(expectedGap, range.Gap, 3);
            Assert.Equal(expectedMax, range.MaxDocuments);
        }

        [Fact]
        public void The_meaning_range_is_saved_and_defaults_to_normal()
        {
            var settings = new PluginSettings();
            Assert.Equal("normal", settings.SemanticRange);
            using (var dialog = new SettingsDialog(settings))
            {
                Assert.Equal("normal", dialog.SemanticRangeValue);
                dialog.SemanticRangeValue = "narrow";
                dialog.ApplyTo(settings);
            }
            Assert.Equal("narrow", settings.SemanticRange);
        }

        [Fact]
        public void A_link_that_cannot_open_says_so_in_the_dialog()
        {
            using (var dialog = new SettingsDialog(new PluginSettings(), null,
                url => { throw new System.ComponentModel.Win32Exception(); }))
            {
                dialog.OpenLink(SettingsDialog.OllamaEmbeddingModelsUrl);
                Assert.Contains(SettingsDialog.OllamaEmbeddingModelsUrl, dialog.CheckStatus);
            }
        }

        [Fact]
        public void The_embedding_fields_are_saved_and_the_key_is_encrypted()
        {
            var settings = new PluginSettings();
            using (var dialog = new SettingsDialog(new PluginSettings()))
            {
                dialog.SemanticChecked = true;
                dialog.EmbeddingUrlText = "http://192.168.0.10:11434/v1";
                dialog.EmbeddingModelText = "nomic-embed-text";
                dialog.TypeEmbeddingKey("secret-key");
                dialog.ApplyTo(settings);
            }

            Assert.True(settings.SemanticEnabled);
            Assert.Equal("http://192.168.0.10:11434/v1", settings.EmbeddingBaseUrl);
            Assert.Equal("nomic-embed-text", settings.EmbeddingModel);
            string cipher = settings.ProtectedKeys[PluginSettings.EmbeddingKeyName];
            Assert.DoesNotContain("secret-key", cipher);
            string plain;
            Assert.True(SecretProtector.TryUnprotect(cipher, out plain));
            Assert.Equal("secret-key", plain);
        }

        [Fact]
        public void A_stored_key_stays_unless_cleared()
        {
            var current = new PluginSettings();
            current.ProtectedKeys[PluginSettings.EmbeddingKeyName] = SecretProtector.Protect("old");

            var kept = new PluginSettings { ProtectedKeys = new Dictionary<string, string>(current.ProtectedKeys) };
            using (var dialog = new SettingsDialog(current))
            {
                Assert.Contains("저장됨", dialog.KeyStatus);
                // 저장된 키는 창 어디에도 보이지 않는다.
                Assert.DoesNotContain("old", dialog.VisibleText());
                dialog.ApplyTo(kept);
            }
            Assert.True(kept.ProtectedKeys.ContainsKey(PluginSettings.EmbeddingKeyName));

            var cleared = new PluginSettings { ProtectedKeys = new Dictionary<string, string>(current.ProtectedKeys) };
            using (var dialog = new SettingsDialog(current))
            {
                dialog.ClearEmbeddingKey();
                dialog.ApplyTo(cleared);
            }
            Assert.False(cleared.ProtectedKeys.ContainsKey(PluginSettings.EmbeddingKeyName));
        }

        [Fact]
        public async Task Checking_the_connection_fills_the_model_list()
        {
            var probe = new FakeProbe
            {
                Result = new EmbeddingConnectionResult { Ok = true, Message = "연결했습니다. bge-m3 (차원 1024)", Models = new[] { "bge-m3", "nomic-embed-text" }, Dimensions = 1024 },
            };
            using (var dialog = new SettingsDialog(new PluginSettings { SemanticEnabled = true }, probe))
            {
                dialog.TypeEmbeddingKey("typed");
                await dialog.CheckConnectionAsync();

                Assert.Equal(PluginSettings.DefaultEmbeddingBaseUrl, probe.Asked.BaseUrl);
                Assert.Equal("bge-m3", probe.Asked.Model);
                Assert.Equal("typed", probe.Asked.TypedKey);
                Assert.Equal(new[] { "bge-m3", "nomic-embed-text" }, dialog.EmbeddingModelChoices);
                Assert.Equal("bge-m3", dialog.EmbeddingModelText);
                Assert.Contains("1024", dialog.CheckStatus);
            }
        }
    }

    /// <summary>[연결 확인]의 구현. 가짜 서버로 본다. Design Ref: workspace-search §7</summary>
    public class EmbeddingProbeTests
    {
        private sealed class Server : HttpMessageHandler
        {
            public Func<string, HttpResponseMessage> Reply;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
            {
                return Task.FromResult(Reply(request.RequestUri.AbsolutePath));
            }
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string body)
        {
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }

        private static EmbeddingProbe Probe(Server server)
        {
            return new EmbeddingProbe(() => new HttpSender(server, (time, cancellation) => Task.CompletedTask));
        }

        [Fact]
        public async Task Ollama_lists_embedding_models_and_the_dimension_is_shown()
        {
            var server = new Server
            {
                Reply = path => path == "/api/tags"
                    ? Json(HttpStatusCode.OK, "{\"models\":[{\"name\":\"qwen3:8b\",\"capabilities\":[\"completion\"]},{\"name\":\"bge-m3:latest\",\"capabilities\":[\"embedding\"]}]}")
                    : Json(HttpStatusCode.OK, "{\"data\":[{\"index\":0,\"embedding\":[0.1,0.2,0.3]}]}"),
            };

            EmbeddingConnectionResult result = await Probe(server).CheckAsync(
                new EmbeddingConnectionInfo { BaseUrl = "http://localhost:11434/v1", Model = "bge-m3" }, CancellationToken.None);

            Assert.True(result.Ok);
            Assert.Equal(new[] { "bge-m3:latest" }, result.Models);
            Assert.Equal(3, result.Dimensions);
        }

        [Fact]
        public async Task A_bad_address_and_an_unknown_model_are_explained()
        {
            EmbeddingConnectionResult bad = await Probe(new Server()).CheckAsync(
                new EmbeddingConnectionInfo { BaseUrl = "localhost:11434" }, CancellationToken.None);
            Assert.False(bad.Ok);

            var server = new Server
            {
                Reply = path => path == "/api/tags"
                    ? Json(HttpStatusCode.OK, "{\"models\":[]}")
                    : Json(HttpStatusCode.NotFound, "{\"error\":\"model \\\"x\\\" not found, try pulling it first\"}"),
            };
            EmbeddingConnectionResult missing = await Probe(server).CheckAsync(
                new EmbeddingConnectionInfo { BaseUrl = "http://localhost:11434/v1", Model = "x" }, CancellationToken.None);
            Assert.False(missing.Ok);
            Assert.Contains("pull", missing.Message);
        }
    }
}
