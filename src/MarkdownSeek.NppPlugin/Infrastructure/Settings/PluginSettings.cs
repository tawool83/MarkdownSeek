using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace MarkdownSeek.Infrastructure.Settings
{
    public enum ThemeMode
    {
        FollowNpp,
        Light,
        Dark,
    }

    public enum PdfOrientation
    {
        Portrait,
        Landscape,
    }

    public enum PdfPageSize
    {
        A3,
        A4,
        A5,
        Letter,
        Legal,
    }

    /// <summary>
    /// 플러그인 설정. Design Ref: §3.1
    /// settings.json에 그대로 저장된다. 원본 MarkdownViewer++의 INI 설정은 읽지 않는다.
    /// </summary>
    public sealed class PluginSettings
    {
        public const int CurrentSchemaVersion = 4;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;

        // 일반
        public ThemeMode Theme { get; set; } = ThemeMode.FollowNpp;

        /// <summary>화면 언어: "auto"(Windows 표시 언어), "ko", "en". Notepad++를 다시 켜면 적용된다.</summary>
        public string UiLanguage { get; set; } = "auto";
        public bool SyncScroll { get; set; } = true;

        /// <summary>Notepad++ 도구 모음에 미리보기·검색·문법 예시 단추를 둔다. Notepad++를 다시 켜면 적용된다.</summary>
        public bool ToolbarIcons { get; set; } = true;

        /// <summary>렌더링할 확장자. 쉼표로 구분한다. 비어 있으면 모든 파일.</summary>
        public string FileExtensions { get; set; } = "";

        /// <summary>저장 전 문서("new 1")도 렌더링할지.</summary>
        public bool IncludeNewFiles { get; set; } = true;

        public string CustomCss { get; set; } = "";

        /// <summary>
        /// 문서의 http(s) 이미지를 요청할지. 기본값은 꺼짐이다.
        /// Plan NFR: AI 기능이 꺼져 있으면 외부로 나가는 네트워크 호출이 없다.
        /// </summary>
        public bool AllowRemoteImages { get; set; }

        // 내보내기
        public PdfOrientation PdfOrientation { get; set; } = PdfOrientation.Portrait;
        public PdfPageSize PdfPageSize { get; set; } = PdfPageSize.A4;

        /// <summary>PDF 여백(mm). 좌, 상, 우, 하 순서.</summary>
        public int[] PdfMarginsMm { get; set; } = { 5, 5, 5, 5 };

        public bool OpenPdfAfterExport { get; set; }
        public bool OpenHtmlAfterExport { get; set; }

        // 작업 폴더와 검색. Design Ref: workspace-search §6

        /// <summary>
        /// 작업 폴더의 절대 경로. 비어 있으면 지정하지 않은 것이다. Design Ref: workspace-chat §3.3
        /// 쓸 수 있는 경로인지는 여기서 검사하지 않는다(폴더가 잠시 없을 수 있다).
        /// </summary>
        public string WorkFolder { get; set; } = "";

        /// <summary>
        /// 검색할 파일 확장자. 단어 검색과 색인이 함께 쓴다. 쉼표로 구분한다. 비우면 기본값(md, markdown, txt, sql).
        /// 미리보기할 확장자(FileExtensions)와는 따로다.
        /// </summary>
        public string SearchFileExtensions { get; set; } = DefaultSearchFileExtensions;

        /// <summary>Core의 SearchFileTypes.Default와 같다(Infrastructure는 Core를 쓰지 않으므로 따로 둔다. 테스트가 맞춰 본다).</summary>
        public const string DefaultSearchFileExtensions = "md, markdown, txt, sql";

        /// <summary>
        /// 이전 설정(스키마 3까지)의 "AI가 읽을 확장자". 읽을 때만 쓰고 SearchFileExtensions로 옮긴다. 저장하지 않는다.
        /// </summary>
        [JsonProperty("ToolFileExtensions", NullValueHandling = NullValueHandling.Ignore)]
        public string LegacyToolFileExtensions { get; set; }

        public bool ShouldSerializeLegacyToolFileExtensions() => false;

        /// <summary>
        /// 의미 검색(임베딩 색인). 기본값은 꺼짐이다. 꺼져 있으면 외부로 나가는 네트워크 호출이 없다.
        /// </summary>
        public bool SemanticEnabled { get; set; }

        public const string DefaultEmbeddingBaseUrl = "http://localhost:11434/v1";
        public const string DefaultEmbeddingModel = "bge-m3";
        public const int DefaultIndexMaxFileKb = 1024;
        public const int MinIndexMaxFileKb = 16;
        public const int MaxIndexMaxFileKb = 10240;

        /// <summary>임베딩 서버(OpenAI 호환). "/v1"까지 적는다.</summary>
        public string EmbeddingBaseUrl { get; set; } = DefaultEmbeddingBaseUrl;

        public string EmbeddingModel { get; set; } = DefaultEmbeddingModel;

        /// <summary>이보다 큰 파일은 색인하지 않는다(KB).</summary>
        public int IndexMaxFileKb { get; set; } = DefaultIndexMaxFileKb;

        /// <summary>뜻 결과를 얼마나 넓게 보일지: "narrow", "normal", "wide", "custom". 색인과는 상관없다.</summary>
        public string SemanticRange { get; set; } = "normal";

        /// <summary>"custom"일 때: 1위 점수와의 차이가 이 값 이내인 문서만(0.01~0.5).</summary>
        public double SemanticGap { get; set; } = 0.08;

        /// <summary>"custom"일 때: 뜻 결과 최대 문서 수(1~100).</summary>
        public int SemanticMaxResults { get; set; } = 10;

        /// <summary>ProtectedKeys에서 임베딩 서버 키의 이름.</summary>
        public const string EmbeddingKeyName = "embedding";

        /// <summary>
        /// 이름 → DPAPI로 암호화한 API 키(base64). 평문 키는 어디에도 저장하지 않는다.
        /// 값은 SecretProtector로만 만들고 푼다. 지금은 EmbeddingKeyName 하나만 쓴다.
        /// </summary>
        public Dictionary<string, string> ProtectedKeys { get; set; } = new Dictionary<string, string>();

        /// <summary>"작업 폴더의 문서가 외부로 전송된다"는 확인을 받은 호스트 이름. Design Ref: workspace-search §8.1</summary>
        public List<string> EmbeddingNoticeAccepted { get; set; } = new List<string>();

        // 진단
        public bool DevToolsEnabled { get; set; }

        /// <summary>파일에서 읽은 값 중 쓸 수 없는 것을 기본값으로 되돌린다.</summary>
        public void Normalize()
        {
            if (FileExtensions == null) FileExtensions = "";
            if (CustomCss == null) CustomCss = "";
            UiLanguage = (UiLanguage ?? "").Trim().ToLowerInvariant();
            if (UiLanguage != "ko" && UiLanguage != "en") UiLanguage = "auto";
            WorkFolder = (WorkFolder ?? "").Trim();

            // 4: 이전 "AI가 읽을 확장자"를 검색할 확장자로 옮긴다. 이번에 처음 읽는 파일에서만 온다.
            if (SchemaVersion < 4 && !string.IsNullOrWhiteSpace(LegacyToolFileExtensions))
            {
                SearchFileExtensions = LegacyToolFileExtensions;
            }
            LegacyToolFileExtensions = null;
            SearchFileExtensions = string.IsNullOrWhiteSpace(SearchFileExtensions)
                ? DefaultSearchFileExtensions
                : SearchFileExtensions.Trim();

            EmbeddingBaseUrl = string.IsNullOrWhiteSpace(EmbeddingBaseUrl) ? DefaultEmbeddingBaseUrl : EmbeddingBaseUrl.Trim();
            EmbeddingModel = (EmbeddingModel ?? "").Trim();
            SemanticRange = (SemanticRange ?? "").Trim().ToLowerInvariant();
            if (SemanticRange != "narrow" && SemanticRange != "wide" && SemanticRange != "custom") SemanticRange = "normal";
            SemanticGap = double.IsNaN(SemanticGap) || SemanticGap <= 0 ? 0.08 : Math.Max(0.01, Math.Min(0.5, Math.Round(SemanticGap, 2)));
            SemanticMaxResults = SemanticMaxResults <= 0 ? 10 : Math.Min(100, SemanticMaxResults);
            IndexMaxFileKb = IndexMaxFileKb <= 0
                ? DefaultIndexMaxFileKb
                : Math.Max(MinIndexMaxFileKb, Math.Min(MaxIndexMaxFileKb, IndexMaxFileKb));

            if (ProtectedKeys == null) ProtectedKeys = new Dictionary<string, string>();
            // 4: 채팅 공급자(claude, openai-compatible)의 키는 더 쓰지 않는다. 남겨 두지 않는다.
            foreach (string name in new List<string>(ProtectedKeys.Keys))
            {
                if (name != EmbeddingKeyName) ProtectedKeys.Remove(name);
            }
            if (EmbeddingNoticeAccepted == null) EmbeddingNoticeAccepted = new List<string>();

            // 2: ActiveTab이 없어지고(채팅이 별도 패널이 됐다) WorkFolder가 생겼다. 이전 파일의 ActiveTab은 읽을 때 버려진다.
            // 3: AI 공급자 설정이 생겼다(4에서 채팅과 함께 없어졌다).
            // 4: 채팅이 없어지고 검색 패널이 됐다. AiEnabled, AiProvider, 모델, ToolReadLines, AiNoticeAccepted는
            //    읽을 때 버려진다. 의미 검색 설정이 생겼다. Design Ref: workspace-search §6
            SchemaVersion = CurrentSchemaVersion;
            if (!Enum.IsDefined(typeof(ThemeMode), Theme)) Theme = ThemeMode.FollowNpp;
            if (!Enum.IsDefined(typeof(PdfOrientation), PdfOrientation)) PdfOrientation = PdfOrientation.Portrait;
            if (!Enum.IsDefined(typeof(PdfPageSize), PdfPageSize)) PdfPageSize = PdfPageSize.A4;

            if (PdfMarginsMm == null || PdfMarginsMm.Length != 4)
            {
                PdfMarginsMm = new[] { 5, 5, 5, 5 };
            }
            else
            {
                for (int i = 0; i < PdfMarginsMm.Length; i++)
                {
                    PdfMarginsMm[i] = Math.Max(0, Math.Min(100, PdfMarginsMm[i]));
                }
            }
        }
    }
}
