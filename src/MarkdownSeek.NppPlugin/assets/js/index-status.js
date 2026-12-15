// 색인 상태 줄과 상세 화면. Design Ref: workspace-search §9
// 호스트가 search.indexState로 상태를 보낸다(1초에 한 번까지). 단추는 search.index { action }을 보낸다.
import { on, post } from './bridge.js';
import { t } from './i18n.js';

const bar = document.getElementById('index-bar');
const detail = document.getElementById('index-detail');
const workspace = document.getElementById('workspace');

let state = { status: 'off' };
let detailOpen = false;

function element(tag, className, text) {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined) node.textContent = text;
  return node;
}

function action(text, name) {
  const node = element('button', 'link-button', text);
  node.type = 'button';
  node.addEventListener('click', () => post('search.index', { action: name }));
  return node;
}

function toggle() {
  const node = element('button', 'link-button', detailOpen ? t('접기') : t('자세히'));
  node.type = 'button';
  node.setAttribute('aria-expanded', String(detailOpen));
  node.addEventListener('click', () => {
    detailOpen = !detailOpen;
    render();
  });
  return node;
}

/** 초 → "약 3분", "약 1시간 20분". */
function duration(seconds) {
  if (seconds === null || seconds === undefined) return '';
  if (seconds < 60) return t('1분 미만');
  const minutes = Math.round(seconds / 60);
  if (minutes < 60) return t('약 {0}분', minutes);
  return t('약 {0}시간 {1}분', Math.floor(minutes / 60), minutes % 60);
}

function progressText() {
  const done = (state.done || 0) + (state.failed || 0);
  return state.total > 0 ? `${done} / ${state.total}` : '';
}

/** 상태 줄의 글. */
function statusText() {
  switch (state.status) {
    case 'planning':
      return t('색인: 바뀐 파일을 찾는 중...');
    case 'running': {
      if (state.previous) {
        return t('이전 폴더 {0}의 색인을 마치는 중 ({1} / {2})', state.previous, state.previousDone, state.previousTotal);
      }
      let text = t('색인 중 {0}', progressText());
      if (state.remaining !== null && state.remaining !== undefined) text += ' · ' + t('남은 시간 {0}', duration(state.remaining));
      return text;
    }
    case 'paused':
      return t('색인 일시정지 {0}', progressText());
    case 'stopped':
      return t('색인 중지됨 {0}', progressText());
    case 'done':
      return t('뜻 검색 준비됨 · 문서 {0}개', state.indexedFiles || 0);
    case 'modelChanged':
      return t('색인 모델({0})과 설정 모델({1})이 다릅니다. 다시 색인할 때까지 단어 검색만 합니다.', state.indexModel || '?', state.model || '?');
    case 'error':
      return t('색인 멈춤: {0}', state.error || '');
    default:
      return '';
  }
}

function barActions() {
  const list = [];
  switch (state.status) {
    case 'running':
    case 'planning':
      list.push(action(t('일시정지'), 'pause'));
      break;
    case 'paused':
    case 'stopped':
      list.push(action(t('계속'), 'resume'));
      break;
    case 'modelChanged':
      list.push(action(t('처음부터 다시'), 'rebuild'));
      break;
    case 'error':
      list.push(action(t('다시 시도'), 'retry'), action(t('설정'), 'enable'));
      break;
    default:
      break;
  }
  list.push(toggle());
  return list;
}

function renderBar() {
  bar.textContent = '';
  bar.dataset.status = state.status;
  const text = element('span', 'index-text', statusText());
  text.title = text.textContent;
  const actions = element('span', 'index-actions');
  actions.append(...barActions());
  bar.append(text, actions);

  if (state.status === 'running' && state.total > 0) {
    const meter = element('div', 'index-meter');
    const fill = element('div', 'index-meter-fill');
    fill.style.width = `${Math.min(100, Math.round((((state.done || 0) + (state.failed || 0)) * 100) / state.total))}%`;
    meter.append(fill);
    bar.append(meter);
  }
}

function row(list, name, value) {
  if (value === null || value === undefined || value === '') return;
  list.append(element('dt', null, name), element('dd', null, String(value)));
}

function fileList(title, items, describe) {
  const section = element('div', 'index-files');
  section.append(element('div', 'index-files-title', title));
  const list = element('ul');
  for (const item of items) list.append(element('li', null, describe(item)));
  section.append(list);
  return section;
}

function renderDetail() {
  detail.textContent = '';
  const list = element('dl', 'index-facts');
  row(list, t('폴더'), state.folder);
  row(list, t('모델'), state.dims ? `${state.model} (${t('차원 {0}', state.dims)})` : state.model);
  row(list, t('서버'), state.server);
  row(list, t('색인된 문서'), t('{0}개 · 조각 {1}개', state.indexedFiles || 0, state.indexedChunks || 0));
  if (state.total > 0) {
    row(list, t('이번 회차'), t('{0}개 중 {1}개 완료 · 실패 {2}개 · 대기 {3}개', state.total, state.done || 0, state.failed || 0, state.waiting || 0));
    row(list, t('조각'), t('{0}개 · 다시 씀 {1}개 · 새로 임베딩 {2}개', state.chunks || 0, state.reused || 0, state.embedded || 0));
  }
  if (state.skipped > 0) row(list, t('건너뜀'), t('크기 상한을 넘는 파일 {0}개', state.skipped));
  if (state.current) {
    const chunk = state.currentChunks > 0 ? ` (${state.currentChunk} / ${state.currentChunks})` : '';
    row(list, t('지금 파일'), state.current + chunk);
  }
  if (state.elapsed > 0) row(list, t('걸린 시간'), duration(state.elapsed));
  if (state.remaining !== null && state.remaining !== undefined) row(list, t('남은 시간'), duration(state.remaining));
  detail.append(list);

  if (state.failedFiles && state.failedFiles.length > 0) {
    detail.append(fileList(t('색인하지 못한 파일'), state.failedFiles, (item) => `${item.path} — ${item.reason}`));
  }
  if (state.waitingFiles && state.waitingFiles.length > 0) {
    detail.append(fileList(t('기다리는 파일'), state.waitingFiles, (item) => item));
  }

  const actions = element('div', 'index-detail-actions');
  if (state.status === 'paused' || state.status === 'stopped') actions.append(action(t('계속'), 'resume'));
  if (state.status === 'running' || state.status === 'planning') actions.append(action(t('일시정지'), 'pause'), action(t('중지'), 'stop'));
  actions.append(action(t('다시 비교'), 'rescan'), action(t('처음부터 다시'), 'rebuild'));
  detail.append(actions);
}

/** 작업 폴더 상태가 바뀌면 search.js가 부른다(bridge는 메시지 종류마다 처리기를 하나만 받는다). */
export function refreshIndexBar() {
  render();
}

function render() {
  const visible = workspace.dataset.state === 'ok' && state.status && state.status !== 'off';
  bar.hidden = !visible;
  detail.hidden = !visible || !detailOpen;
  if (!visible) return;
  renderBar();
  if (detailOpen) renderDetail();
}

on('search.indexState', (payload) => {
  state = payload || { status: 'off' };
  render();
});
