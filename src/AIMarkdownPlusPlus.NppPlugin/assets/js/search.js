// 검색 패널의 화면. 위에 검색어, 아래에 관련 문서 목록.
// Design Ref: workspace-search §9, §10 - 찾기와 색인은 호스트(C#)가 한다. 여기서는 화면 조작만 한다.
import { on, post } from './bridge.js';
import { t } from './i18n.js';

const workspace = document.getElementById('workspace');
const notice = document.getElementById('notice');
const noticeText = document.getElementById('notice-text');
const queryRow = document.getElementById('query-row');
const query = document.getElementById('query');
const empty = document.getElementById('empty');
const resultList = document.getElementById('result-list');

/** 글자를 칠 때마다 보내지 않고 잠깐 멈췄을 때 보낸다. */
const QUERY_DELAY_MS = 200;

let lastWorkspace = {};
let queryTimer = 0;
let querySeq = 0;

function element(tag, className, text) {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined) node.textContent = text;
  return node;
}

function button(text, type) {
  const node = element('button', 'link-button', text);
  node.type = 'button';
  node.addEventListener('click', () => post(type, {}));
  return node;
}

// ── 작업 폴더 ────────────────────────────────────────────────────────────

function countText(payload) {
  if (payload.scanning) return t('파일을 세는 중...');
  if (payload.documentCount === null || payload.documentCount === undefined) return t('파일 수를 알 수 없음');
  if (payload.truncated) return t('파일 20,000개 이상');
  return t('문서 {0}개 · 전체 파일 {1}개', payload.documentCount, payload.fileCount);
}

function renderWorkspace(payload) {
  const state = payload.state;
  workspace.textContent = '';
  workspace.dataset.state = state;

  if (state === 'ok') {
    const title = element('div', 'workspace-title');
    title.append(element('span', 'folder-icon'), element('span', 'workspace-name', payload.name));
    const actions = element('span', 'workspace-actions');
    actions.append(button(t('폴더 창에서 보기'), 'search.revealWorkspace'), button(t('변경'), 'search.pickWorkspace'));
    title.append(actions);

    const path = element('div', 'workspace-path', payload.path);
    path.title = payload.path;
    workspace.append(title, path, element('div', 'workspace-count', countText(payload)));
    return;
  }

  if (state === 'missing') {
    const message = element('div', 'workspace-problem', t('폴더를 찾을 수 없습니다: {0}', payload.path));
    message.title = payload.path;
    workspace.append(message, button(t('다시 지정'), 'search.pickWorkspace'));
    return;
  }

  workspace.append(
    element('div', 'workspace-intro', t('작업 폴더를 지정하면 그 폴더의 문서를 찾을 수 있습니다.')),
    button(t('작업 폴더 지정'), 'search.pickWorkspace'));
}

// ── 검색어와 결과 ────────────────────────────────────────────────────────

function refreshEmpty() {
  const ready = workspace.dataset.state === 'ok';
  queryRow.hidden = !ready;
  if (!ready) {
    empty.textContent = '';
  } else if (query.value.trim() === '') {
    empty.textContent = t('찾을 낱말을 입력하세요.');
  }
  empty.hidden = empty.textContent === '' || resultList.children.length > 0;
}

function sendQuery() {
  queryTimer = 0;
  querySeq += 1;
  const text = query.value.trim();
  resultList.textContent = '';
  if (text === '') {
    refreshEmpty();
    return;
  }
  post('search.query', { text, id: querySeq });
}

query.addEventListener('input', () => {
  if (queryTimer) clearTimeout(queryTimer);
  queryTimer = setTimeout(sendQuery, QUERY_DELAY_MS);
});

query.addEventListener('keydown', (event) => {
  if (event.key === 'Escape' && query.value !== '') {
    event.preventDefault();
    query.value = '';
    sendQuery();
  }
});

/** 지금 화면의 상태를 호스트에 알린다. 진단과 smoke test에 쓴다. 검색어와 경로는 싣지 않는다. */
function report() {
  post('search.rendered', {
    state: workspace.dataset.state || null,
    scanning: lastWorkspace.scanning === true,
    documentCount: typeof lastWorkspace.documentCount === 'number' ? lastWorkspace.documentCount : null,
    results: resultList.children.length,
  });
}

on('search.workspace', (payload) => {
  lastWorkspace = payload;
  renderWorkspace(payload);
  refreshEmpty();
  report();
});

on('search.notice', (payload) => {
  noticeText.textContent = payload.text || '';
  notice.dataset.kind = payload.kind === 'error' ? 'error' : 'info';
  notice.hidden = !payload.text;
});

document.getElementById('notice-close').addEventListener('click', () => {
  notice.hidden = true;
});

refreshEmpty();
