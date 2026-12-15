using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AIMarkdownPlusPlus.Infrastructure.Abstractions
{
    /// <summary>설정 창이 [연결 확인]으로 보내는 값. 아직 저장하지 않은 값이다.</summary>
    public sealed class EmbeddingConnectionInfo
    {
        /// <summary>OpenAI 호환 엔드포인트("/v1"까지).</summary>
        public string BaseUrl { get; set; }

        /// <summary>고른 모델. 비어 있으면 목록만 받는다.</summary>
        public string Model { get; set; }

        /// <summary>창에 새로 적은 키(평문). 비어 있으면 StoredKey를 쓴다.</summary>
        public string TypedKey { get; set; }

        /// <summary>저장돼 있는 키(암호문). 없거나 지우기로 했으면 null.</summary>
        public string StoredKey { get; set; }
    }

    /// <summary>[연결 확인]의 결과. 사용자에게 보일 글, 임베딩 모델 목록, 고른 모델의 차원 수.</summary>
    public sealed class EmbeddingConnectionResult
    {
        public bool Ok { get; set; }

        public string Message { get; set; }

        public IReadOnlyList<string> Models { get; set; } = new string[0];

        /// <summary>고른 모델에 글 하나를 임베딩해 본 차원 수. 해 보지 못했으면 0.</summary>
        public int Dimensions { get; set; }
    }

    /// <summary>
    /// 설정 창의 [연결 확인]. 모델 목록을 받아 임베딩 모델만 남기고, 고른 모델로 짧은 글을 임베딩해 본다.
    /// Design Ref: workspace-search §7. 설정 창(Infrastructure)은 Core를 모르므로 조립 지점이 구현을 넘긴다. 예외를 내지 않는다.
    /// </summary>
    public interface IEmbeddingProbe
    {
        Task<EmbeddingConnectionResult> CheckAsync(EmbeddingConnectionInfo info, CancellationToken cancellation);
    }
}
