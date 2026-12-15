using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AIMarkdownPlusPlus.Core.Indexing;
using AIMarkdownPlusPlus.Core.Providers;
using AIMarkdownPlusPlus.Infrastructure.Abstractions;
using AIMarkdownPlusPlus.Infrastructure.Hosting;
using AIMarkdownPlusPlus.Infrastructure.Localization;
using AIMarkdownPlusPlus.Infrastructure.Settings;

namespace AIMarkdownPlusPlus.Search
{
    /// <summary>
    /// 설정 창의 [연결 확인]. 모델 목록을 받고, 고른 모델로 짧은 글을 임베딩해 차원 수를 알려 준다.
    /// Design Ref: workspace-search §7. 예외를 내지 않는다. 사람이 기다리므로 다시 시도하지 않는다.
    /// </summary>
    public sealed class EmbeddingProbe : IEmbeddingProbe
    {
        private readonly Func<HttpSender> _createSender;

        /// <param name="createSender">테스트는 가짜 서버를 쓰는 것을 준다.</param>
        public EmbeddingProbe(Func<HttpSender> createSender = null)
        {
            _createSender = createSender ?? (() => HttpSender.CreateDefault());
        }

        public async Task<EmbeddingConnectionResult> CheckAsync(EmbeddingConnectionInfo info, CancellationToken cancellation)
        {
            string baseUrl = (info.BaseUrl ?? "").Trim();
            if (!EmbeddingClient.IsValidBaseUrl(baseUrl))
            {
                return Fail(UiText.T("엔드포인트 주소가 올바르지 않습니다. 예: http://localhost:11434/v1",
                                     "The endpoint address is not valid. Example: http://localhost:11434/v1"));
            }

            string key = KeyOf(info);
            string model = (info.Model ?? "").Trim();
            using (HttpSender sender = _createSender())
            {
                var client = new EmbeddingClient(sender, baseUrl, model, key);
                IReadOnlyList<EmbeddingModelInfo> models;
                try
                {
                    models = await client.ListModelsAsync(cancellation).ConfigureAwait(false);
                }
                catch (ProviderException ex)
                {
                    return Fail(Describe(ex));
                }
                catch (OperationCanceledException)
                {
                    return Fail(UiText.T("확인을 취소했습니다.", "The check was cancelled."));
                }

                // Ollama가 임베딩 모델이라고 알려 준 것, 아니면 이름으로 짐작한 것을 앞에 둔다.
                List<string> names = models
                    .OrderBy(item => item.IsEmbedding == true || (item.IsEmbedding == null && EmbeddingClient.LooksLikeEmbeddingModel(item.Name)) ? 0 : 1)
                    .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(item => item.Name)
                    .ToList();

                if (model.Length == 0)
                {
                    return new EmbeddingConnectionResult
                    {
                        Ok = names.Count > 0,
                        Models = names,
                        Message = names.Count > 0
                            ? UiText.T("연결했습니다. 목록에서 임베딩 모델을 고르세요.", "Connected. Choose an embedding model from the list.")
                            : UiText.T("연결했지만 임베딩 모델이 없습니다. 예: ollama pull bge-m3", "Connected, but there is no embedding model. Example: ollama pull bge-m3"),
                    };
                }

                try
                {
                    float[][] vectors = await client.EmbedAsync(new[] { "connection check" }, cancellation, 0).ConfigureAwait(false);
                    int dims = vectors[0].Length;
                    return new EmbeddingConnectionResult
                    {
                        Ok = true,
                        Models = names,
                        Dimensions = dims,
                        Message = UiText.T("연결했습니다. " + model + " (차원 " + dims + ")", "Connected. " + model + " (" + dims + " dimensions)"),
                    };
                }
                catch (ProviderException ex)
                {
                    Logger.Info("Embedding check failed: " + ex.Kind + (ex.StatusCode.HasValue ? " (HTTP " + ex.StatusCode + ")" : ""));
                    return new EmbeddingConnectionResult { Ok = false, Models = names, Message = Describe(ex) };
                }
                catch (OperationCanceledException)
                {
                    return Fail(UiText.T("확인을 취소했습니다.", "The check was cancelled."));
                }
            }
        }

        private static string KeyOf(EmbeddingConnectionInfo info)
        {
            string typed = (info.TypedKey ?? "").Trim();
            if (typed.Length > 0) return typed;

            string plain;
            return !string.IsNullOrEmpty(info.StoredKey) && SecretProtector.TryUnprotect(info.StoredKey, out plain) ? plain : null;
        }

        private static string Describe(ProviderException error)
        {
            switch (error.Kind)
            {
                case ProviderErrorKind.Network:
                case ProviderErrorKind.Timeout:
                    return UiText.T("서버에 연결할 수 없습니다. Ollama가 실행 중인지, 주소가 맞는지 확인해 주세요.",
                                    "Cannot reach the server. Check that Ollama is running and the address is right.");
                case ProviderErrorKind.Auth:
                    return UiText.T("서버가 키를 받지 않았습니다. API 키를 확인해 주세요.", "The server refused the key. Check the API key.");
                case ProviderErrorKind.ModelNotFound:
                    return UiText.T("이 모델이 서버에 없습니다. 예: ollama pull bge-m3", "This model is not on the server. Example: ollama pull bge-m3");
                case ProviderErrorKind.InvalidRequest:
                case ProviderErrorKind.Protocol:
                    return UiText.T("이 모델로 임베딩하지 못했습니다. 임베딩 모델인지 확인해 주세요.",
                                    "Could not embed with this model. Check that it is an embedding model.");
                default:
                    return UiText.T("서버 오류: ", "Server error: ") + error.Kind + (error.StatusCode.HasValue ? " (HTTP " + error.StatusCode + ")" : "");
            }
        }

        private static EmbeddingConnectionResult Fail(string message)
        {
            return new EmbeddingConnectionResult { Ok = false, Message = message };
        }
    }
}
