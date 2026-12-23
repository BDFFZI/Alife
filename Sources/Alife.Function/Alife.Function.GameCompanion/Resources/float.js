const api = window.companion;
const byId = id => document.getElementById(id);
const panel = byId('panel');
const menu = byId('menu');
const run = byId('run');
const overlay = byId('overlay');
const search = byId('query');
const list = byId('games');
const samples = byId('values');
const toggle = byId('toggle');
const statusBadge = byId('status');
const back = byId('back');
const updateDialog = byId('confirm-update');

let games = [];
let selected = '';
let snapshot = null;
let filter = 'all';
let noticeTimer;
let refreshId = 0;

function hint(message) {
  const notice = byId('notice');
  notice.textContent = message;
  notice.hidden = false;
  clearTimeout(noticeTimer);
  noticeTimer = setTimeout(() => notice.hidden = true, 3200);
}

async function refresh(checkOnline = false) {
  const request = ++refreshId;
  try {
    const result = await (checkOnline ? api.refreshMarket() : api.floatGames());
    if (request !== refreshId) return;
    if (result == null) {
      await refresh();
      hint('在线刷新失败，请稍后手动刷新');
      return;
    }
    games = result;
    if (selected && !snapshot && !currentGame()) {
      showMenu();
      return;
    }
    if (selected) {
      renderRun();
      if (overlay.checked) await api.floatOverlayView(true, selected);
    } else renderMenu();
  } catch (error) {
    console.error(error);
    hint('无法读取陪玩配置');
  }
}

function renderMenu() {
  const query = search.value.trim().toLowerCase();
  const cards = document.createDocumentFragment();
  for (const game of games) {
    if ((filter === 'local' && !game.installed) || (filter === 'online' && game.installed)) continue;
    if (query && ![game.name, game.author, game.description].some(value => value?.toLowerCase().includes(query))) continue;

    const card = byId('game').content.firstElementChild.cloneNode(true);
    const name = card.querySelector('strong');
    name.textContent = name.title = game.name;
    const badge = card.querySelector('.badge');
    badge.textContent = game.installed ? '本地' : '在线';
    badge.classList.toggle('online', !game.installed);
    const info = [];
    if (game.author?.trim()) info.push('作者 ' + game.author.trim());
    if (game.installed) {
      info.push(game.collectors.length + ' 个采样项');
      if (game.width && game.height) info.push(game.width + '×' + game.height);
    }
    const meta = card.querySelector('.meta');
    meta.textContent = meta.title = info.join(' · ');
    card.querySelector('.description').textContent = game.description?.trim() || '';

    const enter = card.querySelector('.enter');
    enter.textContent = game.installed ? '进入' : '下载';
    enter.title = enter.textContent + '「' + game.name + '」';
    enter.classList.toggle('primary', !game.installed);
    enter.onclick = () => game.installed ? showRun(game.name) : install(game, enter);
    if (game.hasUpdate) {
      const update = card.querySelector('.update');
      update.hidden = false;
      update.onclick = () => {
        updateDialog.querySelector('p').textContent = '更新「' + game.name + '」会覆盖本地修改，确定继续吗？';
        updateDialog.returnValue = '';
        updateDialog.onclose = () => {
          if (updateDialog.returnValue === 'update') install(game, update);
        };
        updateDialog.showModal();
      };
    }
    cards.append(card);
  }
  byId('total').textContent = cards.childElementCount + ' 个配置';
  if (!cards.childElementCount)
    cards.append(emptyMessage(query ? '没有匹配的配置，试试其他关键词' :
      filter === 'online' ? '暂无可下载的配置' : '暂无配置，可以在本地配置编辑器中新建'));
  list.replaceChildren(cards);
}

function emptyMessage(text) {
  const empty = document.createElement('div');
  empty.className = 'empty';
  empty.textContent = text;
  return empty;
}

async function install(game, button) {
  button.disabled = true;
  try {
    const name = await api.downloadOnlineGame(game.name, game.installed);
    await refresh();
    if (!game.installed && !snapshot) {
      if (filter === 'online') setFilter('local');
      showRun(name);
    }
    hint(game.installed ? '已更新到本地' : '已下载到本地');
  } catch (error) {
    hint(error.message);
  } finally {
    button.disabled = false;
  }
}

byId('contribute').onclick = () => {
  byId('share-error').hidden = true;
  byId('share').showModal();
};

byId('github').onclick = async () => {
  byId('share-error').hidden = await api.openMarketDirectory();
};

function currentGame() {
  return games.find(game => game.installed && game.name === selected);
}

function clearOverlay() {
  if (!overlay.checked) return;
  overlay.checked = false;
  api.floatOverlayView(false, selected);
}

function showMenu() {
  clearOverlay();
  selected = '';
  run.hidden = back.hidden = statusBadge.hidden = true;
  menu.hidden = false;
  byId('title').textContent = '选择陪玩配置';
  byId('notice').hidden = true;
  renderMenu();
}

function showRun(name) {
  if (selected !== name) clearOverlay();
  selected = name;
  search.blur();
  menu.hidden = true;
  run.hidden = back.hidden = statusBadge.hidden = false;
  byId('title').textContent = name;
  byId('notice').hidden = true;
  samples.replaceChildren();
  renderRun();
}

function onSnapshot(data) {
  const wasRunning = !!snapshot;
  snapshot = data.State === 1 ? data : null;
  byId('ball-dot').classList.toggle('on', !!snapshot);
  if (snapshot && snapshot.GameName !== selected) {
    document.querySelector('dialog[open]')?.close();
    showRun(snapshot.GameName);
  } else if (selected && !panel.hidden) {
    if (wasRunning && snapshot) renderValues();
    else renderRun();
  }
  if (wasRunning && !snapshot) refresh();
}

function renderRun() {
  const running = !!snapshot;
  back.disabled = running;
  back.title = running ? '请先关闭陪玩再切换配置' : '返回菜单';
  statusBadge.classList.toggle('on', running);
  statusBadge.textContent = running ? '运行中' : '未开启';
  toggle.textContent = running ? '关闭陪玩' : '开启陪玩';
  toggle.className = running ? 'danger' : 'primary';
  if (!panel.hidden) renderValues();
}

function renderValues() {
  const collectors = snapshot
    ? Object.entries(snapshot.Enabled).map(([name, enabled]) => ({ name, enabled }))
    : currentGame()?.collectors || [];
  if (!collectors.length) {
    samples.replaceChildren(emptyMessage('暂无采样项，请在编辑器中添加'));
    return;
  }
  if (samples.children.length !== collectors.length ||
      collectors.some((item, index) => samples.children[index].dataset.name !== item.name)) {
    samples.replaceChildren(...collectors.map(createRow));
  }
  collectors.forEach(({name, enabled}, index) => {
    const row = samples.children[index];
    row.querySelector('input').checked = enabled;
    row.classList.toggle('disabled', !enabled);
    const current = snapshot?.CurrentValues[name];
    const pushed = snapshot?.PushedValues[name];
    const values = [snapshot?.DebugValues[name], current, pushed];
    values.forEach((value, column) => {
      const cell = row.children[column + 1];
      const text = value ?? '—';
      if (cell.textContent !== text) cell.textContent = cell.title = text;
    });
    const pending = enabled && current != null && current !== pushed;
    const ticks = pending ? snapshot.LastUpdateTimeTicks[name] : 0;
    if (row.dataset.ticks === String(ticks)) return;
    row.dataset.ticks = ticks;
    row.getAnimations().forEach(animation => animation.cancel());
    if (!ticks) return;
    const debounce = Math.max(0, snapshot.DebounceSeconds[name]) * 1000;
    const expiry = snapshot.ExpireSeconds[name] * 1000;
    const elapsed = Date.now() - (ticks - 621355968000000000) / 10000;
    if (debounce + expiry > 0) row.animate([
      { backgroundSize: '0% 100%, 0% 100%' },
      { backgroundSize: '100% 100%, 0% 100%', offset: debounce / (debounce + expiry) },
      { backgroundSize: '100% 100%, ' + (expiry ? '100%' : '0%') + ' 100%' }
    ], { duration: debounce + expiry, delay: -elapsed, fill: 'forwards' });
  });
}

function createRow(item) {
  const row = byId('sample').content.firstElementChild.cloneNode(true);
  row.dataset.name = item.name;
  const label = row.querySelector('label span');
  label.textContent = label.title = item.name;
  row.querySelector('input').onchange = async event => {
    const checked = event.target.checked;
    const collector = currentGame()?.collectors.find(entry => entry.name === item.name);
    if (collector) collector.enabled = checked;
    row.classList.toggle('disabled', !checked);
    await api.floatToggle(selected, item.name, checked);
  };
  return row;
}

toggle.onclick = async () => {
  if (!snapshot && !currentGame()?.collectors.some(item => item.enabled))
    return hint('请先启用至少一个采样项');
  toggle.disabled = true;
  try {
    if (snapshot) await api.floatStop();
    else await api.floatStart(selected);
  } catch (error) {
    hint(error.message);
    await refresh();
  } finally {
    toggle.disabled = false;
  }
};

async function expand() {
  panel.hidden = false;
  byId('ball').hidden = true;
  const needsRefresh = await api.floatExpand();
  await refresh();
  if (needsRefresh && !selected) await refreshOnline();
}

function collapse() {
  if (panel.hidden) return;
  search.blur();
  panel.hidden = true;
  byId('ball').hidden = false;
  api.floatCollapse();
}

search.oninput = renderMenu;
function setFilter(source) {
  filter = source;
  for (const button of document.querySelectorAll('[data-filter]'))
    button.setAttribute('aria-pressed', button.dataset.filter === filter);
  renderMenu();
}

document.querySelector('nav').onclick = event => {
  if (event.target.dataset.filter) setFilter(event.target.dataset.filter);
};
byId('refresh').onclick = refreshOnline;
async function refreshOnline() {
  const button = byId('refresh');
  button.disabled = true;
  await refresh(true);
  button.disabled = false;
}
byId('folder').onclick = byId('share-folder').onclick = api.openConfigFolder;
byId('manage').onclick = () => api.floatEdit('');
byId('edit').onclick = () => api.floatEdit(selected);
overlay.onchange = () => api.floatOverlayView(overlay.checked, selected);
back.onclick = showMenu;
byId('collapse').onclick = collapse;
byId('help').onclick = () => {
  byId('menu-help').hidden = menu.hidden;
  byId('run-help').hidden = run.hidden;
  byId('guide').showModal();
};

api.onFloatCharacter(name => byId('character').textContent = name);
api.onFloatResetCollapsed(collapse);
api.onFloatData(onSnapshot);
api.onConfigSaved(() => refresh());
setupDrag(byId('ball'), expand);
setupDrag(panel);

// JS 拖动：pointerdown 时从主进程获取窗口基准位置(GetPosition，DIP)，
// pointermove 用「基准 + 累计屏幕位移」绝对定位（仅移动，不带宽高）。
// 必须用 pointer + setPointerCapture：Android WebView 在手指拖动时不会补发 mousemove，
// 且窗口跟着手指移动后只有捕获中的指针才能继续收到事件。
// 无位移的放开视为点击触发 clickAction。
function setupDrag(el, clickAction) {
  let pointerId = null;
  let moved = false;
  let baseX = 0, baseY = 0, sx = 0, sy = 0;

  el.addEventListener('pointerdown', (e) => {
    if (pointerId !== null || e.isPrimary === false || e.button !== 0) return;
    if (e.target.closest('button, input, label, dialog')) return;
    if (e.pointerType !== 'mouse' && e.target.closest('.scroll')) return;
    pointerId = e.pointerId;
    moved = false;
    sx = e.screenX;
    sy = e.screenY;
    // 先用浏览器报告的窗口位置，避免等主进程返回前指针移动会跳到 (0,0)
    baseX = window.screenX;
    baseY = window.screenY;
    el.setPointerCapture(e.pointerId);
    e.preventDefault();
    api.floatGetPos().then((base) => {
      if (pointerId !== e.pointerId) return;
      baseX = base.x;
      baseY = base.y;
    }).catch(() => {});
  });

  el.addEventListener('pointermove', (e) => {
    if (pointerId !== e.pointerId) return;
    const dx = e.screenX - sx;
    const dy = e.screenY - sy;
    if (moved === false && Math.abs(dx) + Math.abs(dy) <= 3) return;
    moved = true;
    api.floatMove(baseX + dx, baseY + dy);
  });

  function end(e, cancelled) {
    if (pointerId !== e.pointerId) return;
    pointerId = null;
    if (el.hasPointerCapture(e.pointerId)) el.releasePointerCapture(e.pointerId);
    if (cancelled === false && moved === false && clickAction) clickAction();
  }

  el.addEventListener('pointerup', (e) => end(e, false));
  el.addEventListener('pointercancel', (e) => end(e, true));
  el.addEventListener('lostpointercapture', (e) => {
    if (pointerId === e.pointerId) pointerId = null;
  });
}
