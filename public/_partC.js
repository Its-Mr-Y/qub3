const DYN = { k: 1, acc: 0, n: 0, best: 1e9, t: 0 };
// Suggestions stay in memory until accepted; a retry keeps the same durable reference.
{
  const dialog = $('#suggestiondialog'),
    form = $('#suggestform'),
    text = $('#suggesttext'),
    category = $('#suggestcategory'),
    status = $('#suggeststatus'),
    sendButton = $('#suggestsend');
  let pending = null,
    sending = false;
  $('#opensuggestion').onclick = () => {
    for (const k in K) K[k] = false;
    dialog.showModal();
    text.focus();
  };
  $('#suggestclose').onclick = () => dialog.close();
  text.addEventListener('input', () => {
    $('#suggestcount').textContent = text.value.length + ' / 4000';
    status.textContent = '';
    pending = null;
  });
  category.addEventListener('change', () => {
    pending = null;
  });
  // Keep gameplay shortcuts and pointer capture out of the feedback dialog.
  dialog.addEventListener('keydown', e => e.stopPropagation());
  dialog.addEventListener('keyup', e => e.stopPropagation());
  dialog.addEventListener('mousedown', e => e.stopPropagation());
  dialog.addEventListener('close', () => {
    for (const k in K) K[k] = false;
    $('#opensuggestion').focus();
  });
  form.addEventListener('submit', async e => {
    e.preventDefault();
    if (sending) return;
    const value = text.value.trim();
    if (value.length < 5) {
      status.textContent = 'Please write at least 5 characters.';
      text.focus();
      return;
    }
    if (!pending) {
      const bytes = new Uint8Array(16);
      crypto.getRandomValues(bytes);
      pending = {
        id: [...bytes].map(b => b.toString(16).padStart(2, '0')).join(''),
        text: value,
        category: category.value,
      };
    }
    sending = true;
    sendButton.disabled = true;
    text.disabled = true;
    category.disabled = true;
    status.textContent = 'Sending…';
    try {
      const r = await fetch('/api/suggestions', {
          method: 'POST',
          credentials: 'same-origin',
          headers: { 'content-type': 'application/json' },
          body: JSON.stringify(pending),
          signal: AbortSignal.timeout(15000),
        }),
        j = await r.json();
      if (!r.ok) throw Error(j.error || 'Could not send. Please try again.');
      text.value = '';
      pending = null;
      $('#suggestcount').textContent = '0 / 4000';
      status.textContent =
        j.status === 'sent'
          ? 'Thank you! Your feedback was accepted by the mail server.'
          : 'Thank you! Your feedback is saved and queued for email delivery.';
    } catch (err) {
      status.textContent =
        err.name === 'TimeoutError' ? 'The request timed out. Your text is still here; retry safely.' : err.message;
    } finally {
      sending = false;
      sendButton.disabled = false;
      text.disabled = false;
      category.disabled = false;
    }
  });
}
// ---------- desktop bridge (present only inside the QUB3 desktop app)
const NATIVE = window.qub3native || null;
let NCFG = null,
  DL = false,
  needRestart = false,
  needReload = false;
if (NATIVE)
  NATIVE.get()
    .then(c => {
      NCFG = c;
      renderMenu();
    })
    .catch(() => {});
else
  fetch('/download/QUB3-win-x64.zip', { method: 'HEAD' })
    .then(r => {
      DL = r.ok;
      if (G.state === 'menu') renderMenu();
    })
    .catch(() => {});

// ---------- bindings: every action has a keyboard/mouse input and a controller button
const ACTIONS = [
  ['fire1', 'Fire primary', 'Mouse0', 7],
  ['fire2', 'Fire secondary', 'Mouse2', 6],
  ['thrUp', 'Throttle up', 'KeyW', null],
  ['thrDown', 'Throttle down', 'KeyS', null],
  ['strafeL', 'Strafe left', 'KeyA', null],
  ['strafeR', 'Strafe right', 'KeyD', null],
  ['up', 'Thrust up', 'Space', 0],
  ['down', 'Thrust down', 'ControlLeft', 1],
  ['rollL', 'Roll left', 'KeyQ', 4],
  ['rollR', 'Roll right', 'KeyE', 5],
  ['boost', 'Boost', 'ShiftLeft', 10],
  ['flare', 'Flares', 'KeyF', 3],
  ['repair', 'Repair kit', 'KeyR', 12],
  ['skill', 'Ship skill', 'KeyC', 14],
  ['mode', 'Combat / tool mode', 'KeyT', 15],
  ['hack', 'Hack wreck or container', 'KeyH', 13],
  ['chat', 'Chat (sector)', 'Enter', null],
  ['invite', 'Invite aimed pilot to party', 'KeyG', null],
  ['accept', 'Accept party invite', 'KeyU', null],
  ['brake', 'Air brake (hold to slow to a stop)', 'KeyX', 2],
  ['engine', 'Engines on / off', 'KeyY', [8, 12]],
  ['gear', 'Landing gear up / down', 'KeyN', [8, 13]],
  ['pov', 'Switch view (cockpit / chase)', 'KeyV', 11],
  ['freecam', 'Toggle freecam', 'KeyB', null],
  ['board', 'Scoreboard (hold)', 'Tab', 8],
  ['menu', 'Release controls', 'Escape', 9],
];
const PADNAMES = [
  'A',
  'B',
  'X',
  'Y',
  'LB',
  'RB',
  'LT',
  'RT',
  'View',
  'Menu',
  'Left stick press',
  'Right stick press',
  'D-pad up',
  'D-pad down',
  'D-pad left',
  'D-pad right',
  'Guide',
];
const BK = {},
  BP = {};
function samePadBind(a, b) {
  return JSON.stringify(a) === JSON.stringify(b);
}
function refreshBinds() {
  for (const [a, , k, p] of ACTIONS) {
    const o = me.set.binds[a] || {};
    BK[a] = o.k !== undefined ? o.k : k;
    BP[a] = o.p !== undefined ? o.p : p;
  }
  // New defaults must not steal an explicitly saved custom button assignment.
  for (const [a] of ACTIONS)
    if (
      me.set.binds[a]?.p === undefined &&
      BP[a] != null &&
      ACTIONS.some(([b]) => b !== a && me.set.binds[b]?.p !== undefined && samePadBind(BP[a], BP[b]))
    )
      BP[a] = null;
  // Let legacy custom keys take priority when applying the swapped keyboard defaults.
  for (const [action, previousKey] of [
    ['brake', 'KeyY'],
    ['engine', 'KeyX'],
  ]) {
    if (me.set.binds[action]?.k !== undefined) continue;
    const taken = key => ACTIONS.some(([other]) => other !== action && BK[other] === key);
    if (taken(BK[action])) BK[action] = taken(previousKey) ? '' : previousKey;
  }
  if (me.set.binds.gear?.k === undefined && ACTIONS.some(([a]) => a !== 'gear' && BK[a] === BK.gear))
    BK.gear = ['KeyN', 'KeyJ', 'KeyB', 'KeyM'].find(k => !ACTIONS.some(([a]) => a !== 'gear' && BK[a] === k)) || '';
  if (me.set.binds.freecam?.k === undefined && ACTIONS.some(([a]) => a !== 'freecam' && BK[a] === BK.freecam))
    BK.freecam = '';
}
refreshBinds();
const keyName = c =>
  !c
    ? '—'
    : c.startsWith('Mouse')
      ? ['Left mouse', 'Middle mouse', 'Right mouse', 'Mouse 4', 'Mouse 5'][+c.slice(5)] || c
      : c.startsWith('Key')
        ? c.slice(3)
        : c.startsWith('Digit')
          ? c.slice(5)
          : {
              ShiftLeft: 'Left Shift',
              ShiftRight: 'Right Shift',
              ControlLeft: 'Left Ctrl',
              ControlRight: 'Right Ctrl',
              AltLeft: 'Left Alt',
              AltRight: 'Right Alt',
              Space: 'Space',
              Escape: 'Esc',
              Tab: 'Tab',
              CapsLock: 'Caps Lock',
              Enter: 'Enter',
              Backquote: '`',
            }[c] || c.replace(/^Arrow/, 'Arrow ');
const padName = i =>
  Array.isArray(i)
    ? i.map(padName).join(' + ')
    : i === null || i === undefined
      ? 'Unbound'
      : PADNAMES[i] || 'Button ' + i;
const PAD = {
  gp: null,
  b: [],
  prev: [],
  used: new Set(),
  lx: 0,
  ly: 0,
  rx: 0,
  ry: 0,
  name: '',
  active: false,
  navT: 0,
};
function padDown(binding, buttons) {
  return binding != null && (Array.isArray(binding) ? binding.every(i => buttons[i]) : !!buttons[binding]);
}
function padHeld(binding) {
  return padDown(binding, PAD.b) && (Array.isArray(binding) || !PAD.used.has(binding));
}
function padBindingEdge(binding) {
  return padHeld(binding) && !padDown(binding, PAD.prev);
}
const moveStick = () => (me.set.padSwap ? 'Right stick' : 'Left stick');
const steerStick = () => (me.set.padSwap ? 'Left stick' : 'Right stick');
function padActionName(a, compact = false) {
  const direction = { thrUp: '↑', thrDown: '↓', strafeL: '←', strafeR: '→' }[a],
    stick = compact ? (me.set.padSwap ? 'RS' : 'LS') : moveStick();
  if (a === 'steer') return compact ? (me.set.padSwap ? 'LS' : 'RS') : steerStick();
  const button = padName(BP[a]),
    name = compact
      ? button
          .replaceAll('Left stick press', 'L3')
          .replaceAll('Right stick press', 'R3')
          .replaceAll(' + ', '+')
          .replaceAll('D-pad up', 'D↑')
          .replaceAll('D-pad down', 'D↓')
          .replaceAll('D-pad left', 'D←')
          .replaceAll('D-pad right', 'D→')
      : button;
  return direction ? stick + ' ' + direction + (BP[a] == null ? '' : ' / ' + name) : name;
}
function controlHeld(a) {
  if (!PAD.active) return !!K[BK[a]];
  return !!(
    padHeld(BP[a]) ||
    (a === 'thrUp' && PAD.ly < 0) ||
    (a === 'thrDown' && PAD.ly > 0) ||
    (a === 'strafeL' && PAD.lx < 0) ||
    (a === 'strafeR' && PAD.lx > 0) ||
    (a === 'steer' && (PAD.rx || PAD.ry))
  );
}
function act(a) {
  const k = BK[a];
  return !!((k && K[k]) || padHeld(BP[a]));
}
const padEdge = i => PAD.b[i] && !PAD.prev[i];
function rumble(strong, weak, ms) {
  const gp = PAD.gp;
  if (!me.set.rumble || !gp || !gp.vibrationActuator) return;
  try {
    gp.vibrationActuator
      .playEffect('dual-rumble', { duration: ms, strongMagnitude: strong, weakMagnitude: weak })
      .catch(() => {});
  } catch (e) {}
}
function dead(x, y) {
  const m = Math.hypot(x, y),
    d = me.set.padDead;
  if (m < d) return [0, 0];
  const k = Math.min(1, (m - d) / (1 - d)) ** 1.5 / m;
  return [x * k, y * k];
}
function pollPad(dt) {
  let gp = null;
  try {
    for (const g of navigator.getGamepads ? navigator.getGamepads() : [])
      if (g && g.connected) {
        gp = g;
        break;
      }
  } catch (e) {}
  if (!gp) gp = xrPad();
  PAD.prev = PAD.b;
  PAD.gp = gp;
  if (!gp) {
    PAD.b = [];
    PAD.used.clear();
    PAD.lx = PAD.ly = PAD.rx = PAD.ry = 0;
    PAD.name = '';
    PAD.active = false;
    PAD.steer = false;
    return;
  }
  PAD.name = gp.id.replace(/\(.*?\)/g, '').trim() || 'Controller';
  PAD.b = gp.buttons.map(b => b.pressed || b.value > 0.35);
  // A combination consumes its component buttons until each is released. This
  // prevents repair/hack/scoreboard from firing during or after a utility chord.
  for (const i of PAD.used) if (!PAD.b[i]) PAD.used.delete(i);
  for (const binding of Object.values(BP))
    if (Array.isArray(binding) && padDown(binding, PAD.b)) for (const i of binding) PAD.used.add(i);
  if (G.state === 'match' && !G.released && !topOverlay())
    for (const [a] of ACTIONS) if (padBindingEdge(BP[a])) latchSkill(a, true);
  const ax = gp.axes,
    sw = me.set.padSwap;
  let [lx, ly] = dead(ax[sw ? 2 : 0] || 0, ax[sw ? 3 : 1] || 0),
    [rx, ry] = dead(ax[sw ? 0 : 2] || 0, ax[sw ? 1 : 3] || 0);
  PAD.lx = lx;
  PAD.ly = ly;
  PAD.rx = rx;
  PAD.ry = ry;
  if (PAD.b.some(x => x) || lx || ly || rx || ry) PAD.active = true;
  if (padBindingEdge(BP.freecam) && (G.freecam || freecamShortcutAvailable())) {
    toggleFreecam();
    return;
  }
  if (G.freecam) {
    if (padBindingEdge(BP.menu) || padEdge(9)) stopFreecam();
    return;
  }
  // menu navigation when you're not flying
  const flying = G.state === 'match' && !G.released && !topOverlay();
  // Dockside screens overlay a live sector, but controller presses here belong to the menu, not flight.
  const dockMenu = G.released && dockedAtHub() && ($('#menu.on') || $('#station.on'));
  if (!flying && !capture && (dockMenu || !(G.state === 'match' && G.released && !topOverlay()))) {
    PAD.navT -= dt;
    const dy = PAD.b[13] || ly > 0.6 ? 1 : PAD.b[12] || ly < -0.6 ? -1 : 0,
      dx = PAD.b[15] || lx > 0.6 ? 1 : PAD.b[14] || lx < -0.6 ? -1 : 0;
    if ((dy || dx) && PAD.navT <= 0) {
      PAD.navT = 0.2;
      const f = document.activeElement;
      if (dx && f && f.type === 'range') {
        f.value = +f.value + dx * (+f.step || 1);
        f.dispatchEvent(new Event('input', { bubbles: true }));
      } else moveFocus(dy || dx);
    }
    if (!dy && !dx) PAD.navT = 0;
    if (padEdge(0)) {
      const f = document.activeElement;
      if (f && f !== document.body) {
        if (f.type === 'checkbox') {
          f.checked = !f.checked;
          f.dispatchEvent(new Event('change', { bubbles: true }));
        } else f.click();
      }
    }
    if (padEdge(1)) padBack();
    if (dockMenu && !topOverlay()) {
      if (!padEdge(1) && padBindingEdge(BP.menu)) padBack();
      return;
    }
  }
  if (
    G.state === 'match' &&
    G.released &&
    !topOverlay() &&
    (PAD.b.some((x, i) => x && !PAD.prev[i]) || PAD.rx || PAD.ry)
  ) {
    takeStick();
    return;
  }
  if (G.state === 'match') {
    if (flying && padBindingEdge(BP.engine)) toggleEngine();
    if (flying && padBindingEdge(BP.gear)) toggleGear();
    if (padBindingEdge(BP.menu)) {
      if (G.released && !topOverlay('setov')) takeStick();
      else if (!G.released && G.cd <= COUNTDOWN) release();
    }
    if (P && !P.alive && !G.released && (padEdge(0) || padEdge(7))) {
      G.specI++;
      if (G.deathT < 4.5) G.deathT = 4.5;
    }
  }
}
function topOverlay(id) {
  for (const o of ['setov', 'hackov', 'loadout', 'pause', 'results']) {
    const e = document.getElementById(o);
    if (e.classList.contains('on')) return id ? o === id : o;
  }
  if (tutorialComplete()) return id ? id === 'tutp' : 'tutp';
  return id ? false : null;
}
function focusables() {
  const top = topOverlay();
  const root = top ? document.getElementById(top) : $('.screen.on');
  if (!root) return [];
  return [
    ...root.querySelectorAll('button:not([disabled]),input:not([disabled]),select:not([disabled]),a[href]'),
  ].filter(e => e.offsetParent !== null && !e.hidden);
}
function moveFocus(d) {
  const list = focusables();
  if (!list.length) return;
  let i = list.indexOf(document.activeElement);
  i = i < 0 ? 0 : (i + d + list.length) % list.length;
  $$('.pf').forEach(e => e.classList.remove('pf'));
  list[i].focus();
  list[i].classList.add('pf');
  list[i].scrollIntoView({ block: 'nearest' });
}
function padBack() {
  if (overlayOn() && !topOverlay()) {
    if (dockMarket.back()) return;
    if ($('#menu').classList.contains('on')) return takeStick();
    return show('menu');
  }
  const top = topOverlay();
  if (top === 'setov') return closeSettings();
  if (top === 'pause') return takeStick();
  if (top === 'results') return show('menu');
  if (G.state === 'menu' && !$('#menu').classList.contains('on') && !$('#starter').classList.contains('on'))
    show('menu');
}
addEventListener('gamepadconnected', () => {
  if ($('#setov').classList.contains('on')) renderSettings();
});
addEventListener('gamepaddisconnected', () => {
  if ($('#setov').classList.contains('on')) renderSettings();
});

// ---------- settings overlay
let setTab = 'controls',
  capture = null,
  bindingQuery = '';
function openSettings() {
  if (G.state === 'match') release();
  $('#setov').classList.add('on');
  $('#fps').style.visibility = 'hidden';
  renderSettings();
}
function closeSettings() {
  capture = null;
  bindingQuery = '';
  $('#setov').classList.remove('on');
  $('#fps').style.visibility = 'visible';
}
const range = (k, l, min, max, step, fmt) =>
  `<label class="sr"><span>${l}</span><input type="range" data-set="${k}" min="${min}" max="${max}" step="${step}" value="${me.set[k]}"><span class="v" data-v="${k}">${fmt(me.set[k])}</span></label>`;
const check = (k, l, note) =>
  `<label class="sr"><span>${l}</span><input type="checkbox" data-set="${k}" ${me.set[k] ? 'checked' : ''}><span class="v">${note || ''}</span></label>`;
const pct = v => Math.round(v * 100) + '%';
function filterBindingRows() {
  const query = bindingQuery.trim().toLowerCase();
  let count = 0;
  for (const row of $$('#binding-list tbody tr')) {
    const action = row.dataset.action;
    const labels = [row.cells[0].textContent, keyName(BK[action]), padActionName(action)];
    row.hidden = !labels.some(label => label.toLowerCase().includes(query));
    if (!row.hidden) count++;
  }
  $('#binding-list').hidden = count === 0;
  $('#binding-empty').hidden = count !== 0;
}
function renderSettings() {
  $$('.tab').forEach(t => t.setAttribute('aria-selected', String(t.dataset.tab === setTab)));
  let h = '';
  if (setTab === 'controls') {
    h += `<div class="sg"><h3>Mouse</h3>${range('sens', 'Mouse sensitivity', 0.2, 3, 0.05, v => (+v).toFixed(2))}${check('inv', 'Invert Y')}${check('showControls', 'Show controls')}</div>
  <div class="sg"><h3>Controller</h3><p class="note">${PAD.gp ? `Connected: ${esc(PAD.name)}` : 'No controller detected. Press any button on it to connect.'} ${steerStick()} steers; ${moveStick().toLowerCase()} throttles and strafes. LS / RS mean left / right stick; L3 / R3 mean stick press. Button labels use the standard Xbox layout.</p>
  ${range('padSens', 'Stick sensitivity', 0.4, 2, 0.1, v => (+v).toFixed(1))}${range('padDead', 'Stick deadzone', 0.05, 0.35, 0.01, pct)}${check('padInv', 'Invert pitch on controller')}${check('padSwap', 'Swap sticks')}${check('rumble', 'Vibration')}</div>
  <div class="sg"><h3>Bindings</h3><label class="f">Search bindings<input type="text" role="searchbox" id="binding-search" aria-controls="binding-list" placeholder="Action, key or controller button" autocomplete="off" spellcheck="false"></label><p id="binding-empty" class="note" role="status" hidden>No matching bindings.</p><table class="binds" id="binding-list"><thead><tr><th>Action</th><th>Keyboard / mouse</th><th>Controller</th></tr></thead><tbody>${ACTIONS.map(([a, l]) => `<tr data-action="${a}"><td>${l}</td><td><button class="kb${capture && capture.a === a && capture.dev === 'k' ? ' wait' : ''}" data-bk="${a}">${capture && capture.a === a && capture.dev === 'k' ? 'Press a key or mouse button…' : keyName(BK[a])}</button></td><td><button class="kb${capture && capture.a === a && capture.dev === 'p' ? ' wait' : ''}" data-bp="${a}">${capture && capture.a === a && capture.dev === 'p' ? 'Press buttons together, then release…' : padActionName(a)}</button></td></tr>`).join('')}</tbody></table>
  <p class="note">Steering is always the mouse or the ${steerStick().toLowerCase()}. Mouse wheel also changes throttle. Default utility bindings: hold View, then press D-pad up for engines or D-pad down for landing gear. To rebind, press a button or combination together, then release all buttons. Unbound actions need an assignment here.</p><div><button class="btn" id="resetbinds">Reset bindings to defaults</button></div></div>`;
  } else if (setTab === 'audio') {
    h += `<div class="sg"><div class="row"><span><span id="music-state"></span> · <strong id="music-track"></strong></span><button class="btn" id="next-track" type="button">Next track</button></div>${check('shuffleMusic', 'Shuffle playlist')}${range('master', 'Master volume', 0, 1, 0.05, pct)}${range('music', 'Music', 0, 1, 0.05, pct)}${range('sfx', 'Effects', 0, 1, 0.05, pct)}${range('eng', 'Engine hum', 0, 1, 0.05, pct)}${check('bgMute', 'Mute when the game is in the background')}</div>`;
  } else {
    const nat = NATIVE && NCFG;
    h += visualSettingsHTML();
    h += `<div class="sg">${
      nat
        ? `<label class="sr"><span>Fullscreen</span><input type="checkbox" data-nat="fullscreen" ${NCFG.fullscreen ? 'checked' : ''}><span class="v">F11</span></label>
   <label class="sr"><span>VSync</span><input type="checkbox" data-nat="vsync" ${NCFG.vsync ? 'checked' : ''}><span class="v">${needRestart ? 'restart' : ''}</span></label>`
        : `<p class="note">VSync and fullscreen are in the desktop app. In a browser, the frame rate follows your monitor.</p>`
    }
   <p class="note">Renderer: <strong>${RENDERER.active === 'webgpu' ? 'WebGPU' : RENDERER.active === 'webgl2-fallback' ? 'WebGL 2 (WebGPU renderer fallback)' : RENDERER.active === 'webgl' ? 'WebGL' : 'Unavailable'}</strong>. ${esc(RENDERER.fallback)}${ALLOW_WEBGPU ? ` <a href="${esc(rendererURL(RENDERER.requested === 'webgl' ? 'webgpu' : 'webgl'))}">${RENDERER.requested === 'webgl' ? 'Try WebGPU (experimental)' : 'Use default WebGL'}</a> — reloads the game and leaves the current flight.` : ''}</p>
   <label class="sr"><span>Graphics preset</span><select data-preset>${['low', 'medium', 'high', 'custom'].map(q => `<option value="${q}" ${me.set.preset === q ? 'selected' : ''}>${q[0].toUpperCase() + q.slice(1)}</option>`).join('')}</select><span class="v"></span></label>
   ${me.set.gpu ? `<p class="note">Detected graphics: ${esc(me.set.gpu)}. Low is built for older laptops and integrated graphics.</p>` : ''}
   <label class="sr"><span>Frame rate cap</span><select data-set="fpsCap">${[
     [0, 'Unlimited'],
     [30, '30'],
     [60, '60'],
     [120, '120'],
     [144, '144'],
     [165, '165'],
     [240, '240'],
   ]
     .map(([v, l]) => `<option value="${v}" ${+me.set.fpsCap === v ? 'selected' : ''}>${l}</option>`)
     .join('')}</select><span class="v"></span></label>
   ${range('scale', 'Render scale', 0.5, 1.5, 0.1, pct)}${check('dynRes', 'Dynamic resolution', '')}
   <label class="sr"><span>Effects quality</span><select data-set="quality">${['low', 'medium', 'high'].map(q => `<option value="${q}" ${me.set.quality === q ? 'selected' : ''}>${q[0].toUpperCase() + q.slice(1)}</option>`).join('')}</select><span class="v"></span></label>
   ${check('aa', 'Anti-aliasing', needReload ? 'reload' : '')}${range('fov', 'Field of view', 60, 100, 1, v => v + '°')}${check('cockpit', 'Cockpit view (first person)', keyName(BK.pov) + ' switches in flight')}${check('cockpitContrast', 'High-contrast cockpit panels', 'Reduces glare through the instruments')}${check('showFps', 'Show frame rate')}${check('vr', 'VR mode (experimental)', XR.on ? 'in VR' : XR.ok ? 'headset found' : XR.why)}${me.set.vr ? `<div class="row"><button class="btn${XR.ok ? ' pri' : ''}" id="vrgo"${XR.ok ? '' : ' disabled'}>${XR.on ? 'Leave VR' : 'Enter VR'}</button></div><p class="note">The headset uses the cockpit in flight and follows the repair mechanic when docked. The HUD is on a panel in front of you. Steer with the mouse, a controller or the VR controllers (triggers fire, grips boost and flares, sticks steer and throttle).</p>` : ''}</div>
   ${needRestart || needReload ? `<div class="row"><button class="btn pri" id="applyrestart">${NATIVE ? 'Restart QUB3 now' : 'Reload now'}</button></div><p class="note">${needRestart ? 'VSync' : 'Anti-aliasing'} changes take effect after a restart.${G.state === 'match' && !G.practice ? ' Restarting mid-match counts as leaving it.' : ''}</p>` : ''}`;
  }
  $('#setbody').innerHTML = h;
  if (setTab === 'controls') {
    const search = $('#binding-search');
    search.value = bindingQuery;
    search.oninput = () => {
      bindingQuery = search.value;
      filterBindingRows();
    };
    filterBindingRows();
  } else if (setTab === 'audio') updateMusicReadout();
}
function rendererURL(mode) {
  const u = new URL(location.href);
  if (mode === 'webgl') u.searchParams.delete('renderer');
  else u.searchParams.set('renderer', mode);
  return u.pathname + u.search + u.hash;
}
function applySetting(k) {
  if (['scale', 'aa', 'quality', 'dynRes', 'fpsCap'].includes(k) && me.set.preset !== 'custom') {
    me.set.preset = 'custom';
    saveMe();
    const ps = document.querySelector('[data-preset]');
    if (ps) ps.value = 'custom';
  }
  if (k === 'shuffleMusic') {
    shuffleQueue = null;
    updateMusicReadout();
    return;
  }
  if (k === 'padSwap') {
    renderSettings();
    return;
  }
  if (k === 'aa') {
    needReload = me.set.aa !== AA_BOOT;
    renderSettings();
    return;
  }
  if (['master', 'music', 'sfx', 'eng', 'bgMute'].includes(k)) applyAudio();
  if (k === 'scale') resize();
  if (k === 'quality') {
    applyQuality();
    resize();
  }
  if (k === 'binds') refreshBinds();
  if (k === 'showFps') $('#fps').textContent = '';
  if (k === 'vr') {
    if (!me.set.vr && XR.on) exitVR();
    renderSettings();
  }
}
function applyQuality() {
  PCAP = { low: 500, medium: 1000, high: PMAX }[me.set.quality] || PMAX;
}
applyQuality();
document.addEventListener('input', e => {
  const k = e.target.dataset && e.target.dataset.set;
  if (!k) return;
  const t = e.target;
  me.set[k] = t.type === 'checkbox' ? t.checked : t.tagName === 'SELECT' && k === 'quality' ? t.value : +t.value;
  saveMe();
  const v = document.querySelector(`[data-v="${k}"]`);
  if (v) {
    const r = t.closest('.sr');
    v.textContent =
      k === 'fov'
        ? t.value + '°'
        : ['sens', 'padSens'].includes(k)
          ? (+t.value).toFixed(k === 'sens' ? 2 : 1)
          : pct(+t.value);
  }
  applySetting(k);
});
document.addEventListener('change', e => {
  const t = e.target;
  if (t.dataset && t.dataset.set && (t.type === 'checkbox' || t.tagName === 'SELECT')) {
    me.set[t.dataset.set] = t.type === 'checkbox' ? t.checked : t.dataset.set === 'quality' ? t.value : +t.value;
    saveMe();
    applySetting(t.dataset.set);
  }
  if (t.matches('[data-visuals]')) {
    setVisualMode(t.checked);
    renderSettings();
    return;
  }
  if (t.matches('[data-visual-feature]')) {
    setVisualFeature(t.dataset.visualFeature, t.checked);
    renderSettings();
    return;
  }
  if (t.dataset && t.dataset.preset !== undefined && PRESETS[t.value]) {
    me.set.preset = t.value;
    Object.assign(me.set, PRESETS[t.value]);
    saveMe();
    applyQuality();
    resize();
    needReload = me.set.aa !== AA_BOOT;
    renderSettings();
    return;
  }
  if (t.dataset && t.dataset.preset !== undefined) {
    me.set.preset = 'custom';
    saveMe();
    return;
  }
  if (t.dataset && t.dataset.nat && NATIVE) {
    const k = t.dataset.nat;
    NATIVE.set({ [k]: t.checked }).then(c => {
      if (k === 'vsync' && c.vsync !== NCFG.bootVsync) needRestart = true;
      NCFG = c;
      renderSettings();
    });
  }
});
function setBind(a, dev, val) {
  const key = dev === 'k' ? 'k' : 'p';
  for (const [o] of ACTIONS)
    if (o !== a && (dev === 'k' ? BK[o] === val : samePadBind(BP[o], val))) {
      me.set.binds[o] = Object.assign({}, me.set.binds[o], { [key]: dev === 'k' ? '' : null });
    }
  me.set.binds[a] = Object.assign({}, me.set.binds[a], { [key]: val });
  saveMe();
  refreshBinds();
  capture = null;
  renderSettings();
}
function captureTick() {
  if (!capture || capture.dev !== 'p' || !PAD.gp) return;
  if (!capture.buttons) {
    if (capture.held.some((held, i) => held && PAD.b[i])) return;
    capture.buttons = new Set();
  }
  PAD.b.forEach((held, i) => {
    if (held) capture.buttons.add(i);
  });
  if (capture.buttons.size && !PAD.b.some(Boolean)) {
    const buttons = [...capture.buttons].sort((a, b) => a - b);
    setBind(capture.a, 'p', buttons.length === 1 ? buttons[0] : buttons);
  }
}

// ---------- input
$('#craftable-only').addEventListener('change', renderStation);
$('#craft-show-all').addEventListener('click', () => {
  const filter = $('#craftable-only');
  filter.checked = false;
  renderStation();
  filter.focus();
});
document.addEventListener('change', e => {
  const t = e.target;
  if (t.matches('select[data-ctier]')) {
    (G.ctier || (G.ctier = {}))[t.dataset.ctier] = +t.value;
    const family = t.dataset.ctier;
    renderStation();
    document.querySelector('select[data-ctier="' + family + '"]').focus();
    return;
  }
  if (t.matches('select[data-refine-qty]')) {
    (G.refineQty || (G.refineQty = {}))[t.dataset.refineQty] = +t.value;
    t.closest('.rrow').querySelector('[data-refine]').dataset.n = t.value;
    return;
  }
  const f = t.closest('select[data-fit]');
  if (f && !f.disabled) send({ t: 'fit', slot: f.dataset.fit, item: f.value || null });
});
document.addEventListener('click', e => {
  const sk = e.target.closest('[data-skill]');
  if (sk) {
    G.skillDetail = sk.dataset.skill;
    renderSkills(!!sk.closest('#station'));
    return;
  }
  const rf = e.target.closest('[data-refine]');
  if (rf && !rf.disabled) {
    send({ t: 'refine', seq: me.tradeSeq + 1, r: rf.dataset.refine, n: +rf.dataset.n });
    return;
  }
  const cf = e.target.closest('[data-craft]');
  if (cf && !cf.disabled) {
    send({ t: 'craft', seq: me.tradeSeq + 1, item: cf.dataset.craft });
    return;
  }
  const eq = e.target.closest('[data-equip]');
  if (eq && !eq.disabled) {
    const slot = eq.closest('.craftcard').querySelector('[data-equip-slot]')?.value || eq.dataset.slot;
    send({ t: 'fit', slot, item: eq.dataset.equip });
    return;
  }
  const sn = e.target.closest('[data-station-nav]');
  if (sn) {
    stationTab(sn.dataset.stationNav);
    return;
  }
  const bc = e.target.closest('[data-browse-craft]');
  if (bc) {
    G.cfilter = bc.dataset.browseCraft;
    G.stab = 'craft';
    renderStation();
    return;
  }
  const lb = e.target.closest('[data-board]');
  if (lb) {
    G.boardKind = lb.dataset.board;
    renderBoard();
    return;
  }
  const st = e.target.closest('[data-start]');
  if (st) {
    me.lo.hull = st.dataset.start;
    me.picked = true;
    me.owned.hull = [st.dataset.start];
    saveMe();
    send({ t: 'starter', hull: st.dataset.start });
    show('menu');
    setTimeout(goHub, 150);
    return;
  }
  const g = e.target.closest('[data-go]');
  if (g) {
    if (g.dataset.go === 'board') G.boardKind = 'team';
    show(g.dataset.go);
    if (g.dataset.go === 'board') loadLadder();
    if (g.dataset.go === 'menu') goHub();
    return;
  }
  const md = e.target.closest('[data-mode]');
  if (md) {
    me.set.mode = md.dataset.mode;
    saveMe();
    renderMenu();
    return;
  }
  const tb = e.target.closest('[data-tab]');
  if (tb) {
    setTab = tb.dataset.tab;
    capture = null;
    renderSettings();
    return;
  }
  const bk = e.target.closest('[data-bk]');
  if (bk) {
    setTimeout(() => {
      capture = { a: bk.dataset.bk, dev: 'k' };
      renderSettings();
    }, 0);
    return;
  }
  const bp = e.target.closest('[data-bp]');
  if (bp) {
    capture = { a: bp.dataset.bp, dev: 'p', held: PAD.b.slice() };
    renderSettings();
    return;
  }
  const bu = e.target.closest('[data-buy]');
  if (bu) {
    audioOn();
    sfx('ui');
    const [cat, key] = bu.dataset.buy.split(':');
    send({ t: 'buy', cat, key });
    return;
  }
  const up = e.target.closest('[data-upg]');
  if (up) {
    audioOn();
    sfx('ui');
    send({ t: 'upgrade', k: up.dataset.upg });
    return;
  }
  const ht = e.target.closest('[data-htab]');
  if (ht) {
    if (G.htab !== ht.dataset.htab) {
      G.previewLivery = null;
      $('#livery-status').textContent = '';
    }
    G.htab = ht.dataset.htab;
    renderHangar();
    return;
  }
  const o = e.target.closest('[data-g]');
  if (o) {
    const k = o.dataset.g;
    const value = ['paint', 'trim', 'gearPaint', 'eng'].includes(k) ? +o.dataset.k : o.dataset.k;
    send({ t: 'lo', lo: S.cleanLo({ ...me.lo, [k]: value }) });
    return;
  }
  const filter = e.target.closest('[data-cfilter]');
  if (filter) {
    G.cfilter = filter.dataset.cfilter;
    renderStation();
    return;
  }
  const stab = e.target.closest('[data-stab]');
  if (stab) {
    G.stationNote = '';
    $('#stnote').textContent = '';
    stationTab(stab.dataset.stab);
    return;
  }
  const proj = e.target.closest('[data-project]');
  if (proj) {
    send({ t: 'project', key: me.project.selected === proj.dataset.project ? null : proj.dataset.project });
    return;
  }
  const lic = e.target.closest('[data-license]');
  if (lic) {
    send({ t: 'license', hull: lic.dataset.license });
    return;
  }
  const trial = e.target.closest('[data-trial]');
  if (trial) {
    send({ t: 'trial', hull: trial.dataset.trial });
    return;
  }
  const duel = e.target.closest('[data-duel]');
  if (duel) {
    send({ t: 'duelchallenge', id: Number(duel.dataset.duel) });
    return;
  }
  const id = e.target.closest('button')?.id || e.target.id;
  if (id === 'stationfly') {
    takeStick();
    return;
  }
  if (id === 'duelaccept' || id === 'duelcancel') {
    if (N.duel) send({ t: id, id: N.duel.id });
    return;
  }
  if (id === 'soloqueue') {
    send(N.queued && N.lobby?.mode === 'solo' ? { t: 'cancel' } : { t: 'queue', mode: 'solo' });
    return;
  }

  if (id === 'journeyaction') {
    const j = firstOuting();
    G.stab = j.tab || 'craft';
    show('station');
    return;
  }
  if (id === 'tutskip') {
    send({ t: 'leave' });
    toMenu();
    return;
  }
  if (id === 'opensettings' || id === 'opensettings2') {
    audioOn();
    openSettings();
    return;
  }
  if (id === 'setclose') {
    closeSettings();
    return;
  }
  if (id === 'next-track') {
    nextMusicTrack();
    return;
  }
  if (id === 'vrgo') {
    XR.on ? exitVR() : enterVR();
    return;
  }
  if (id === 'resetbinds') {
    me.set.binds = {};
    saveMe();
    refreshBinds();
    renderSettings();
    return;
  }
  if (id === 'applyrestart') {
    if (G.state === 'match') send({ t: 'leave' });
    if (NATIVE && needRestart) NATIVE.relaunch();
    else location.reload();
    return;
  }
  if (id === 'extra') {
    if (NATIVE) NATIVE.quit();
    else location.href = '/download/QUB3-win-x64.zip';
    return;
  }
  if (id === 'play' || id === 'again') {
    audioOn();
    if (id === 'again' && G.againMode === 'duel') {
      toMenu();
      send({ t: 'sector' });
      return;
    }
    if (id === 'again' && G.againTrial) {
      send({ t: 'trial', hull: G.againTrial });
      return;
    }
    if (id === 'again' && G.againMode === 'solo') {
      show('menu');
      send({ t: 'queue', mode: 'solo' });
      return;
    }
    if (id === 'again' && G.againPractice) {
      send({ t: 'practice', mode: G.againPractice });
      return;
    }
    if (N.queued) send({ t: 'cancel' });
    else {
      send({ t: 'queue', mode: me.set.mode });
      N.queued = true;
      N.lobby = { n: 1, in: '…' };
      if (id === 'again') {
        show('menu');
        goHub();
      }
      lobbyStatus();
    }
  }
  if (id === 'practice') {
    audioOn();
    if (N.queued) send({ t: 'cancel' });
    send({ t: 'practice', mode: me.set.mode === 'any' ? 'tdm' : me.set.mode });
  }
  if (id === 'tutorial') {
    launchTutorial();
    return;
  }
  if (id === 'pcreate') {
    send({ t: 'pcreate' });
    return;
  }
  if (id === 'pjoin') {
    const v = $('#pjoincode')
      .value.toUpperCase()
      .replace(/[^A-Z0-9]/g, '');
    if (v.length === 5) send({ t: 'pjoin', code: v });
    else notice('Party codes are 5 letters and numbers.');
    return;
  }
  if (id === 'pleave') {
    send({ t: 'pleave' });
    return;
  }
  if (id === 'pcopy') {
    const code = N.party?.code || '',
      b = $('#pcopy'),
      done = ok => {
        b.textContent = ok ? 'Copied' : 'Select and copy';
        setTimeout(() => (b.textContent = 'Copy code'), 2000);
      };
    if (navigator.clipboard?.writeText)
      navigator.clipboard.writeText(code).then(
        () => done(true),
        () => done(false),
      );
    else done(false);
    return;
  }
  if (id === 'haven') {
    audioOn();
    if (inSector()) {
      takeStick();
      return;
    }
    if (N.queued) send({ t: 'cancel' });
    send({ t: 'sector', s: 'haven' });
  }
  if (id === 'unstuck-menu' || id === 'unstuck-pause') {
    requestUnstuck();
    return;
  }
  if (id === 'tutnext') {
    nextTut();
    return;
  }
  if (id === 'tutdone') {
    finishTut();
    return;
  }
  {
    const hk = e.target.closest('[data-hk]');
    if (hk && G.hack && !G.hack.sent) {
      G.hack.clicks[+hk.dataset.hk] = (G.hack.clicks[+hk.dataset.hk] + 1) & 3;
      sfx('step');
      renderHack();
      return;
    }
  }
  if (id === 'hkgo') {
    submitHack();
    takeStick();
    return;
  }
  if (id === 'hkabort') {
    abortHack();
    takeStick();
    return;
  }
  if (id === 'resume' || id === 'resume2') takeStick();
  if (id === 'forfeit') {
    if (G.tut && TUT_STEPS[G.tut.i].done) {
      finishTut();
      return;
    }
    const fb = $('#forfeit');
    if (
      /^(Leave match|Log off|Concede)/.test(fb.dataset.label || fb.textContent) &&
      !(G.leaveArm && performance.now() - G.leaveArm < 4000)
    ) {
      G.leaveArm = performance.now();
      fb.dataset.label = fb.textContent;
      fb.textContent = 'Click again to confirm';
      fb.classList.add('armed');
      setTimeout(() => {
        if (G.leaveArm && performance.now() - G.leaveArm >= 3900) {
          G.leaveArm = 0;
          fb.classList.remove('armed');
          if (fb.dataset.label) {
            fb.textContent = fb.dataset.label;
            delete fb.dataset.label;
          }
        }
      }, 4000);
      return;
    }
    G.leaveArm = 0;
    fb.classList.remove('armed');
    if (fb.dataset.label) {
      fb.textContent = fb.dataset.label;
      delete fb.dataset.label;
    }
    send({ t: 'leave' });
    if (!['solo', 'duel'].includes(G.mode)) toMenu();
  }
});
$('#pjoincode').addEventListener('keydown', e => {
  if (e.key === 'Enter') {
    e.preventDefault();
    $('#pjoin').click();
  }
});
$('#cs').addEventListener('change', e => {
  const v = e.target.value
      .replace(/[^\w .\-]/g, '')
      .trim()
      .slice(0, 16),
    changed = v && v !== me.callsign;
  if (v) {
    me.callsign = v;
    saveMe();
    send({ t: 'name', callsign: v });
  }
  e.target.value = me.callsign;
  const sv = $('#cssaved');
  sv.textContent = changed ? '✓ Saved' : '';
  clearTimeout(G.csSavedT);
  G.csSavedT = setTimeout(() => (sv.textContent = ''), 2500);
});
$('#cs').addEventListener('keydown', e => {
  if (e.key === 'Enter') {
    e.preventDefault();
    e.target.blur();
  }
});

addEventListener('mousedown', e => {
  PAD.active = false;
  $$('.pf').forEach(x => x.classList.remove('pf'));
  if (capture && capture.dev === 'k') {
    e.preventDefault();
    setBind(capture.a, 'k', 'Mouse' + e.button);
    return;
  }
  if (
    'Mouse' + e.button === BK.freecam &&
    (G.freecam || freecamShortcutAvailable()) &&
    (e.target === cv || e.target.closest('#hud'))
  ) {
    e.preventDefault();
    toggleFreecam();
    return;
  }
  if (G.freecam) {
    if (e.target === cv) e.preventDefault();
    return;
  }
  if (G.state !== 'match') return;
  if (e.target !== cv && !e.target.closest('#hud')) return;
  if (e.target.closest('#tutp')) return;
  if (G.cd > COUNTDOWN) return;
  if (G.released) {
    if (!topOverlay()) takeStick();
    return;
  }
  if ('Mouse' + e.button === BK.gear) {
    e.preventDefault();
    toggleGear();
    return;
  }
  if ('Mouse' + e.button === BK.engine) {
    e.preventDefault();
    toggleEngine();
    return;
  }
  flightCapture();
  if (P && !P.alive) {
    G.specI++;
    if (G.deathT < 4.5) G.deathT = 4.5;
    return;
  }
  K['Mouse' + e.button] = true;
  latchSkill('Mouse' + e.button);
});
addEventListener('mouseup', e => {
  K['Mouse' + e.button] = false;
});
addEventListener('contextmenu', e => {
  if (G.state === 'match' || capture) e.preventDefault();
});
addEventListener(
  'wheel',
  e => {
    if (e.deltaY) PAD.active = false;
    if (G.state === 'match' && P && !G.released) P.thr = clamp(P.thr - Math.sign(e.deltaY) * 0.1, S.THR_MIN, 1);
  },
  { passive: true },
);
addEventListener('mousemove', e => {
  if (G.freecam) {
    if ((e.buttons || G.locked) && (e.target === cv || G.locked)) {
      PAD.active = false;
      freecamLook(e.movementX, e.movementY);
    }
    return;
  }
  if (G.state !== 'match' || G.released) return;
  if (e.movementX || e.movementY) PAD.active = false;
  PAD.steer = false;
  const Rm = cursorR();
  if (G.locked) {
    G.cur.x += e.movementX * me.set.sens;
    G.cur.y += e.movementY * me.set.sens;
  } else {
    G.cur.x = (e.clientX - W / 2) * me.set.sens;
    G.cur.y = (e.clientY - H / 2) * me.set.sens;
  }
  const m = Math.hypot(G.cur.x, G.cur.y);
  if (m > Rm) {
    G.cur.x *= Rm / m;
    G.cur.y *= Rm / m;
  }
});
document.addEventListener('pointerlockchange', () => {
  const was = G.locked;
  G.lockPending = false;
  G.locked = document.pointerLockElement === cv;
  if (G.locked && tutorialComplete()) {
    unlockPointer();
    return;
  }
  if (!G.locked) {
    G.cur.x = G.cur.y = 0;
    for (const k in K) K[k] = false;
  }
  if (was && !G.locked && !G.freecam && G.state === 'match') release();
}); // Esc (the browser eats the key) still opens the menu; zone changes keep the lock
addEventListener('keydown', e => {
  PAD.active = false;
  if (
    e.target instanceof Element &&
    e.target.matches('[data-stab]') &&
    ['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(e.key)
  ) {
    e.preventDefault();
    const tabs = [...$$('[data-stab]')],
      i = tabs.indexOf(e.target),
      next =
        e.key === 'Home'
          ? 0
          : e.key === 'End'
            ? tabs.length - 1
            : (i + (e.key === 'ArrowRight' ? 1 : -1) + tabs.length) % tabs.length;
    stationTab(tabs[next].dataset.stab);
    tabs[next].focus();
    return;
  }
  if (capture && capture.dev === 'k') {
    e.preventDefault();
    setBind(capture.a, 'k', e.code);
    return;
  }
  if (e.target.id === 'chatin') {
    if (e.code === 'Enter' || e.code === 'NumpadEnter') {
      e.preventDefault();
      chatClose(true);
    } else if (e.code === 'Escape') {
      e.preventDefault();
      chatClose(false);
    }
    return;
  }
  if ($('#suggestiondialog').open) return;
  if ($('#setov').classList.contains('on')) {
    if (e.code === 'Escape' && !e.repeat) {
      e.preventDefault();
      closeSettings();
    }
    return;
  }
  if (
    e.target.tagName === 'TEXTAREA' ||
    e.target.tagName === 'SELECT' ||
    (e.target.tagName === 'INPUT' && e.target.type === 'text')
  )
    return;
  if (e.code === BK.freecam && !e.ctrlKey && !e.altKey && !e.metaKey && (G.freecam || freecamShortcutAvailable())) {
    e.preventDefault();
    if (!e.repeat) toggleFreecam();
    return;
  }
  if (G.freecam) {
    e.preventDefault();
    if (e.code === 'Escape' || e.code === BK.menu) {
      if (!e.repeat) stopFreecam();
      return;
    }
    K[e.code] = true;
    return;
  }
  // Escape is also the browser's pointer-unlock key. Resume without capturing on
  // that same event; the next flight key/click captures normally. Ignore held repeats.
  if (e.code === 'Escape' && e.repeat) {
    e.preventDefault();
    return;
  }
  if (G.hack && (e.code === 'Escape' || e.code === 'Enter')) {
    e.preventDefault();
    if (e.code === 'Enter') {
      submitHack();
      takeStick();
    } else abortHack();
    return;
  }
  if (tutorialComplete() && !topOverlay('setov')) {
    if (e.code === 'Enter' && e.target.tagName !== 'BUTTON') {
      e.preventDefault();
      finishTut();
    }
    return;
  }
  if (e.code === 'Escape' && overlayOn()) {
    e.preventDefault();
    if (dockMarket.back()) return;
    if ($('#menu').classList.contains('on')) takeStick(false);
    else show('menu');
    return;
  }
  if (e.code === 'Escape' && $('#pause').classList.contains('on')) {
    e.preventDefault();
    takeStick(false);
    return;
  }
  if (G.released && $('#station').classList.contains('on')) return;
  if (G.state === 'match') {
    if (!e.repeat && e.code !== 'Escape' && e.code !== BK.menu && e.code !== BK.chat) flightCapture();
    const bound = Object.values(BK).includes(e.code);
    if (!e.repeat && !G.released) latchSkill(e.code);
    if (bound || e.code === 'Tab' || e.ctrlKey) e.preventDefault();
    if (e.code === 'Enter' && G.tut && TUT_STEPS[G.tut.i] && TUT_STEPS[G.tut.i].enter) {
      nextTut();
      return;
    }
    if (e.code === 'Enter' && G.tut && TUT_STEPS[G.tut.i] && TUT_STEPS[G.tut.i].done) {
      finishTut();
      return;
    }
    if (e.code === 'Enter' && G.rimWarn && !G.rimWarn.ok && !G.released) {
      G.rimWarn.ok = true;
      G.rimWarn.okAt = performance.now();
      send({ t: 'rimok' });
      return;
    }
    if (!e.repeat && !G.released && e.code === BK.gear) {
      e.preventDefault();
      toggleGear();
      return;
    }
    if (!e.repeat && !G.released && e.code === BK.engine) {
      e.preventDefault();
      toggleEngine();
      return;
    }
    if (!e.repeat && !G.released && G.sector && !G.hack) {
      if (e.code === BK.chat && chatOpen()) {
        e.preventDefault();
        return;
      }
      if (e.code === BK.invite) {
        invitePilot();
        return;
      }
      if (e.code === BK.accept && G.inv) {
        acceptInvite();
        return;
      }
    }
    if (e.code === BK.menu || e.code === 'Escape' || (e.code === 'KeyP' && !bound)) {
      if (G.cd > COUNTDOWN) return;
      release();
      return;
    }
    if (G.released) return;
  }
  K[e.code] = true;
});
addEventListener('keyup', e => {
  K[e.code] = false;
});
addEventListener('beforeunload', e => {
  if (!NATIVE && G.state === 'match' && !G.practice) {
    e.preventDefault();
    e.returnValue = '';
  }
});
addEventListener('blur', () => {
  if (G.freecam) stopFreecam();
  for (const k in K) K[k] = false;
  applyAudio();
});
addEventListener('focus', applyAudio);
document.addEventListener('visibilitychange', applyAudio);
function resize() {
  W = innerWidth;
  H = innerHeight;
  DPR = clamp(Math.min(devicePixelRatio || 1, me.set.quality === 'low' ? 1 : 2) * me.set.scale * DYN.k, 0.35, 2);
  if (R) {
    R.setPixelRatio(DPR);
    R.setSize(W, H, false);
  }
  cam.aspect = W / H;
  cam.updateProjectionMatrix();
  const hd = (HDPR = Math.min(devicePixelRatio || 1, me.set.quality === 'low' ? 1 : 2));
  hc.width = Math.round(W * hd);
  hc.height = Math.round(H * hd);
}
addEventListener('resize', resize);
resize();

// ---------- experimental VR (v23, WebXR). Off unless Settings > Graphics > "VR mode (experimental)" is ticked (or the page is opened with ?vr=1).
// The headset pose is relative to XR.rig, which follows the active flight or repair camera. The HUD canvas
// appears on a panel in front of the pilot, with an extra status line in place of the DOM boxes.
// VR controllers stand in for a gamepad: triggers fire, grips boost / flares, thumbsticks steer / throttle and strafe.
const XR = { on: false, ok: false, why: '', rig: new T.Group(), hud: null, tex: null };
scene.add(XR.rig);
if (/[?&]vr=1/.test(location.search) && !me.set.vr) {
  me.set.vr = true;
  saveMe();
}
function xrCheck() {
  if (RENDERER.requested !== 'webgl') {
    XR.ok = false;
    XR.why = 'Use default WebGL for VR during this renderer trial.';
    return;
  }
  if (!navigator.xr || !navigator.xr.isSessionSupported) {
    XR.why = 'This browser has no WebXR.';
    return;
  }
  navigator.xr
    .isSessionSupported('immersive-vr')
    .then(v => {
      XR.ok = !!v;
      XR.why = v ? '' : 'No VR headset found.';
      if ($('#setov').classList.contains('on')) renderSettings();
    })
    .catch(() => {
      XR.why = 'WebXR is blocked here.';
    });
}
xrCheck();
if (navigator.xr && navigator.xr.addEventListener) navigator.xr.addEventListener('devicechange', xrCheck);
async function enterVR() {
  if (!R || XR.on) return;
  if (!XR.ok) {
    notice(XR.why || 'No VR headset found.');
    return;
  }
  if (VIS.active) {
    notice('Turn off Enhanced graphics in Video settings before entering VR.');
    return;
  }
  let s;
  try {
    s = await navigator.xr.requestSession('immersive-vr', { optionalFeatures: ['local-floor'] });
  } catch (e) {
    notice('VR could not start: ' + (e.message || e));
    return;
  }
  R.xr.enabled = true;
  R.xr.setReferenceSpaceType('local');
  try {
    await R.xr.setSession(s);
  } catch (e) {
    R.xr.enabled = false;
    notice('VR could not start: ' + (e.message || e));
    return;
  }
  XR.on = true;
  XR.rig.add(cam);
  if (!XR.hud) {
    XR.tex = new T.CanvasTexture(hc);
    XR.hud = new T.Mesh(
      new T.PlaneGeometry(1, 1),
      new T.MeshBasicMaterial({ map: XR.tex, transparent: true, depthTest: false, depthWrite: false }),
    );
    XR.hud.renderOrder = 10;
    XR.rig.add(XR.hud);
  }
  XR.hud.visible = true;
  s.addEventListener('end', xrEnd);
  R.setAnimationLoop(frame);
  closeSettings();
  if (G.state === 'match') takeStick();
}
function xrEnd() {
  if (!XR.on) return;
  XR.on = false;
  R.setAnimationLoop(null);
  R.xr.enabled = false;
  XR.rig.remove(cam);
  if (XR.hud) XR.hud.visible = false;
  resize();
  requestAnimationFrame(frame);
}
function exitVR() {
  const s = R && R.xr.getSession();
  if (s) s.end().catch(xrEnd);
  else xrEnd();
}
// camUpdate supplies the rig pose in world space. WebXR applies the headset pose relative to it.
function xrPose() {
  XR.rig.position.copy(cam.position);
  XR.rig.quaternion.copy(cam.quaternion);
  cam.position.set(0, 0, 0);
  cam.quaternion.identity();
  const d = 3,
    h = 2 * d * Math.tan((cam.fov * Math.PI) / 360);
  XR.hud.position.set(0, 0, -d);
  XR.hud.scale.set(h * cam.aspect, h, 1);
}
function xrHud() {
  if (P && P.alive && G.state === 'match') {
    ctx.save();
    ctx.textAlign = 'center';
    ctx.font = '600 15px "Chakra Petch",sans-serif';
    ctx.fillStyle = 'rgba(233,239,241,.92)';
    ctx.fillText(
      `Hull ${Math.round((P.hp / P.st.hp) * 100)}% · Shield ${Math.round((P.sh / Math.max(1, P.st.sh)) * 100)}% · ${Math.round(P.vel.length())} m/s · throttle ${Math.round(P.thr * 100)}%${G.sector && G.cap ? ` · cargo ${S.VAULT_KEYS.reduce((n, k) => n + ((me.cargo || {})[k] || 0), 0)}/${G.cap}` : ''}`,
      W / 2,
      H * 0.68,
    );
    ctx.restore();
  }
  XR.tex.needsUpdate = true;
}
// VR controllers as a standard gamepad (used by pollPad when no real controller is connected)
const XRMAP = [
  [0, 7, 6],
  [1, 10, 3],
  [3, 9, 11],
  [4, 14, 0],
  [5, 12, 15],
]; // xr-standard button -> [right hand pad button, left hand pad button]
function xrPad() {
  if (!XR.on) return null;
  const s = R.xr.getSession();
  if (!s) return null;
  const b = Array.from({ length: 17 }, () => ({ pressed: false, value: 0 })),
    ax = [0, 0, 0, 0];
  let any = false;
  for (const src of s.inputSources) {
    const g = src.gamepad;
    if (!g || (src.handedness !== 'left' && src.handedness !== 'right')) continue;
    any = true;
    const r = src.handedness === 'right';
    for (const [xi, pr, pl] of XRMAP) {
      const x = g.buttons[xi];
      if (x && (x.pressed || x.value > 0.35)) b[r ? pr : pl] = { pressed: true, value: 1 };
    }
    const sx = g.axes[2] || 0,
      sy = g.axes[3] || 0;
    if (r) {
      ax[2] = sx;
      ax[3] = sy;
    } else {
      ax[0] = sx;
      ax[1] = sy;
    }
  }
  return any ? { id: 'VR controllers', connected: true, buttons: b, axes: ax } : null;
}
// ---------- loop: optional frame cap, controller polling, frame-time readout
let last = performance.now(),
  fpsN = 0,
  fpsT = 0,
  fpsWorst = 0;
// per-section CPU timing for the frame-rate readout (and for tuning)
const PROF = { sim: 0, fx: 0, ren: 0, hud: 0, n: 0, log: [], cpu: [], build: 0 };
function dynRes(raw) {
  if (!me.set.dynRes || G.state !== 'match') {
    if (DYN.k !== 1) {
      DYN.k = 1;
      resize();
    }
    return;
  }
  DYN.acc += raw;
  DYN.n++;
  DYN.best = Math.min(DYN.best, raw);
  DYN.t += raw;
  if (DYN.t < 1000) return;
  const avg = DYN.acc / DYN.n,
    cap = +me.set.fpsCap,
    target = Math.max(cap > 0 ? 1000 / cap : 0, DYN.best);
  let k = DYN.k;
  if (avg > target * 1.2 && k > 0.6) k = Math.max(0.6, k - 0.1);
  else if (avg < target * 1.05 && k < 1) k = Math.min(1, k + 0.05);
  if (k !== DYN.k) {
    DYN.k = k;
    resize();
  }
  DYN.acc = DYN.n = DYN.t = 0;
  DYN.best = Math.min(1e9, DYN.best * 1.02 + 0.01);
}
function frame(now) {
  if (!XR.on) requestAnimationFrame(frame);
  const cap = XR.on ? 0 : +me.set.fpsCap;
  if (cap > 0 && now - last < 1000 / cap - 0.7) return;
  const raw = now - last,
    dt = Math.min(0.05, raw / 1000) || 0.016;
  last = now;
  const a0 = performance.now();
  pollPad(dt);
  captureTick();
  syncMusic();
  if (G.state === 'match' && P && PAD.active && !G.released && (PAD.rx || PAD.ry || PAD.steer)) {
    const Rm = cursorR();
    PAD.steer = !!(PAD.rx || PAD.ry);
    G.cur.x = PAD.rx * Rm * me.set.padSens;
    G.cur.y = PAD.ry * Rm * me.set.padSens * (me.set.padInv ? -1 : 1);
    const m = Math.hypot(G.cur.x, G.cur.y);
    if (m > Rm) {
      G.cur.x *= Rm / m;
      G.cur.y *= Rm / m;
    }
  }
  if (G.state === 'match' && P) {
    updateGateOrbit();
    update(dt);
  }
  const a1 = performance.now();
  updFx(dt);
  camUpdate(dt);
  if (XR.on) xrPose();
  const a2 = performance.now();
  visualRender();
  if (XR.on) {
    cam.position.set(0, 0, 0);
    cam.quaternion.identity();
  }
  const a3 = performance.now();
  drawHUD();
  if (XR.on) xrHud();
  hudDOM(dt);
  const a4 = performance.now();
  visualMeasure(raw, a4 - a0);
  dynRes(raw);
  PROF.sim += a1 - a0;
  PROF.fx += a2 - a1;
  PROF.ren += a3 - a2;
  PROF.hud += a4 - a3;
  PROF.n++;
  if (PROF.log.length < 20000) {
    PROF.log.push(raw);
    PROF.cpu.push(a4 - a0);
  }
  if (me.set.showFps) {
    fpsN++;
    fpsT += raw;
    fpsWorst = Math.max(fpsWorst, raw);
    if (fpsT >= 500) {
      const n = PROF.n || 1,
        f = x => (x / n).toFixed(2),
        ri = R ? R.info.render : { calls: 0, triangles: 0 };
      $('#fps').textContent =
        `${Math.round((fpsN * 1000) / fpsT)} fps · ${RENDERER.active} · ${VIS.active ? 'Enhanced' : 'Standard'}${DYN.k < 1 ? ` · res ${Math.round(DYN.k * 100)}%` : ''} · ${(fpsT / fpsN).toFixed(1)} ms avg · ${fpsWorst.toFixed(1)} ms worst\nCPU ms  sim ${f(PROF.sim)} · fx ${f(PROF.fx)} · render ${f(PROF.ren)} · hud ${f(PROF.hud)} · ${ri.drawCalls ?? ri.calls} draws · ${Math.round(ri.triangles / 1000)}k tris`;
      fpsN = 0;
      fpsT = 0;
      fpsWorst = 0;
      PROF.sim = PROF.fx = PROF.ren = PROF.hud = 0;
      PROF.n = 0;
    }
  }
}
visualInit();
show(R ? null : 'menu');
await prewarm();
requestAnimationFrame(frame);
preloadSectors(connect);
setInterval(() => {
  if (G.state === 'menu' || $('#board').classList.contains('on')) loadLadder();
}, 15000);
