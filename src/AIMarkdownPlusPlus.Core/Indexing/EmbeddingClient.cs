using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AIMarkdownPlusPlus.Core.Providers;
using Newtonsoft.Json.Linq;

namespace AIMarkdownPlusPlus.Core.Indexing
{
    /// <summary>모델 목록의 한 항목. IsEmbedding은 Ollama가 알려 줄 때만 안다(null이면 모름).</summary>
    public sealed class EmbeddingModelInfo
    {
        public EmbeddingModelInfo(string name, bool? isEmbedding)
        {
            Name = name;
            IsEmbedding = isEmbedding;
        }

        public string Name { get; }

        public bool? IsEmbedding { get; }
    }

    /// <summary>
    /// OpenAI 호환 임베딩 서버(Ollama, LM Studio 등). Design Ref: workspace-search §5.4, §7
    ///
    /// POST {base}/embeddings { model, input: [...] } → data[i].embedding.
    /// 모델 목록은 GET {base}/models. 주소가 Ollama이면 /api/tags의 capabilities로 임베딩 모델만 고른다.
    /// 보내는 글은 로그에 남기지 않는다.
    /// </summary>
    public sealed class EmbeddingClient
    {
        /// <summary>이름으로 임베딩 모델을 짐작할 때 보는 낱말. Ollama가 아닐 때만 쓴다.</summary>
        private static readonly string[] EmbeddingNameHints =
        {
            "embed", "bge-", "e5-", "gte-", "minilm", "nomic-embed", "mxbai-embed", "snowflake-arctic-embed", "granite-embedding", "text-embedding-",
        };

        private readonly HttpSender _sender;
        private readonly string _baseUrl;
        private readonly string _key;

        public EmbeddingClient(HttpSender sender, string baseUrl, string model, string key = null)
        {
            _sender = sender ?? throw new ArgumentNullException(nameof(sender));
            _baseUrl = (baseUrl ?? "").Trim().TrimEnd('/');
            Model = (model ?? "").Trim();
            _key = string.IsNullOrWhiteSpace(key) ? null : key.Trim();
        }

        public string Model { get; }

        /// <summary>주소가 이 PC(localhost, 127.x, ::1)인가. 아니면 문서를 밖으로 보내기 전에 묻는다.</summary>
        public static bool IsLocal(string baseUrl)
        {
            Uri uri;
            if (!Uri.TryCreate((baseUrl ?? "").Trim(), UriKind.Absolute, out uri)) return false;
            string host = uri.Host.Trim('[', ']');
            return string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
                   host.StartsWith("127.", StringComparison.Ordinal) || host == "::1";
        }

        /// <summary>올바른 http(s) 주소인가.</summary>
        public static bool IsValidBaseUrl(string baseUrl)
        {
            Uri uri;
            return Uri.TryCreate((baseUrl ?? "").Trim(), UriKind.Absolute, out uri) &&
                   (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }

        /// <summary>
        /// 모델마다 검색어 앞에 붙일 말. 문서 조각에는 붙이지 않는다. Design Ref: workspace-search §5.4
        /// </summary>
        public static string QueryPrefix(string model)
        {
            string name = (model ?? "").ToLowerInvariant();
            if (name.StartsWith("embeddinggemma", StringComparison.Ordinal)) return "task: search result | query: ";
            if (name.StartsWith("qwen3-embedding", StringComparison.Ordinal)) return "Instruct: Given a search query, retrieve relevant passages\nQuery: ";
            return "";
        }

        /// <summary>이름만 보고 임베딩 모델 같은가.</summary>
        public static bool LooksLikeEmbeddingModel(string name)
        {
            string lower = (name ?? "").ToLowerInvariant();
            return EmbeddingNameHints.Any(hint => lower.Contains(hint));
        }

        /// <summary>글들을 임베딩한다. 결과는 입력과 같은 순서다.</summary>
        public async Task<float[][]> EmbedAsync(IReadOnlyList<string> inputs, CancellationToken cancellation, int maxRetries = HttpSender.MaxRetries)
        {
            if (inputs == null || inputs.Count == 0) return new float[0][];

            string body = new JObject
            {
                ["model"] = Model,
                ["input"] = new JArray(inputs.Cast<object>().ToArray()),
            }.ToString(Newtonsoft.Json.Formatting.None);

            using (HttpResponseMessage response = await _sender.SendAsync(
                       () => Request(HttpMethod.Post, _baseUrl + "/embeddings", body), DescribeError, cancellation, maxRetries)
                   .ConfigureAwait(false))
            {
                string text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                JToken data;
                try
                {
                    data = JObject.Parse(text)["data"];
                }
                catch (Exception ex) when (ex is Newtonsoft.Json.JsonException || ex is InvalidCastException)
                {
                    throw new ProviderException(ProviderErrorKind.Protocol, (int)response.StatusCode, ex);
                }
                if (data == null || data.Type != JTokenType.Array) throw new ProviderException(ProviderErrorKind.Protocol, (int)response.StatusCode);

                var result = new float[inputs.Count][];
                int position = 0;
                foreach (JToken item in data)
                {
                    int index = (int?)item["index"] ?? position;
                    position++;
                    JToken embedding = item["embedding"];
                    if (index < 0 || index >= result.Length || embedding == null || embedding.Type != JTokenType.Array)
                    {
                        throw new ProviderException(ProviderErrorKind.Protocol, (int)response.StatusCode);
                    }
                    result[index] = embedding.Select(value => (float)value).ToArray();
                }
                if (result.Any(vector => vector == null || vector.Length == 0)) throw new ProviderException(ProviderErrorKind.Protocol, (int)response.StatusCode);
                return result;
            }
        }

        /// <summary>
        /// 모델 목록. Ollama면 임베딩 모델만(IsEmbedding = true), 아니면 전체 목록(IsEmbedding = null).
        /// </summary>
        public async Task<IReadOnlyList<EmbeddingModelInfo>> ListModelsAsync(CancellationToken cancellation)
        {
            List<EmbeddingModelInfo> ollama = await TryOllamaModelsAsync(cancellation).ConfigureAwait(false);
            if (ollama != null) return ollama;

            using (HttpResponseMessage response = await _sender.SendAsync(
                       () => Request(HttpMethod.Get, _baseUrl + "/models", null), DescribeError, cancellation, 0)
                   .ConfigureAwait(false))
            {
                string text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                try
                {
                    JToken data = JObject.Parse(text)["data"];
                    var names = data == null ? new List<string>() : data.Select(item => (string)item["id"]).Where(name => !string.IsNullOrEmpty(name)).ToList();
                    return names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                        .Select(name => new EmbeddingModelInfo(name, null)).ToList();
                }
                catch (Exception ex) when (ex is Newtonsoft.Json.JsonException || ex is InvalidCastException)
                {
                    throw new ProviderException(ProviderErrorKind.Protocol, (int)response.StatusCode, ex);
                }
            }
        }

        /// <summary>Ollama의 /api/tags. Ollama가 아니거나 응답이 없으면 null.</summary>
        private async Task<List<EmbeddingModelInfo>> TryOllamaModelsAsync(CancellationToken cancellation)
        {
            string root = _baseUrl.EndsWith("/v1", StringComparison.OrdinalIgnoreCase) ? _baseUrl.Substring(0, _baseUrl.Length - 3) : _baseUrl;
            try
            {
                using (HttpResponseMessage response = await _sender.SendAsync(
                           () => Request(HttpMethod.Get, root + "/api/tags", null), DescribeError, cancellation, 0)
                       .ConfigureAwait(false))
                {
                    JToken models = JObject.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false))["models"];
                    if (models == null || models.Type != JTokenType.Array) return null;

                    var result = new List<EmbeddingModelInfo>();
                    foreach (JToken model in models)
                    {
                        string name = (string)model["name"] ?? (string)model["model"];
                        if (string.IsNullOrEmpty(name)) continue;
                        JToken capabilities = model["capabilities"];
                        bool? embedding = capabilities != null && capabilities.Type == JTokenType.Array
                            ? capabilities.Values<string>().Contains("embedding")
                            : (bool?)null;
                        if (embedding == false) continue;
                        result.Add(new EmbeddingModelInfo(name, embedding));
                    }
                    return result.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToList();
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is ProviderException || ex is Newtonsoft.Json.JsonException || ex is InvalidCastException)
            {
                return null;
            }
        }

        private HttpRequestMessage Request(HttpMethod method, string url, string json)
        {
            var request = new HttpRequestMessage(method, url);
            if (_key != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _key);
            if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return request;
        }

        /// <summary>상태 코드와 오류 본문 → 실패의 종류. OpenAI 형식({error:{message}})과 Ollama 형식({error:"..."})을 다 읽는다.</summary>
        internal static ProviderException DescribeError(int status, string body, HttpResponseHeaders headers)
        {
            string message = null;
            try
            {
                JToken error = JObject.Parse(body ?? "")["error"];
                message = error == null ? null : error.Type == JTokenType.String ? (string)error : (string)error["message"];
            }
            catch (Exception ex) when (ex is Newtonsoft.Json.JsonException || ex is InvalidCastException)
            {
            }

            string lower = (message ?? "").ToLowerInvariant();
            ProviderErrorKind kind;
            if (status == 401 || status == 403) kind = ProviderErrorKind.Auth;
            else if (status == 404 || lower.Contains("not found")) kind = ProviderErrorKind.ModelNotFound;
            else if (status == 413 || lower.Contains("context length") || lower.Contains("too long")) kind = ProviderErrorKind.TooLarge;
            else if (status == 429) kind = ProviderErrorKind.RateLimit;
            else if (status == 503 || status == 529) kind = ProviderErrorKind.Overloaded;
            else if (status >= 500) kind = ProviderErrorKind.Server;
            else kind = ProviderErrorKind.InvalidRequest;

            return new ProviderException(kind, status) { ServerMessage = message };
        }
    }
}
