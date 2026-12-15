// 웹 화면의 영어 글. Design Ref: §4.2 app.init
//
// 한국어가 기본이다. 화면에 넣는 글은 t()를 거치고, 영어일 때만 아래 사전에서 바꿔 넣는다.
// 열쇠는 한국어 글 그대로다. 사전에 없으면 한국어가 그대로 보인다(빠뜨려도 화면이 비지 않는다).
// 언어는 호스트가 app.init에 실어 보내고(payload.language) shell.js가 useLanguage로 넘긴다.
// HTML에 적어 둔 고정 글은 한국어이고, data-i18n 특성이 붙은 것을 translate()가 바꾼다.
// {0} {1}은 t()에 넘긴 값이 들어갈 자리다.

const EN = {
  // 작업 폴더
  '파일을 세는 중...': 'Counting files…',
  '파일 수를 알 수 없음': 'File count unknown',
  '파일 20,000개 이상': 'More than 20,000 files',
  '문서 {0}개 · 전체 파일 {1}개': '{0} documents · {1} files in all',
  '폴더 창에서 보기': 'Show in Explorer',
  '변경': 'Change',
  '폴더를 찾을 수 없습니다: {0}': 'The folder was not found: {0}',
  '다시 지정': 'Set it again',
  '작업 폴더를 지정하면 그 폴더의 문서를 찾을 수 있습니다.':
    'Set a work folder to search the documents in it.',
  '작업 폴더 지정': 'Set a work folder',
  '닫기': 'Close',

  // 검색
  'MarkdownSeek - 검색': 'MarkdownSeek - Search',
  '작업 폴더에서 찾기': 'Search the work folder',
  '검색어': 'Search words',
  '찾을 낱말을 입력하세요.': 'Type the words to look for.',
  '결과 {0}개': '{0} results',
  '결과가 없습니다.': 'No results.',
  '단어': 'words',
  '뜻': 'meaning',
  '단어 · 뜻': 'words · meaning',
  '뜻 검색 중...': 'Searching by meaning…',
  '뜻 결과 범위': 'Meaning range',
  '좁게': 'Narrow',
  '보통': 'Normal',
  '넓게': 'Wide',
  '직접 ({0}, {1}개)': 'Custom ({0}, {1})',
  '유사도 {0}': 'similarity {0}',
  '질문과 뜻이 가까운 정도 (높을수록 가까움)': 'How close in meaning to the search (higher is closer)',

  // 색인 (index-status.js)
  '접기': 'Hide',
  '자세히': 'Details',
  '1분 미만': 'under a minute',
  '약 {0}분': 'about {0} min',
  '약 {0}시간 {1}분': 'about {0} h {1} min',
  '색인: 바뀐 파일을 찾는 중...': 'Index: looking for changed files…',
  '이전 폴더 {0}의 색인을 마치는 중 ({1} / {2})': 'Finishing the index of the previous folder {0} ({1} / {2})',
  '색인 중 {0}': 'Indexing {0}',
  '남은 시간 {0}': '{0} left',
  '색인 일시정지 {0}': 'Indexing paused {0}',
  '색인 중지됨 {0}': 'Indexing stopped {0}',
  '뜻 검색 준비됨 · 문서 {0}개': 'Meaning search ready · {0} documents',
  '색인 모델({0})과 설정 모델({1})이 다릅니다. 다시 색인할 때까지 단어 검색만 합니다.':
    'The index model ({0}) differs from the settings ({1}). Only word search works until you index again.',
  '색인 멈춤: {0}': 'Indexing stopped: {0}',
  '일시정지': 'Pause',
  '계속': 'Resume',
  '처음부터 다시': 'Rebuild',
  '다시 시도': 'Retry',
  '설정': 'Settings',
  '폴더': 'Folder',
  '모델': 'Model',
  '차원 {0}': '{0} dimensions',
  '서버': 'Server',
  '색인된 문서': 'Indexed',
  '{0}개 · 조각 {1}개': '{0} documents · {1} chunks',
  '이번 회차': 'This run',
  '{0}개 중 {1}개 완료 · 실패 {2}개 · 대기 {3}개': '{1} of {0} done · {2} failed · {3} waiting',
  '조각': 'Chunks',
  '{0}개 · 다시 씀 {1}개 · 새로 임베딩 {2}개': '{0} · {1} reused · {2} embedded',
  '건너뜀': 'Skipped',
  '크기 상한을 넘는 파일 {0}개': '{0} files over the size limit',
  '지금 파일': 'Current file',
  '걸린 시간': 'Elapsed',
  '남은 시간': 'Remaining',
  '색인하지 못한 파일': 'Files that could not be indexed',
  '기다리는 파일': 'Waiting files',
  '중지': 'Stop',
  '다시 비교': 'Compare again',

  // 코드 블록의 버튼 (미리보기)
  '복사': 'Copy',
  '복사됨': 'Copied',
  '복사 실패': 'Copy failed',

  // 미리보기 페이지
  '원격 이미지는 설정에서 "원격 이미지 표시"를 켜야 보입니다: {0}':
    'Remote images are shown only when "Show remote images" is on in the settings: {0}',
  '원격 이미지 (표시 안 함)': 'remote image (not shown)',
};

let english = false;

/** 호스트가 알려 준 언어("ko" 또는 "en")를 쓴다. 화면을 그리기 전에 한 번 부른다. */
export function useLanguage(language) {
  english = language === 'en';
  document.documentElement.lang = english ? 'en' : 'ko';
}

export function isEnglish() {
  return english;
}

/**
 * 지금 언어의 글. korean은 사전의 열쇠이기도 하다.
 * 값을 넘기면 글의 {0} {1} 자리에 차례로 넣는다.
 */
export function t(korean, ...values) {
  const text = (english && EN[korean]) || korean;
  if (values.length === 0) return text;
  return text.replace(/\{(\d+)\}/g, (match, index) => {
    const value = values[Number(index)];
    return value === undefined ? match : String(value);
  });
}

/**
 * HTML에 적어 둔 고정 글을 지금 언어로 바꾼다. 특성에 값을 적으면 그 값이 열쇠이고,
 * 비워 두면 지금 들어 있는 글(한국어)이 열쇠다.
 * data-i18n은 글, data-i18n-title은 title, data-i18n-placeholder는 placeholder, data-i18n-label은 aria-label.
 */
export function translate(root = document) {
  const attributes = [
    ['data-i18n', (node, text) => { node.textContent = text; }, (node) => node.textContent.trim()],
    ['data-i18n-title', (node, text) => node.setAttribute('title', text), (node) => node.getAttribute('title')],
    ['data-i18n-placeholder', (node, text) => node.setAttribute('placeholder', text), (node) => node.getAttribute('placeholder')],
    ['data-i18n-label', (node, text) => node.setAttribute('aria-label', text), (node) => node.getAttribute('aria-label')],
  ];
  for (const [attribute, apply, read] of attributes) {
    for (const node of root.querySelectorAll('[' + attribute + ']')) {
      const key = node.getAttribute(attribute) || read(node) || '';
      if (key) apply(node, t(key));
    }
  }
  if (root === document) document.title = t(document.title);
}
