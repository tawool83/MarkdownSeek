# workspace-search Design Document

> **Summary**: AI 채팅을 지우고 채팅 패널을 검색 패널로 바꾼다. 단어 검색은 파일을 직접 읽어 즉시 하고, 뜻 검색은 로컬 임베딩 색인으로 한다. 색인은 조각의 내용을 열쇠로 벡터를 저장해, 파일 이름 변경·이동·복사에는 임베딩을 다시 하지 않는다.
>
> **Project**: AIMarkdownPlusPlus
> **Author**: tawool83
> **Date**: 2026-12-15
> **Status**: Implemented (module-16 ~ 21)
> **Planning Doc**: [workspace-search.plan.md](../../01-plan/features/workspace-search.plan.md)
> **선행 설계**: [ai-workspace-chat.design.md](ai-workspace-chat.design.md). 패널 구조(§3.1 모듈 선언), 작업 폴더(§3.4 `WorkspacePath`, `WorkspaceScanner`), 폴더 창 연동(§4.5)은 그대로 유효하다. C(§14), E(§15)는 폐기, D(§12.2, §16)는 이 문서가 대체한다.

---

## Context Anchor

| Key | Value |
|-----|-------|
| **WHY** | 작업 폴더의 문서를 단어와 뜻으로 빠르게 찾는다. 목록을 보고 골라 연다. |
| **WHO** | 본인 1명. 회사 PC(i7-12700, 64GB, GPU 없음), 노트북(i5-1235U, 16GB). Notepad++ x64. |
| **RISK** | ① CPU 임베딩이 느리다(노트북 조각당 2.5~2.9초). ② 이름 변경·이동을 놓치면 다시 임베딩하거나 유령 결과가 남는다. ③ 뜻과 단어 결과를 합치는 기준. |
| **SUCCESS** | 단어 검색 0.3초 안. 뜻이 같은 문서가 상위 10개 안. 이름 변경·이동·복사에 임베딩 호출 0번. 추가·삭제·수정 자동 반영. 꺼도 이어서 색인. |
| **SCOPE** | module-16 채팅 제거 → 17 단어 검색 → 18 색인 Core → 19 색인 작업·감시·진행 → 20 뜻 + 단어 → 21 마무리 |

---

## 1. 확인한 사실 (2026-12-15, Ollama 0.40.22, 이 노트북)

| 항목 | 결과 |
|------|------|
| `GET /v1/models` | 이름만 준다. 임베딩 모델인지 알 수 없다 |
| `GET /api/tags` (Ollama 고유) | 모델마다 `capabilities`를 준다. `bge-m3`는 `["embedding"]`, `details.embedding_length` 1024 |
| `POST /v1/embeddings` | `input` 배열로 여러 글을 한 번에. 1,024차원, `usage.prompt_tokens` |
| 속도 (`bge-m3` F16, CPU) | 1,000자 조각 하나 2.5 ~ 2.9초. 8개 묶음 19.7초, 32개 묶음 92.5초. 묶어도 크게 빨라지지 않는다 |
| 검색어 하나 (`DB 장애` 같은 짧은 글) | 약 2.1초. 글 길이와 거의 상관없이 글 하나에 2초 남짓 든다. `num_ctx`를 512로 줄여도 같다 |

그래서 뜻 결과는 단어 결과보다 약 2초 늦게 온다. 단어 결과를 먼저 보여 주고 뜻 결과가 오면 합친다(§10, §11).
문서 1,000개(조각 약 3,000개)면 노트북에서 처음 색인에 2시간이 넘는다. 그래서 색인은 오래 걸리는 백그라운드 작업이고,
진행이 보이고, 언제 멈춰도 한 데까지 남으며, 그 뒤로는 **바뀐 조각만** 다시 한다. 단어 검색은 색인을 기다리지 않는다.

## 2. 남기는 것과 지우는 것 (module-16)

| 구분 | 대상 |
|------|------|
| 남긴다 | 미리보기(Viewer) 전부, 패널·메뉴 구조(`Infrastructure/Modules`, `Docking`, `Web`), `WorkspaceController`(→ `Search/`로 옮김), `Core/Workspace`, `Core/Tasks/TextFiles`(→ `Core/Search`, 인코딩 판별), `ToolFileTypes`(→ `Core/Workspace/SearchFileTypes`), `HttpSender`, `ProviderException`, `SecretProtector`, `RecordStore`, `IAiConnectionProbe`(→ 임베딩 연결 확인) |
| 지운다 | `Chat/` 중 `WorkspaceController` 밖의 전부(`ChatController`, `ChatSession`, `ChatHistoryStore`, `ChatContextBuilder`, `ChatRenderer`, `ChatText`, `ProviderFactory`, `ChatModule`, `ChatManifest`), `Core/Providers`의 `ChatModels`, `ClaudeProvider`, `OpenAiCompatibleProvider`, `SseReader`, `Core/Tasks`의 `WorkspaceTools`, `Changes`, `BackupStore`, `assets/chat.html`, `js/chat*.js`, `css/chat.css`, 시험 `ChatTests`, `ProviderTests`, `ToolTests` |
| 바꾼다 | `PluginSettings`(아래 §6), `SettingsDialog`의 AI 탭 → "검색" 탭, `PluginRoot`의 채팅 연결, `SmokeProbe`의 채팅 확인, `LocalizationTests`·`ArchitectureTests`의 채팅 항목, `i18n.js`의 채팅 글 |
| 사용자 데이터 | `chats\`, `backups\` 폴더는 지우지 않는다(사용자의 대화 기록이다). README에 위치와 지워도 된다는 안내 |

`MarkdownRenderer`가 채팅 답변용으로 공용 위치에 옮겨졌던 것은 그대로 둔다(미리보기가 쓴다).

**AI 기능 사용 토글을 없앤다.** 검색 패널과 작업 폴더 메뉴는 항상 있다. 단어 검색은 네트워크를 쓰지 않는다.
네트워크를 쓰는 것은 "의미 검색 사용"을 켰을 때의 임베딩 호출뿐이다(1단계의 "AI를 끄면 네트워크 호출이 없다"는 이 토글이 이어받는다).

## 3. 구조

```
Core/
├─ Workspace/             WorkspacePath, WorkspaceScanner, NativeFiles,
│                         SearchFileTypes (검색할 확장자, ToolFileTypes의 새 이름. 스캐너가 쓰므로 여기 둔다)
├─ Search/
│  ├─ TextFiles           인코딩 판별과 읽기 (Core/Tasks에서 옮김)
│  ├─ TextCache           파일 내용 캐시. 크기·수정 시각으로 무효화. 상한 200MB
│  ├─ KeywordQuery        검색어 해석: 단어(AND), "구절", 대소문자 무시
│  ├─ KeywordSearch       파일 이름·본문에서 찾기, 일치한 줄, 점수
│  └─ ResultMerger        단어 결과 + 뜻 결과 → 한 목록 (순위 합치기)
├─ Indexing/
│  ├─ DocumentChunker     md는 제목 단위, txt는 빈 줄 단위. 조각 1,200자 이하
│  ├─ ChunkKey            임베딩에 보내는 글의 SHA-256 앞 16바이트
│  ├─ VectorStore         조각 열쇠 → 벡터. vectors.bin (추가만, 가끔 정리)
│  ├─ IndexManifest       경로 → 파일 정보와 조각 목록(열쇠, 줄 범위, 제목)
│  ├─ IndexPlanner        폴더와 manifest 비교 → 추가·바뀜·지움·이름 바뀜
│  ├─ SemanticSearch      질문 벡터와 내적 → 조각 상위 N → 문서 단위로
│  └─ EmbeddingClient     POST {base}/embeddings, 모델 목록(/models + Ollama /api/tags)
└─ Providers/             HttpSender, ProviderException만 남는다

NppPlugin/Search/
├─ SearchManifest         패널 "검색", 메뉴 셋
├─ SearchModule           메시지 연결
├─ WorkspaceController    (Chat에서 옮김) 작업 폴더 지정과 상태
├─ SearchController       검색어 → 단어 검색(즉시) + 뜻 검색(뒤따라) → 결과
├─ IndexService           색인 작업. 일꾼 스레드 하나, 대기열, 일시정지·중지·이어 하기
└─ IndexWatcher           FileSystemWatcher + Notepad++ 저장·이름 변경 알림 → 3초 모아 대기열에

assets/search.html, js/search.js, js/search-app.js, css/search.css
```

의존: `Core/Search`와 `Core/Indexing`은 `Core/Workspace`와 `Core/Providers`(HTTP)만 본다. UI, WinForms, Notepad++를 모른다.

## 4. 단어 검색 (module-17)

- **검색어**: 공백으로 나눈 단어를 모두 포함하는 문서(AND). `"큰 따옴표"`는 붙은 구절. 대소문자 무시(`OrdinalIgnoreCase`).
  한글은 형태소 분석 없이 부분 문자열로 찾는다(`장애`는 `장애가`에도 맞는다).
- **대상**: 작업 폴더의 검색할 확장자 파일(기본 `md, markdown, txt, sql`), 파일 하나 10MB 이하. 제외 규칙은 `WorkspaceScanner`와 같다.
- **파일 이름**: 단어가 파일 이름(확장자 뺀 것)이나 상대 경로에 있으면 그 단어는 맞은 것으로 친다.
- **점수**(단어 결과 안의 순서): 파일 이름에 맞은 단어 수 × 10 + 폴더 경로에만 맞은 단어 수 × 2 + 제목 줄(`#`)에 맞은 수 × 3 + 본문에 맞은 횟수(파일당 20까지). 같으면 최근 수정 순.
- **보여 주는 줄**: 처음 맞은 줄부터 최대 3줄. 줄은 앞뒤를 잘라 120자 안에, 맞은 부분은 강조할 위치(시작, 길이)를 함께 보낸다.
- **속도**: `TextCache`가 파일 내용을 메모리에 둔다(크기·수정 시각이 같으면 다시 읽지 않는다). 첫 검색은 파일을 읽느라 느릴 수 있다.
  검색은 백그라운드에서 하고, 새 검색어가 오면 앞의 것을 취소한다. 결과는 200개까지.
- **입력**: 입력이 250ms 멈추면 찾는다. 두 글자 미만이면 찾지 않는다(한 글자 한글은 예외 없이 두 글자부터).

## 5. 색인 (module-18)

### 5.1 조각

- md: `#` ~ `######` 제목에서 나눈다(코드 펜스 안의 `#`은 제목이 아니다). 앞머리(front matter `---`)는 첫 조각에 붙인다.
  한 절이 1,200자를 넘으면 빈 줄에서, 그래도 넘으면 줄에서 나눈다. 80자보다 짧은 절은 다음 절과 합친다.
- txt 등: 빈 줄 단위로 모아 1,200자까지.
- **임베딩에 보내는 글 = 제목 경로 한 줄 + 본문.** 파일 경로와 파일 이름은 넣지 않는다.
  넣으면 이름을 바꿀 때마다 모든 조각의 열쇠가 바뀌어 다시 임베딩해야 한다(사용자 요구 1). 파일 이름은 단어 검색이 맡는다.
- **조각 열쇠** = 보내는 글의 SHA-256 앞 16바이트. 모델 이름은 열쇠에 넣지 않는다(색인 하나가 모델 하나다).

### 5.2 저장 (작업 폴더마다 `index\{폴더 해시}\`)

| 파일 | 내용 |
|------|------|
| `manifest.json` | `version`, `root`, `model`, `dims`, `files`: 상대 경로 → `{size, mtime, sha256, chunks: [{key, start, end, heading}]}`, `failed`: 경로 → 이유 |
| `vectors.bin` | 머리(표식, 차원) + 기록 `[열쇠 16바이트][float32 × 차원]`. 길이 1로 맞춘 벡터. **추가만 한다** |

- 읽을 때 `vectors.bin`을 모두 메모리에 올린다(열쇠 → 벡터). 3,000조각이면 12MB, 30,000조각이면 120MB.
- manifest는 파일 하나를 끝낼 때마다 저장한다(임시 파일에 쓰고 바꾸기). 벡터를 먼저 덧붙이고 manifest를 나중에 쓰므로,
  중간에 꺼져도 manifest가 가리키는 벡터는 항상 있다. 가리키지 않는 벡터는 남아도 해가 없다.
- **정리**: manifest가 가리키지 않는 기록이 전체의 30%를 넘고 1,000개 이상이면, 색인이 쉬는 동안 새 파일로 다시 쓴다.
- 본문은 저장하지 않는다. 결과의 발췌는 그때 파일에서 읽는다.
- 폴더 해시 = 작업 폴더 `Root`(소문자)의 SHA-256 앞 16자. 색인은 작업 폴더 안에 아무것도 만들지 않는다.

### 5.3 바뀐 것 찾기 (IndexPlanner)

| 경우 | 알아내는 방법 | 하는 일 | 임베딩 |
|------|---------------|---------|--------|
| 그대로 | 크기·수정 시각이 manifest와 같다 | 없음 | 0 |
| 시각만 바뀜 (OneDrive 등) | 크기·시각이 다르지만 SHA-256이 같다 | 시각만 고친다 | 0 |
| **이름 바뀜·이동** | 감시의 이름 변경 이벤트(파일·폴더). 놓쳤으면: 새 경로의 SHA-256이 사라진 경로의 것과 같다 | manifest의 경로만 바꾼다. 폴더면 그 아래 경로를 모두 바꾼다 | 0 |
| 복사 | 새 경로의 조각 열쇠가 이미 벡터에 있다 | manifest에 경로 추가 | 0 |
| 수정 | SHA-256이 다르다 | 다시 나눈다. 열쇠가 이미 있는 조각은 그대로 쓰고 **새 조각만** 임베딩 | 바뀐 조각 수 |
| 추가 | manifest에 없는 경로 | 나눠서 새 조각만 임베딩 | 새 조각 수 |
| 삭제 | 폴더에 없는 경로(이름 변경으로 짝지어지지 않은 것) | manifest에서 뺀다. 벡터는 정리 때 사라진다 | 0 |
| 이름 바꾸고 고침 | 해시가 달라 짝지어지지 않는다 → 삭제 + 추가 | 열쇠가 같은 조각은 다시 쓰므로 고친 조각만 임베딩 | 바뀐 조각 수 |

이름 변경을 이벤트로 알면 파일을 읽지도 않는다. 이벤트를 놓쳐도 조각 열쇠 덕에 임베딩은 하지 않는다(파일을 읽고 나누는 비용만 든다).

### 5.4 뜻 검색

- 검색어를 임베딩한다(모델별 앞말: `bge-m3` 없음, `embeddinggemma` `task: search result | query: `, `qwen3-embedding` `Instruct: Given a search query, retrieve relevant passages\nQuery: `). 표에 없는 모델은 붙이지 않는다.
- 모든 조각과 내적 → 상위 100조각 → 문서 단위로 묶어 문서 점수 = 가장 높은 조각 점수. 상위 30문서.
- 문서마다 가장 높은 조각의 제목과 발췌(파일에서 그 줄 범위를 읽어 앞 160자)를 보여 준다.
- 검색어 임베딩은 같은 검색어면 다시 하지 않는다(최근 50개 기억).

## 6. 설정

`PluginSettings`의 스키마를 4로 올린다.

| 지움 | 더함 | 이름만 바꿈 |
|------|------|-------------|
| `AiEnabled`, `AiProvider`, `ClaudeModel`, `OpenAiBaseUrl`, `OpenAiModel`, `ToolReadLines`, `AiNoticeAccepted` | `SemanticEnabled`(기본 꺼짐), `EmbeddingBaseUrl`(`http://localhost:11434/v1`), `EmbeddingModel`(`bge-m3`), `IndexMaxFileKb`(1024), `EmbeddingNoticeAccepted`(외부 주소 확인 기록) | `ToolFileExtensions` → `SearchFileExtensions`(이전 값을 옮긴다) |

`ProtectedKeys`는 남기고 임베딩 키를 `"embedding"`에 둔다. 이전 공급자의 키(`claude`, `openai-compatible`)는 읽을 때 버린다.
이전 파일의 지운 항목은 읽을 때 무시된다(Newtonsoft의 기본 동작). `WorkFolder`는 그대로 쓴다.

**설정 창 "검색" 탭**

| 칸 | 비고 |
|----|------|
| 검색할 확장자 | 단어 검색과 색인이 같은 목록을 쓴다 |
| 의미 검색 사용 (임베딩 색인) | 끄면 아래 칸이 꺼진다. 끄면 색인 작업과 감시가 멈춘다(색인 파일은 남는다) |
| 엔드포인트 / API 키 / 모델 | [연결 확인]이 모델 칸을 임베딩 모델로 채운다(§7) |
| 색인할 파일 크기 상한 | 기본 1MB |
| [색인 지우기] | 이 작업 폴더의 색인을 지운다(확인을 받는다) |

## 7. 임베딩 모델만 고르기

[연결 확인]은 `/models`로 목록을 받고, 주소가 Ollama이면(`/api/tags`가 응답하면) `capabilities`에 `embedding`이 있는 것만 남긴다.
Ollama가 아니면 이름으로 짐작한다(`embed`, `bge-`, `e5-`, `gte-`, `minilm`, `nomic-embed`, `mxbai-embed`, `snowflake-arctic-embed`, `granite-embedding`, `text-embedding-`).
짐작에 걸리는 것이 없으면 전체 목록을 보여 주고 "임베딩 모델인지 확인하지 못했습니다"를 붙인다.
마지막으로, 고른 모델에 짧은 글 하나를 실제로 임베딩해 본다. 차원 수를 여기서 알아 두고 "연결됨 · bge-m3 · 1,024차원"으로 보여 준다.

## 8. 색인 작업 (module-19)

### 8.1 상태

`Off`(설정 꺼짐) · `Planning`(비교 중) · `Running` · `Paused` · `Stopped`(사용자가 중지) · `Done` · `ModelChanged` · `Error`(서버에 닿지 않음).

- 일꾼 스레드 하나, 한 번에 한 폴더. 우선순위 `BelowNormal`.
- 묶음: 조각 2개씩 보낸다(CPU에서는 묶어도 빨라지지 않고, 검색어 임베딩이 덜 기다린다. 검색어가 기다리면 다음 묶음 전에 양보한다). 첫 응답 시간 제한 5분. 서버에 닿지 않으면 30초 뒤 한 번 더, 그래도 안 되면 `Error`.
- 한 파일이 실패하면 `failed`에 이유와 함께 넣고 다음으로 간다. 그 파일이 바뀌면 다시 시도한다.
- 언제 시작하나: 의미 검색을 켰을 때, 작업 폴더를 정했을 때, Notepad++를 켰을 때. 묻지 않고 시작하고 상태 줄에 바로 보인다.
- `ModelChanged`: 저절로 다시 하지 않는다. 상태 줄에 [다시 색인]. 그동안 뜻 검색은 쉬고 단어 검색만 한다.
- 외부 주소(로컬이 아닌 엔드포인트)는 그 설정을 처음 적용할 때(켤 때, 시작할 때) 확인 창. 아니오면 이번 실행 동안 뜻 검색을 끈다: "작업 폴더의 문서 전체가 {호스트}로 전송됩니다. 계속할까요?"

### 8.2 감시 (사용자 요구 2, 지속 감시)

| 방법 | 잡는 것 | 빠지는 것 → 대책 |
|------|---------|-------------------|
| `FileSystemWatcher` (하위 폴더 포함, 이름·크기·수정 시각) | 밖에서 만들기·고치기·지우기·**이름 바꾸기(파일, 폴더)** | 버퍼가 넘치면 이벤트를 잃는다 → `Error` 이벤트에서 전체 비교 |
| Notepad++ `FileSaved`, `FileRenamed` | Notepad++에서 저장·이름 바꾼 것 | 없음 (감시와 겹치면 하나로 합친다) |
| 전체 비교 (`IndexPlanner`) | Notepad++가 꺼져 있던 동안의 변경 | 없음. 시작할 때, 감시 오류 때, [다시 비교] |

- 이벤트는 경로별로 3초 모은다(저장 한 번에 이벤트가 여러 개 온다). 이름 변경은 모으지 않고 바로 manifest에 반영한다.
- 검색할 확장자가 아니면 버린다. 단, 폴더 이름 변경은 받는다. 확장자를 바꿔 대상에서 빠지면 삭제로 본다.
- 감시는 작업 폴더가 있을 때 돈다. 의미 검색이 꺼져 있어도 `TextCache` 무효화를 위해 돈다.
- 구현: `Core/Indexing/FolderWatcher`(설계 초안의 `IndexWatcher`). "."으로 시작하는 폴더 안(.git 등)과 `.tmp`, `~`로 끝나는 임시 파일은 버린다.

### 8.3 작업 폴더를 바꿀 때 (사용자 요구, FR-09)

색인이 `Running`이나 `Paused`이면 폴더를 바꾸기 전에 묻는다. `IDialogService`에 단추 이름을 정하는 `Choose(message, buttons)`를 더한다.

> "notes"의 색인이 진행 중입니다 (120 / 800 파일). 어떻게 할까요?
> [이전 폴더 색인 계속] [색인 중지] [폴더 바꾸지 않음]

| 선택 | 결과 |
|------|------|
| 이전 폴더 색인 계속 | 폴더는 바뀐다. 이전 폴더 색인이 끝까지 돈 뒤 새 폴더 색인이 시작한다(일꾼 하나). 그동안 새 폴더는 단어 검색과, 이미 있던 색인으로 뜻 검색 |
| 색인 중지 | 폴더가 바뀌고 이전 색인은 멈춘다. 한 데까지 저장되어 그 폴더로 돌아오면 이어 한다 |
| 폴더 바꾸지 않음 | 아무것도 바뀌지 않는다 |

설정 창에서 바꾼 작업 폴더는 이미 저장된 뒤라 묻지 않는다(색인 중지와 같다).

## 9. 화면

```
┌ 검색 ──────────────────────────────────────────┐
│ 📁 notes · 문서 812개                [폴더 지정] │   작업 폴더 줄 (지금과 같다)
│ [ 장애 대응 절차                          ] [×] │   검색어
│ ▓▓▓▓▓░░░░ 색인 중 120 / 800 · 약 35분 [자세히] │   색인 상태 줄 (의미 검색을 켰을 때)
│ 결과 23개                                       │
│ ─────────────────────────────────────────────── │
│ 장애-2026-11.md                     단어 · 뜻   │
│ 운영/                                           │
│  12  ## **장애 대응** 순서                      │   맞은 줄 (줄 번호, 강조)
│  31  1차 **대응**은 당직자가                    │
│ ─────────────────────────────────────────────── │
│ DB-다운-회고.md                          뜻     │
│ 회고/2026/                                      │
│  ▸ 원인과 조치 — 서비스가 30분간 응답하지 않아…  │   뜻 결과: 제목 + 발췌
└─────────────────────────────────────────────────┘
```

- 결과(문서)를 누르면 첫 맞은 줄로, 줄을 누르면 그 줄로 연다(`INppHost.OpenFile(path, line)`, 경로는 `TryResolve`를 거친다).
- 키보드: 검색어 칸에서 ↓로 결과로 가고, Enter로 연다. Esc는 검색어를 지운다.
- 결과가 없으면: "결과가 없습니다." 색인 중이면 "뜻 검색은 색인이 끝난 문서에서만 합니다(120 / 800)."
- 작업 폴더가 없으면 검색어 칸 대신 지금의 "작업 폴더를 지정해 주세요" 안내.

**색인 상태 줄**

| 상태 | 글 |
|------|----|
| Running | `색인 중 120 / 800 파일 · 남은 시간 약 35분 [자세히]` + 얇은 막대 |
| Paused, Stopped | `색인 멈춤 120 / 800 파일 [계속] [자세히]` |
| Done | `색인 완료 · 문서 800 · 조각 2,410` (바뀐 파일이 있으면 `바뀐 파일 3개 색인 중`) |
| ModelChanged | `색인의 모델(bge-m3)과 설정의 모델이 다릅니다 [다시 색인]` |
| Error | `색인 서버에 연결할 수 없습니다 (Ollama가 실행 중인지 확인) [다시 시도]` |
| Off | 줄이 없다 |

**색인 상세 화면** — 결과 목록 자리를 덮는다. [닫기]로 돌아간다. (사용자 요구: 파일 수와 진행 상태)

```
┌ 색인 ─────────────────────────────── [닫기] ┐
│ 폴더  D:\notes                               │
│ 모델  bge-m3 · localhost:11434 · 1,024차원   │
│ 상태  색인 중                                │
│ ▓▓▓▓▓▓░░░░░░░░░░░░  120 / 800 파일 (15%)     │
│ 지금  운영/장애-2026-11.md (조각 4 / 9)      │
│ 걸린 시간 6분 · 남은 시간 약 35분            │
│ 전체 800 · 완료 120 · 대기 676 · 실패 4      │
│ 조각 362 (다시 쓴 조각 41) · 건너뜀 12       │
│ ▸ 실패 4                                     │
│ ▸ 대기 중 (앞 20개)                          │
│ [일시정지] [중지] [다시 비교] [처음부터 다시] │
└──────────────────────────────────────────────┘
```

- 남은 시간 = 남은 조각 수(대기 파일은 크기로 어림) × 최근 20개 조각의 평균. 20개 전에는 "계산 중".
- "다시 쓴 조각"은 열쇠가 이미 있어 임베딩하지 않은 조각 수다. 이름 변경·복사가 공짜인지 사용자가 볼 수 있다.
- 상태는 1초에 한 번까지 보낸다. [처음부터 다시]만 확인을 받는다.

## 10. 메시지

| 방향 | 이름 | 내용 |
|------|------|------|
| 웹 → 호스트 | `search.query` | `{ text, id }` |
| 웹 → 호스트 | `search.open` | `{ path, line }` |
| 웹 → 호스트 | `search.index` | `{ action: pause \| resume \| stop \| rescan \| rebuild \| retry }` |
| 웹 → 호스트 | `search.pickWorkspace`, `search.revealWorkspace`, `search.openSettings` | (지금의 chat.* 것과 같다) |
| 호스트 → 웹 | `search.results` | `{ id, phase: keyword \| merged, items: [{ path, folder, name, kinds, lines: [{ line, text, marks }], heading, excerpt }], total, note }` |
| 호스트 → 웹 | `search.indexState` | §9의 상태와 숫자 |
| 호스트 → 웹 | `search.workspace` | 지금의 `chat.workspace`와 같다 |

`id`로 늦게 온 앞 검색의 결과를 버린다. 단어 결과가 먼저 `keyword`로 가고, 뜻 결과가 오면 합친 것이 `merged`로 다시 간다.

## 11. 뜻 + 단어 합치기 (module-20)

점수의 단위가 달라(내적 대 횟수) 점수끼리 더하지 않고 **순위로 합친다**(Reciprocal Rank Fusion).

```
점수(문서) = Σ  1 / (60 + 그 목록에서의 순위)     (단어 목록, 뜻 목록)
```

- 두 목록에 다 있으면 위로 오른다. 표시는 `단어 · 뜻`.
- 뜻 목록에는 너무 먼 것을 넣지 않는다: 1위 점수의 80% 미만인 문서는 뺀다(모델이 달라도 쓸 수 있는 상대 기준). 써 보고 조정한다.
- 단어가 정확히 맞은 문서를 뜻 결과가 밀어내지 않도록, 파일 이름이 맞은 단어 결과는 맨 위에 고정한다.
- 순서: 단어 결과를 먼저 보내고(`phase: "keyword"`, `pending: true`면 웹이 "뜻 검색 중"), 뜻 검색이 끝나면 합친 목록을 다시 보낸다(`phase: "merged"`).
- 뜻으로만 찾은 문서는 가까운 조각의 제목과 발췌(조각 줄 범위에서 제목이 아닌 첫 줄, 160자, 검색어 낱말 강조)를 보인다.
- 색인에는 있지만 지금 폴더에 없는 파일은 뺀다. 뜻 검색이 실패하면 단어 결과를 그대로 두고 안내를 붙인다. 색인이 덜 됐으면 "뜻 결과가 덜 나올 수 있다"고 붙인다.
- 구현: `Core/Search/ResultMerger`(`Merge`, `Excerpt`).

## 12. 오류, 스레드, 로그

- 검색과 색인은 UI 스레드를 막지 않는다. 결과와 상태는 `IUiDispatcher.Post`로 보낸다.
- 감시 이벤트는 다른 스레드에서 온다. 대기열에 넣기만 하고 바로 돌아간다.
- 로그: 파일 수, 조각 수, 임베딩 호출 수, 다시 쓴 조각 수, 걸린 시간, 오류 종류. **경로, 검색어, 내용은 남기지 않는다.**
- 임베딩 서버 오류는 `ProviderException`의 종류로 안내한다(연결 안 됨, 모델 없음 → `ollama pull`, 인증).

## 13. 테스트

| 수준 | 대상 |
|------|------|
| 단위 | 검색어 해석(구절, 빈 칸), 단어 검색(파일 이름, 제목, 점수, 줄 자르기와 강조 위치), `TextCache` 무효화, 나누기(제목, 코드 펜스, 앞머리, 긴 절, 짧은 절 합치기, 줄 범위), 조각 열쇠에 경로가 없는지, `VectorStore` 덧붙이기·읽기·정리·깨진 꼬리, manifest 읽기·쓰기, **계획표 §5.3의 모든 경우와 각 경우의 임베딩 호출 수**, 이름 변경 이벤트(파일, 폴더), 뜻 검색(문서로 묶기, 80% 기준), 순위 합치기, 설정 4로 옮기기(`ToolFileExtensions` → `SearchFileExtensions`, 지운 항목), 폴더 변경 질문 세 경우 |
| 가짜 서버 | `scripts/fake-embedding-server.py`(채팅용 `fake-openai-server.py`는 지웠다): `/v1/embeddings`(낱말을 해시한 64차원 벡터, 같은 낱말이 많으면 가깝다), `/api/tags`(capabilities), `/v1/models` |
| 스모크 | `smoke-test.ps1 -Semantic`: 가짜 임베딩으로 `tests/samples` 사본을 색인하고, 검색 패널에 검색어를 넣어 합친 결과에 뜻 결과가 있는지 본다. 이름 변경에 임베딩이 늘지 않는 것은 단위 시험(`IndexServiceTests`)이 본다 |
| 구조 | 웹 메시지 종류마다 처리기는 하나(`bridge.js`는 두 번째 등록에서 예외를 던져 페이지가 뜨지 않는다) |
| 사람 | 실제 `bge-m3`로 노트 폴더. 처음 색인 시간, 진행 화면, Notepad++를 끈 뒤 이어 하기, 탐색기에서 이름 바꾸기·폴더 옮기기·지우기·복사, 뜻이 같은 질문 5개 |

## 14. module

| module | 내용 | 끝났을 때 되는 것 | FR |
|--------|------|-------------------|----|
| module-16 | 채팅 지우기(§2), 패널을 "검색"으로(빈 검색 화면 + 작업 폴더 줄), 설정 4, 설정 탭 "검색"(확장자만), 시험 정리 | 빌드·시험 통과. 검색 패널이 열리고 작업 폴더가 보인다 | FR-01 |
| module-17 | `Core/Search`(검색어, 캐시, 단어 검색), `SearchController`, 결과 목록과 열기, 키보드 | 단어로 찾고 연다 | FR-02 ~ 04 |
| module-18 | `Core/Indexing`(나누기, 열쇠, 벡터 저장, manifest, 계획, 뜻 검색), `EmbeddingClient`, 단위 시험 | 메모리 안에서 색인·이름 변경·뜻 검색이 된다 | FR-05, FR-06 |
| module-19 | `IndexService`, `IndexWatcher`, 설정 탭의 임베딩 칸과 [연결 확인], 상태 줄과 상세 화면, 폴더 변경 질문, 외부 주소 확인 | 색인이 돌고 보이며, 바뀐 것을 따라간다 | FR-07 ~ 09, 11 ~ 13 |
| module-20 | 합치기 | 뜻 + 단어 결과 | FR-10 |
| module-21 | 가짜 임베딩 서버, 스모크, README(한·영), 수동 확인 목록, 이 문서 정리 | 마무리 | |

## 15. 열린 항목

| 항목 | 지금 | 다시 볼 때 |
|------|------|------------|
| 회사 PC(i7-12700)의 색인 속도 | 노트북만 쟀다 | module-19 뒤 실제 폴더로 |
| 뜻 목록의 80% 기준, 순위 합치기의 60 | 정한 값 | 실제 노트로 질문 5개를 해 본 뒤 |
| 양자화한 모델(`bge-m3` q8 등)이 더 빠른지 | 재지 않았다 | 처음 색인이 너무 느리면 |
| 한 글자 검색어, 형태소 단위 검색 | 두 글자부터, 부분 문자열 | 써 본 뒤 |
| 30,000조각 넘는 폴더의 메모리 | float32 전부 메모리(120MB) | 그런 폴더가 생기면 float16 |

---

## Version History

| Version | Date | Changes | Author |
|---------|------|---------|--------|
| 0.1 | 2026-12-15 | 초안. 사용자 결정(채팅 삭제, 검색 패널, 뜻 + 단어, 이름 변경에 영향 최소, 지속 감시, 진행 화면, 폴더 변경 질문) 반영 | tawool83 |
| 0.4 | 2026-12-15 | module-21: 가짜 임베딩 서버와 `smoke-test.ps1 -Semantic`, README(한·영). 스모크로 찾은 것: 색인 상태 줄이 `search.workspace` 처리기를 두 번 등록해 검색 패널이 뜨지 않던 것(고치고 구조 시험 추가), 폴더의 "고침" 이벤트마다 전체 비교하던 것(폴더 고침은 버린다) | tawool83 |
| 0.3 | 2026-12-15 | module-17 ~ 20 구현 반영: 단어 점수에 폴더 경로 × 2, 묶음 8 → 2와 검색어 양보, 감시 이름 `FolderWatcher`(Core), 외부 주소 확인 시점, 설정 창의 폴더 변경은 묻지 않음, 합치기의 단계(keyword → merged)와 발췌, 가짜 임베딩 서버·스모크는 module-21로 | tawool83 |
| 0.2 | 2026-12-15 | module-16 구현 반영: `SearchFileTypes`는 `Core/Workspace`(스캐너가 쓴다. Workspace → Search 순환을 피한다), `TextFiles`는 `Core/Search`. 메뉴 숨기기(`PluginMenu`)와 `MarkdownRenderer.ForChat` 삭제 | tawool83 |
