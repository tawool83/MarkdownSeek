// 검색 패널의 화면. 위에 검색어, 아래에 관련 문서 목록.
// Design Ref: workspace-search §9, §10 - 찾기와 색인은 호스트(C#)가 한다. 여기서는 화면 조작만 한다.
import { on, post } from './bridge.js';
import { t } from './i18n.js';
import { refreshIndexBar } from './index-status.js';

const workspace = document.getElementById('workspace');
const notice = document.getElementById('notice');
const noticeText = document.getElementById('notice-text');
const queryRow = document.getElementById('query-row');
const query = document.getElementById('query');
const empty = document.getElementById('empty');
const resultList = document.getElementById('result-list');
const summary = document.getElementById('summary');
const range = document.getElementById('range');

/** 글자를 칠 때마다 보내지 않고 잠깐 멈췄을 때 보낸다. */
const QUERY_DELAY_MS = 250;

let lastWorkspace = {};
let queryTimer = 0;
let querySeq = 0;
// 지금 화면에 있는 결과의 검색 번호. 늦게 온 앞 검색의 결과는 버린다.
let shownId = 0;
// 마지막 결과의 단계와 뜻 결과 수. report()가 쓴다.
let lastPhase = null;
let lastSemantic = 0;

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

function clearResults() {
  resultList.textContent = '';
  summary.textContent = '';
  summary.hidden = true;
}

function sendQuery() {
  queryTimer = 0;
  querySeq += 1;
  const text = query.value.trim();
  if (text === '') {
    shownId = querySeq;
    clearResults();
    refreshEmpty();
    return;
  }
  post('search.query', { text, id: querySeq });
}

/** 글에 강조(<mark>)를 넣는다. marks는 [시작, 길이]의 목록이다. innerHTML을 쓰지 않는다. */
function marked(className, text, marks) {
  const node = element('span', className);
  let at = 0;
  for (const [start, length] of marks || []) {
    if (start < at || start >= text.length) continue;
    if (start > at) node.append(text.slice(at, start));
    node.append(element('mark', null, text.slice(start, start + length)));
    at = start + length;
  }
  if (at < text.length) node.append(text.slice(at));
  return node;
}

function kindText(kinds) {
  const keyword = kinds.includes('keyword');
  const semantic = kinds.includes('semantic');
  if (keyword && semantic) return t('단어 · 뜻');
  return semantic ? t('뜻') : t('단어');
}

/** 누르면 열 수 있는 줄. 키보드로도 고를 수 있게 tabindex를 둔다. */
function openable(node, path, line) {
  node.tabIndex = 0;
  node.dataset.path = path;
  node.dataset.line = String(line || 0);
  node.classList.add('openable');
  return node;
}

function renderItem(item) {
  const li = element('li', 'result');
  li.dataset.kinds = item.kinds.join(' ');

  const firstLine = item.lines.length > 0 ? item.lines[0].line : (item.excerpt ? item.excerpt.line : 0);
  const head = openable(element('div', 'result-head'), item.path, firstLine);
  head.append(element('span', 'result-name', item.name), element('span', 'result-kind', kindText(item.kinds)));
  if (typeof item.similarity === 'number') {
    const score = element('span', 'result-score', t('유사도 {0}', item.similarity.toFixed(3)));
    score.title = t('질문과 뜻이 가까운 정도 (높을수록 가까움)');
    head.append(score);
  }
  head.title = item.path;
  li.append(head);
  if (item.folder) li.append(element('div', 'result-folder', item.folder));

  for (const line of item.lines) {
    const row = openable(element('div', 'result-line'), item.path, line.line);
    row.append(element('span', 'line-number', String(line.line)), marked('line-text', line.text, line.marks));
    li.append(row);
  }

  if (item.excerpt) {
    const row = openable(element('div', 'result-line excerpt'), item.path, item.excerpt.line);
    if (item.heading) row.append(element('span', 'excerpt-heading', item.heading + ' — '));
    row.append(marked('line-text', item.excerpt.text, item.excerpt.marks));
    li.append(row);
  }
  return li;
}

function renderResults(payload) {
  // 합친 결과로 바꿀 때 키보드로 고르던 줄을 잃지 않게 한다.
  const focused = resultList.contains(document.activeElement) ? document.activeElement : null;
  const focusKey = focused ? `${focused.dataset.path}\n${focused.dataset.line}` : null;

  resultList.textContent = '';
  for (const item of payload.items || []) resultList.append(renderItem(item));

  if (focusKey) {
    const again = openables().find((node) => `${node.dataset.path}\n${node.dataset.line}` === focusKey);
    if (again) again.focus();
  }

  const count = payload.total || 0;
  const parts = [];
  if (count > 0) parts.push(t('결과 {0}개', count));
  if (payload.pending) parts.push(t('뜻 검색 중...'));
  if (payload.note) parts.push(payload.note);
  summary.textContent = parts.join(' · ');
  summary.hidden = summary.textContent === '';
  summary.classList.toggle('pending', payload.pending === true);

  if (query.value.trim() !== '') {
    empty.textContent = count === 0 && !payload.pending ? t('결과가 없습니다.') : '';
  }
  refreshEmpty();
}

function openTarget(node) {
  post('search.open', { path: node.dataset.path, line: Number(node.dataset.line || 0) });
}

function openables() {
  return Array.from(resultList.querySelectorAll('.openable'));
}

// ── 뜻 결과 범위 ─────────────────────────────────────────────────────────

function renderRange(payload) {
  range.hidden = payload.available !== true;
  const custom = range.querySelector('option[value="custom"]');
  custom.hidden = payload.value !== 'custom';
  custom.textContent = t('직접 ({0}, {1}개)', Number(payload.gap).toFixed(2), payload.max);
  range.value = payload.value;
}

range.addEventListener('change', () => {
  // 설정을 바꾸고 같은 검색어로 바로 다시 찾는다. 메시지는 보낸 순서대로 처리된다.
  post('search.setRange', { range: range.value });
  if (queryTimer) clearTimeout(queryTimer);
  if (query.value.trim() !== '') sendQuery();
});

query.addEventListener('input', () => {
  if (queryTimer) clearTimeout(queryTimer);
  queryTimer = setTimeout(sendQuery, QUERY_DELAY_MS);
});

query.addEventListener('keydown', (event) => {
  if (event.key === 'Escape' && query.value !== '') {
    event.preventDefault();
    query.value = '';
    sendQuery();
  } else if (event.key === 'ArrowDown') {
    const first = openables()[0];
    if (first) {
      event.preventDefault();
      first.focus();
    }
  } else if (event.key === 'Enter') {
    // 기다리지 않고 바로 찾는다. 이미 결과가 있으면 첫 결과를 연다.
    event.preventDefault();
    if (queryTimer) {
      clearTimeout(queryTimer);
      sendQuery();
    } else if (openables()[0]) {
      openTarget(openables()[0]);
    }
  }
});

resultList.addEventListener('click', (event) => {
  const target = event.target.closest('.openable');
  if (target) openTarget(target);
});

resultList.addEventListener('keydown', (event) => {
  const target = event.target.closest('.openable');
  if (!target) return;
  const all = openables();
  const index = all.indexOf(target);
  if (event.key === 'Enter') {
    event.preventDefault();
    openTarget(target);
  } else if (event.key === 'ArrowDown' && index + 1 < all.length) {
    event.preventDefault();
    all[index + 1].focus();
  } else if (event.key === 'ArrowUp') {
    event.preventDefault();
    if (index > 0) all[index - 1].focus();
    else query.focus();
  } else if (event.key === 'Escape') {
    event.preventDefault();
    query.focus();
  }
});

/** 지금 화면의 상태를 호스트에 알린다. 진단과 smoke test에 쓴다. 검색어와 경로는 싣지 않는다. */
function report() {
  post('search.rendered', {
    state: workspace.dataset.state || null,
    scanning: lastWorkspace.scanning === true,
    documentCount: typeof lastWorkspace.documentCount === 'number' ? lastWorkspace.documentCount : null,
    results: resultList.children.length,
    phase: lastPhase,
    semantic: lastSemantic,
  });
}

on('search.results', (payload) => {
  // 앞 검색의 늦은 결과는 버린다. 같은 검색의 합친 결과(merged)는 받는다.
  if (payload.id < querySeq || payload.id < shownId) return;
  shownId = payload.id;
  lastPhase = payload.phase || null;
  lastSemantic = (payload.items || []).filter((item) => item.kinds.includes('semantic')).length;
  renderResults(payload);
  report();
});

on('search.workspace', (payload) => {
  lastWorkspace = payload;
  renderWorkspace(payload);
  refreshIndexBar();
  refreshEmpty();
  report();
});

on('search.range', renderRange);

on('search.notice', (payload) => {
  noticeText.textContent = payload.text || '';
  notice.dataset.kind = payload.kind === 'error' ? 'error' : 'info';
  notice.hidden = !payload.text;
});

document.getElementById('notice-close').addEventListener('click', () => {
  notice.hidden = true;
});

refreshEmpty();
