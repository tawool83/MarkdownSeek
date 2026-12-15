# MarkdownSeek

*[English](README.md) · 한국어*

Notepad++에서 Markdown을 미리 보고, 작업 폴더의 문서를 단어와 뜻으로 찾는다. 뜻 검색에는 로컬 임베딩 모델(Ollama 등)을 쓴다.
[MarkdownViewer++](https://github.com/nea/MarkdownViewerPlusPlus)에서 출발해 렌더링을 WebView2로 다시 작성했다.

![설명](data:image/jpeg;base64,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)

## 기능

**미리보기**

- 현재 문서를 도킹 패널에 바로 렌더링한다. 편집하는 동안에는 본문만 바뀌고 보던 위치는 그대로다.
- 코드 블록: 언어 라벨, 하이라이팅(highlight.js), 클릭 한 번으로 원문 복사.
- 에디터를 스크롤하면 미리보기가 같은 줄로 따라가고, 미리보기를 스크롤하면 에디터가 따라온다. 미리보기를 스크롤해도 커서는 움직이지 않는다.
- 문서 기준 상대 경로 이미지(`./a.png`, `../img/b.png`)를 표시한다.
- 라이트/다크 테마. Notepad++의 다크 모드를 따라갈 수 있다. 사용자 CSS를 넣을 수 있다.
- HTML 파일, PDF 파일, 서식 있는 클립보드 복사로 내보낸다.
- 확장자 필터로 미리보기할 파일을 고른다.
- Notepad++ 도구 모음에 미리보기(`M↓`), 검색(돋보기), 문법 예시(문서) 단추가 붙는다. 설정 창 일반 탭에서 뺄 수 있다(Notepad++를 다시 켜면 적용).
- **Markdown 문법 예시**: 메뉴, 도구 모음, 설정 창 일반 탭에서 연다. 제목·목록·표·코드·각주 같은 문법을 담은 문서가 편집기에 열리고 미리보기도 함께 열린다.
  예시는 설정 폴더의 `samples\`에 복사해 열므로 고쳐 봐도 된다(지우면 다음에 새로 만든다).
- 기본 설정에서는 외부 네트워크를 쓰지 않는다. 문서의 `http(s)` 이미지는 설정에서 "원격 이미지 표시"를 켰을 때만 받아 온다. 문서가 가리킨 네트워크 공유(`\\host\share`)의 이미지는 열지 않는다.
- 문서에 들어 있는 스크립트는 실행되지 않는다.

**작업 폴더 검색**

- 검색 패널은 미리보기와 따로 뜬다(**플러그인 > MarkdownSeek > 검색 열기/닫기**). 처음에는 아래쪽에 붙고, 끌어서 옮기면 Notepad++가 그 자리를 기억한다.
- 작업 폴더는 하나만 쓴다. 메뉴의 **작업 폴더 지정...**, **현재 문서의 폴더를 작업 폴더로**, 또는 검색 패널의 버튼으로 정한다. 자주 바뀌는 값이라 설정 창에는 두지 않는다.
  지정한 폴더는 Notepad++의 "폴더를 작업 영역으로" 창에 열리고, 검색 패널에 폴더 이름과 문서 수가 나온다.
- 검색할 파일은 설정 창 "검색" 탭의 "검색할 확장자"로 정한다(기본 md, markdown, txt, sql).
  드라이브 전체, 사용자 폴더 전체, 네트워크 경로는 작업 폴더로 쓸 수 없다. `.git` 같은 점 폴더, 숨김 항목, 링크(심볼릭 링크, 정션)는 건너뛴다.
- **단어 검색**: 입력을 멈추면 바로 찾는다. 공백으로 나눈 낱말을 모두 담은 문서를 찾는다. `"큰 따옴표"`로 묶으면 붙은 구절로 찾는다. 대소문자는 가리지 않는다.
  한글은 부분 문자열로 찾는다(`장애`는 `장애가`에도 맞는다). 파일 이름에 맞으면 위로 오르고, 맞은 줄을 강조해 보여 준다. 네트워크를 쓰지 않는다.
- **뜻 검색**(기본값은 꺼짐): 설정 창 "검색" 탭에서 켜면 작업 폴더의 문서를 조각으로 나눠 임베딩 서버로 색인한다. 그러면 낱말이 달라도 뜻이 가까운 문서를 찾는다.
  단어 결과가 먼저 나오고, 뜻 검색이 끝나면 두 결과를 합친 목록으로 바뀐다. 결과마다 `단어`, `뜻`, `단어 · 뜻`이 표시된다.
- 뜻 검색이 끝나면 결과마다 **유사도**(질문과 뜻이 가까운 정도, 높을수록 가까움)가 붙고, 유사도가 높은 순으로 놓인다. 단어로만 맞은 문서도 색인돼 있으면 유사도가 붙는다. 아직 색인되지 않은 문서는 유사도 없이 맨 뒤에 온다.
- 뜻 결과는 가장 가까운 문서와 유사도 차이가 작은 것만 보인다. 검색창 오른쪽의 **좁게 / 보통 / 넓게**를 바꾸면 같은 검색어로 바로 다시 찾는다. 관계없는 문서가 많으면 좁게, 찾는 문서가 안 나오면 넓게 한다. 숫자(유사도 차이, 최대 문서 수)는 설정 "검색" 탭의 "뜻 결과 범위"에서 직접 정할 수 있다. 색인은 다시 만들지 않는다.
- 결과를 누르거나 ↓/↑로 고르고 Enter를 누르면 그 파일의 그 줄이 Notepad++에서 열린다. Esc는 검색어를 지운다.

**색인**

- 색인은 백그라운드에서 한 파일씩 한다. 검색 패널 위쪽 줄에 진행(완료 수 / 전체, 진행 막대, 남은 시간)이 나온다.
  [자세히]를 누르면 모델, 색인된 문서와 조각 수, 실패한 파일과 그 이유, 기다리는 파일이 보인다. 단추는 [일시정지] [중지] [다시 비교] [처음부터 다시]다.
- 처음 색인한 뒤에는 바뀐 파일만 다시 한다. 조각의 내용으로 열쇠를 만들기 때문에 파일 이름을 바꾸거나 옮기거나 복사해도 임베딩을 다시 하지 않는다.
  문서 한 곳을 고치면 그 조각만 다시 한다.
- 작업 폴더를 지켜보다가 파일을 만들거나 고치거나 지우면 몇 초 안에 반영한다. Notepad++가 꺼져 있던 동안 바뀐 것은 다음에 켤 때 비교해서 따라간다.
- 색인 중에 작업 폴더를 바꾸면 [이전 폴더 색인 계속] [색인 중지] [폴더 바꾸지 않음] 중에서 고르게 한다. 멈춘 색인은 그 폴더로 돌아왔을 때 이어서 한다.
- 설정에서 모델을 바꾸면 색인을 저절로 다시 만들지 않는다. 상태 줄에 [처음부터 다시]가 나오고, 다시 만들 때까지 단어 검색만 한다.
- 임베딩 서버가 꺼져 있으면 한 번 더 시도한 뒤 멈추고 이유와 [다시 시도]를 보여 준다. 단어 검색은 그대로 된다.

**임베딩 서버 준비** (뜻 검색을 쓸 때만)

```powershell
# Ollama를 설치한 뒤 (https://ollama.com) 임베딩 모델을 받는다. bge-m3는 한국어와 영어를 모두 잘 다룬다(약 1.2GB).
ollama pull bge-m3
```

설정 창 "검색" 탭에서 "뜻 검색 사용"을 켜면 "Ollama 준비" 안내가 나온다(내려받기 링크, 모델 칸을 따라가는 `ollama pull` 명령과 [복사], 다른 임베딩 모델 목록 링크). 엔드포인트는 `http://localhost:11434/v1`, 모델은 `bge-m3`다(둘 다 기본값).
[연결 확인]을 누르면 서버의 임베딩 모델 목록과 그 모델의 차원 수가 나온다. LM Studio처럼 OpenAI 호환 `/v1/embeddings`가 있는 서버도 쓸 수 있다.

- CPU만 있는 PC에서 bge-m3는 조각 하나(약 1,000자)에 2~3초가 걸린다. 문서 1,000개라면 처음 색인에 몇 시간이 걸린다. 그동안에도 검색은 되고, 끝난 부분까지는 뜻 결과도 나온다.
- 메모리가 적은 PC에서는 다른 PC의 Ollama 주소(`http://192.168.0.10:11434/v1` 등)를 엔드포인트로 적어도 된다.
  이 PC 밖의 주소를 쓰면 처음에 "작업 폴더의 문서 전체가 그 주소로 전송된다"는 확인 창이 한 번 뜬다. 거절하면 뜻 검색을 쓰지 않는다.
- 이 PC 안의 서버(localhost)를 쓰면 문서가 PC 밖으로 나가지 않는다.

**API 키와 보안**

- 키가 필요한 서버를 쓰면 키를 Windows DPAPI(현재 사용자)로 암호화해 `settings.json`에 저장한다. 다른 PC나 다른 Windows 계정에서는 풀리지 않는다.
  설정 창은 저장된 키를 다시 보여주지 않는다. 키는 로그와 오류 글에 남지 않는다.
- 임베딩 호출은 플러그인(C#)이 직접 한다. 검색 패널의 웹 페이지는 네트워크에 나가지 않는다.
- 로그에는 상태와 개수만 남는다. 검색어, 문서 내용, 결과의 경로는 남기지 않는다.
- 색인(조각의 열쇠, 줄 범위, 제목, 벡터)은 설정 폴더의 `index\` 아래에 작업 폴더마다 따로 저장된다. 문서 본문은 저장하지 않지만, 제목과 벡터로 내용을 어느 정도 짐작할 수 있다.
  지우면 다음에 처음부터 다시 색인한다.

폴더 창에 자동으로 열리지 않는 경우가 있다. Notepad++ 환경 설정에서 "폴더를 끌어다 놓으면 폴더 안의 파일을 모두 연다"를
켜 둔 경우다. 이때는 검색 패널에 안내가 나오고, **보기 > 폴더를 작업 영역으로**에서 직접 추가하면 된다.
작업 폴더를 바꿔도 이전 폴더는 폴더 창에 남는다. 필요 없으면 폴더 창에서 직접 제거한다.

원본에 있던 인쇄와 Outlook 메일 보내기는 없다. 원본의 설정(INI)은 가져오지 않는다.

### 이전 버전에서 올라온 경우

이 플러그인의 이전 이름은 **AIMarkdownPlusPlus**다. `install.ps1`은 그 이름으로 설치된 플러그인 폴더를 지운다(둘 다 있으면 둘 다 뜬다).
처음 켤 때 이전 설정 폴더(`...\config\AIMarkdownPlusPlus\`)의 `settings.json`, `index\`, `samples\`를 새 폴더(`...\config\MarkdownSeek\`)로 복사한다.
이전 폴더는 그대로 두므로, 옮겨진 것을 확인한 뒤 지워도 된다. 도킹 패널의 자리는 새로 정해진다.

AI 채팅 기능은 없어졌다. 채팅 설정(공급자, 모델, Claude 키)은 읽지 않고, "AI가 읽을 확장자"는 "검색할 확장자"로 옮겨진다.
이전 버전이 남긴 `chats\`(대화 기록, 암호화하지 않은 JSON)와 `backups\`(변경안 적용 전 원본)는 지우지 않고 그대로 둔다.
필요 없으면 설정 폴더에서 직접 지워도 된다. 플러그인은 더 이상 이 폴더들을 쓰지 않는다.

## 요구 사항

| 항목 | 조건 |
|------|------|
| Notepad++ | x64. 8.5.7에서 확인했다. 다크 모드 따라가기는 8.4.1 이상 |
| Windows | 10 또는 11 |
| .NET Framework | 4.8 |
| WebView2 런타임 | 필요. Windows 11과 최신 Windows 10에는 들어 있다. 없으면 패널에 내려받기 안내가 나온다 |
| 임베딩 서버 | 뜻 검색을 쓸 때만. Ollama(또는 OpenAI 호환 `/v1/embeddings`가 있는 서버)와 임베딩 모델(예: `bge-m3`) |

원본 MarkdownViewer++와 함께 설치해도 된다. 이름, 메뉴, 설정 폴더가 모두 다르다.

## 빌드

.NET SDK 9 이상만 있으면 된다. Visual Studio는 필요 없다.

```powershell
dotnet build MarkdownSeek.sln -c Release
dotnet test MarkdownSeek.sln -c Release --no-build
```

빌드가 끝나면 `dist\MarkdownSeek\`에 배포 폴더가 만들어진다. 설치만 하려면 이 단계는 건너뛰어도 된다(설치 스크립트가 빌드한다).
솔루션 파일 이름을 꼭 적는다. 폴더만 지정하면 빌드 대상을 찾지 못할 수 있다.

## 설치

Notepad++를 닫고 실행한다. 스크립트가 먼저 Release로 빌드한 뒤 설치한다(따로 빌드하지 않아도 된다).
`C:\Program Files` 아래에 설치하려면 관리자 PowerShell이 필요하다.

```powershell
.\scripts\install.ps1                               # 빌드 후 C:\Program Files\Notepad++에 설치
.\scripts\install.ps1 -NppDir D:\tools\npp          # 다른 위치나 포터블 버전
.\scripts\install.ps1 -NoBuild                      # 빌드하지 않고 지금 있는 dist 폴더를 설치
.\scripts\install.ps1 -Uninstall                    # 제거 (설정과 로그는 남는다)
```

직접 하려면 `dist\MarkdownSeek` 폴더를 통째로 Notepad++의 `plugins` 폴더에 복사한다.

설치한 뒤 Notepad++의 **플러그인 > MarkdownSeek > 미리보기 열기/닫기**(또는 **검색 열기/닫기**)로 연다.
기본 단축키는 없다. 필요하면 Notepad++의 단축키 설정에서 지정한다.

## 설정과 로그

| 파일 | 위치 |
|------|------|
| 설정 | `%APPDATA%\Notepad++\plugins\config\MarkdownSeek\settings.json` |
| 로그 | 같은 폴더의 `plugin.log` (1MB를 넘으면 `plugin.log.1`로 한 번 넘긴다) |
| WebView2 프로필 | 같은 폴더의 `WebView2\` |
| 문법 예시 사본 | 같은 폴더의 `samples\` |
| 뜻 검색 색인 | 같은 폴더의 `index\<폴더마다 하나>\` (`manifest.json`, `vectors.bin`) |
| 이전 버전의 대화 기록, 원본 사본 | 같은 폴더의 `chats\`, `backups\` (지금은 쓰지 않는다. 지워도 된다) |

포터블 Notepad++에서는 `<Notepad++ 폴더>\plugins\Config\MarkdownSeek\`다.
설정은 메뉴의 **설정...** 에서 바꾼다. 개발자 도구(`DevToolsEnabled`)만 `settings.json`을 직접 고쳐서 켠다.

## 확인

### 자동

```powershell
dotnet test MarkdownSeek.sln -c Release --no-build
.\scripts\smoke-test.ps1 -NppDir <포터블 Notepad++ 폴더>
.\scripts\smoke-test.ps1 -NppDir <포터블 Notepad++ 폴더> -Semantic
```

스모크 테스트는 포터블 Notepad++에 플러그인을 넣고 실행해서 다음을 확인한 뒤 스스로 닫는다:
플러그인 로드, 패널 안의 WebView2, 렌더링과 하이라이팅, 문서 이미지, 스크롤 동기화, HTML과 PDF 내보내기, 검색 패널.
설치된 Notepad++는 건드리지 않는다(`doLocalConf.xml`이 없는 폴더는 거부한다).
설치된 Notepad++ 폴더를 복사하고 빈 `doLocalConf.xml`을 만들면 포터블로 쓸 수 있다(`plugins` 폴더는 비워 둔다).

`-Semantic`을 주면 뜻 검색까지 확인한다. 가짜 임베딩 서버(`scripts\fake-embedding-server.py`, Python 필요, 127.0.0.1에서만 듣는다)를 띄운다.
그리고 `tests\samples`를 복사한 작업 폴더를 색인한 뒤 검색 패널에 검색어를 넣어 합친 결과에 뜻 결과가 있는지 본다.
로그에 `Smoke index: files=…`와 `Smoke meaning search: results=…, semantic=…`이 남는다. 실제 모델은 쓰지 않는다.

설정을 직접 주려면 `-SettingsJson`과 `-Expect`를 쓴다.

```powershell
# 작업 폴더가 있을 때: 검색 패널이 문서 수를 보여준다 (경로의 \ 는 JSON이므로 \\ 로 쓴다)
.\scripts\smoke-test.ps1 -NppDir <폴더> `
    -SettingsJson '{"WorkFolder":"<저장소 경로>\\tests\\samples"}' `
    -Expect 'Search rendered: state=ok, scanning=False, documents=[1-9]'

# 작업 폴더가 없어졌을 때
.\scripts\smoke-test.ps1 -NppDir <폴더> -SettingsJson '{"WorkFolder":"C:\\no-such-folder\\x"}' -Expect 'Search rendered: state=missing'
```

화면을 직접 보려면 환경 변수 `MDSEEK_SMOKE=1`, `MDSEEK_SMOKE_HOLD=1`을 주고 포터블 Notepad++를 `-multiInst`로 띄운다.
확인이 끝나도 닫히지 않는다. `MDSEEK_SMOKE_COMMAND=search.useCurrentFolder`를 더하면 그 명령까지 실행한다.
포터블 Notepad++는 항상 `-multiInst`로 띄운다. 빼면 명령이 사용 중인 Notepad++ 창으로 넘어간다.

### 직접 눌러 봐야 하는 것

자동으로 확인할 수 없는 항목이다. `tests\samples\`의 문서를 쓴다.

**패널**

- [x] md 파일에서 타이핑하면 깜빡임 없이 본문만 바뀌고 보던 위치가 유지된다
- [x] 다른 문서 탭으로 바꾸면 그 문서가 렌더링된다
- [x] 패널을 X로 닫으면 메뉴의 체크가 풀린다
- [x] 코드 블록에 마우스를 올리고 "복사"를 누르면 "복사됨"이 뜨고, 붙여넣으면 원문과 같다 (`code.md`)
- [x] "복사" 버튼을 Tab으로 찾아가 Enter로 누를 수 있다 (패널 안의 키 입력과 포커스)
- [x] 링크를 누르면 기본 브라우저에서 열리고 패널은 그대로다 (`basic.md`)
- [ ] `unsafe.md`를 열어도 경고창이 뜨지 않는다
- [x] `https:` 이미지가 있는 문서: 기본 설정에서는 대체 문구만 보이고, "원격 이미지 표시"를 켜면 이미지가 보인다
- [x] 줄 바꿈(word wrap)을 켜거나 줄을 접은 상태에서도 스크롤이 맞는다

**메뉴와 설정**

- [x] 스크롤 동기화를 끄면 에디터를 스크롤해도 미리보기가 움직이지 않는다
- [x] 미리보기를 마우스 휠과 스크롤바로 움직이면 에디터가 따라오고, 화면이 떨리거나 되돌아가지 않으며, 커서 위치는 그대로다
- [x] 긴 문서를 입력하는 중에 미리보기를 스크롤해도 입력 위치(커서)가 화면에서 사라질 뿐 바뀌지 않는다
- [ ] HTML로 내보내기, PDF로 내보내기: 저장 위치를 묻고, 기본 이름이 문서 이름이다
- [ ] HTML로 클립보드에 복사한 뒤 Word나 메일에 붙이면 서식이 따라온다
- [ ] 설정 창의 배치가 어긋나지 않고, 확인을 누르면 바로 반영된다 (테마, 사용자 CSS, 확장자 필터)
- [ ] 확장자 필터에 `md`를 넣고 txt 파일을 열면 파일 이름과 확장자 목록이 있는 안내가 나온다
- [x] Notepad++의 다크 모드를 바꾸면 미리보기 테마가 따라 바뀐다 (테마가 "Notepad++ 따라가기"일 때)
- [ ] 도구 모음의 `M↓`와 돋보기 단추가 미리보기와 검색을 여닫고, 열려 있으면 눌린 모양이다. 설정에서 끄고 다시 켜면 단추가 없다
- [ ] Notepad++ 환경 설정에서 도구 모음 아이콘 세트(표준, Fluent 작게·크게, 다크 모드)를 바꿔도 단추가 알아볼 만하게 보인다

**작업 폴더와 단어 검색**

- [ ] 미리보기와 검색을 둘 다 열어 나란히 둔다. Notepad++를 껐다 켜면 둘 다 같은 자리에 돌아온다
- [ ] 이전 버전의 `settings.json`(채팅이 있던 때의 것)으로 시작한다. 오류 없이 뜨고, "AI가 읽을 확장자"가 "검색할 확장자"에 들어 있다
- [ ] **작업 폴더 지정...**: 폴더 선택 창이 뜨고, 고르면 폴더 창에 뜨고 검색 패널에 문서 수가 나온다
- [ ] 드라이브 루트(`C:\`)를 고르면 이유와 함께 거절된다
- [ ] 작업 폴더의 이름을 탐색기에서 바꾼 뒤 검색 패널을 닫았다 연다. "폴더를 찾을 수 없습니다"와 "다시 지정"이 나온다
- [ ] 검색어에 한글을 넣는다. 조합 중인 글자가 깨지거나 두 번 들어가지 않는다 (조합 중 Enter 포함)
- [ ] 검색창에서 Ctrl+C / X / V / A / Z가 검색창에 적용되고 에디터의 문서는 바뀌지 않는다
- [ ] 낱말 두 개로 찾으면 둘 다 있는 문서만 나오고, 맞은 낱말이 강조된다. 파일 이름에 맞은 문서가 위에 있다
- [ ] 결과를 누르면 그 파일의 그 줄이 열린다. ↓로 결과에 들어가 Enter로 열 수 있고, Esc로 검색창에 돌아온다
- [ ] 탐색기에서 새 md 파일을 만들면 몇 초 뒤 검색에 나온다. 지우면 사라진다
- [ ] 검색 패널을 오른쪽으로 옮겨 폭을 200px쯤으로 줄인다. 버튼, 상태 줄, 결과가 겹치지 않는다
- [ ] 다크 모드를 바꾸면 두 패널이 함께 바뀐다
- [ ] 영어 화면(설정의 언어 English)에서 검색 패널, 색인 상태 줄, 설정 창 "검색" 탭에 한국어가 남아 있지 않다

**뜻 검색과 색인** (Ollama와 `bge-m3`를 준비한 PC에서 한다. 가짜 서버로만 확인했다)

- [ ] Ollama를 끈 채 [연결 확인]을 누르면 "서버에 연결할 수 없습니다"가 나온다
- [ ] Ollama를 켜고 [연결 확인]을 누르면 임베딩 모델만 목록에 나오고 "차원 1024"가 보인다. 받지 않은 모델 이름이면 `ollama pull` 안내가 나온다
- [ ] "뜻 검색 사용"을 켜고 확인을 누르면 상태 줄에 "색인 중 N / M"과 진행 막대가 나오고, 몇 파일 뒤 남은 시간이 나온다
- [ ] [자세히]에 모델, 색인된 문서와 조각, 지금 파일이 보인다. [일시정지] → [계속]이 되고, 일시정지 중에는 Ollama의 CPU 사용이 멈춘다
- [ ] 색인 중에도 단어 검색은 바로 되고, 검색어를 넣으면 "뜻 검색 중..." 뒤에 합친 결과가 나온다
- [ ] 단어가 전혀 겹치지 않는 표현으로 찾아도(예: "서버가 죽었을 때" → "장애 대응" 문서) `뜻` 결과로 나온다. 발췌와 제목이 보인다
- [ ] 색인이 끝난 뒤 Notepad++를 껐다 켜면 "다시 비교" 후 바로 "뜻 검색 준비됨"이 된다(다시 임베딩하지 않는다. 로그 `Index done: ... embedded=0`)
- [ ] 탐색기에서 파일 이름을 바꾸거나 다른 하위 폴더로 옮겨도 다시 임베딩하지 않고, 검색 결과에 새 경로로 나온다
- [ ] Notepad++에서 문서 한 곳을 고쳐 저장하면 몇 초 뒤 그 조각만 다시 임베딩된다
- [ ] 색인 중에 작업 폴더를 바꾸면 세 단추 질문이 나온다. [폴더 바꾸지 않음]이면 그대로, [이전 폴더 색인 계속]이면 이전 폴더를 끝낸 뒤 새 폴더를 한다
- [ ] 설정에서 모델을 다른 임베딩 모델로 바꾸면 "색인 모델(…)과 설정 모델(…)이 다릅니다"와 [처음부터 다시]가 나오고, 그동안 단어 검색만 된다
- [ ] 색인 중에 Ollama를 끄면 잠시 뒤 "색인 멈춤"과 [다시 시도]가 나온다. 켜고 [다시 시도]를 누르면 이어서 한다
- [ ] 엔드포인트를 다른 PC 주소로 바꾸면 "문서 전체가 … 로 전송됩니다" 확인 창이 한 번 뜬다. 아니오면 뜻 검색이 꺼진 채로 있다
- [ ] 문서 1,000개쯤 되는 실제 폴더에서 처음 색인 시간과 검색 품질을 적어 둔다 (설계 문서 §15의 열린 항목)

**환경**

- [x] 원본 MarkdownViewer++와 함께 설치하고 두 패널을 모두 연다
- [x] `C:\Program Files\Notepad++`에 설치해 일반 사용자로 실행한다 (권한 오류가 없어야 한다)
- [ ] 네트워크를 끊고 실행한다. 뜻 검색을 끈 상태에서는 아무 차이가 없다
- [ ] 1MB가 넘는 md 파일에서 타이핑이 끊기지 않는다 (`basic.md`를 이어 붙여 만든다)
- [ ] 패널을 연 채 Notepad++를 닫았다가 다시 켠다

## 구조

```
src/MarkdownSeek.NppPlugin/   플러그인 (.NET Framework 4.8, x64)
  PluginEntry.cs, PluginRoot.cs     Notepad++ 진입점과 조립 지점
  Infrastructure/                   Notepad++ 연동, WebView2 호스트, 패널, 메시지 라우터, 설정, Markdown 변환
  Viewer/                           미리보기 패널: 렌더링, 스크롤 동기화, 내보내기
  Search/                           검색 패널: 작업 폴더(WorkspaceController), 검색과 결과 합치기(SearchController),
                                    색인 연결과 상태(IndexController), 임베딩 연결 확인(EmbeddingProbe)
  assets/                           패널에 뜨는 웹 페이지 (index.html, search.html, CSS, JS, highlight.js)
src/MarkdownSeek.Core/        Workspace/: 작업 폴더의 경로 검사, 파일 세기와 목록
                                    Search/: 검색어, 내용 캐시, 단어 검색, 결과 합치기(RRF)
                                    Indexing/: 조각 나누기, 내용 열쇠, 벡터 저장, 바뀐 것 판정, 색인 작업, 폴더 감시, 임베딩 클라이언트
                                    Providers/: HTTP 전송(HttpSender)과 오류 분류
tests/                              단위 테스트와 샘플 문서
build/                              배포 폴더 구성, 네이티브 export 처리
scripts/                            install.ps1, smoke-test.ps1, fake-embedding-server.py(스모크용 가짜 임베딩 서버)
docs/                               계획과 설계 문서
```

`Viewer`와 `Search`는 서로를 참조하지 않고 Notepad++ 연동 코드도 직접 쓰지 않는다. 각자 자기 패널과 메뉴 명령을 선언한다.
"이 경로가 작업 폴더 안인가"는 `Core`의 `WorkspacePath` 한 곳에서만 판단한다.
네트워크로 나가는 곳은 `Core/Providers`의 `HttpSender` 한 곳이고, 키 암호화는 `SecretProtector`에서만 한다.
웹 메시지 종류마다 처리기는 하나다.
이 규칙들은 테스트(`ArchitectureTests`)가 검사한다. 자세한 내용은 설계 문서에 있다:
[뷰어](docs/02-design/features/ai-markdown-plusplus.design.md),
[작업 폴더 검색과 색인](docs/02-design/features/workspace-search.design.md).

## 라이선스

MIT. [LICENSE](LICENSE) 참고.

MarkdownViewer++(Savas Ziplies, MIT)에서 출발했다. 함께 배포하는 라이브러리의 라이선스는
[licenses/](licenses/README.md)에 있다.
