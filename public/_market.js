// Hub inventory, escrow orders and collectible finishes.
const postName = k => S.NAMES2[k] || S.CRAFT[k]?.name || k;
const postCatalog = [...S.VAULT_KEYS].sort((a, b) => postName(a).localeCompare(postName(b)));
function itemCaption(key) {
  const finish = S.FINISHES[key];
  if (!finish && key !== 'hunterGlow') return postName(key);
  const [mk, rarity, color] = S.PAINT_TIERS[finish?.tier ?? 3];
  const swatch = finish ? PAINTS[finish.index][1] : '#ffa347';
  return `<span tabindex="0" class="itemtip" style="--rarity:${color};--swatch:${swatch}"><i></i><strong>${postName(key)}</strong> <small>${mk} · ${rarity}</small><span role="tooltip">${mk} · ${rarity} · ${finish ? finish.finishName + ' · Hull, trim and landing gear' : 'Engine glow'}</span></span>`;
}
function postOptions(selector, keys, all = '') {
  const el = $(selector),
    value = el.value;
  const options =
    (all ? '<option value="">' + all + '</option>' : '') +
    keys.map(k => `<option value="${k}">${postName(k)}</option>`).join('');
  if (el.dataset.options === options) return;
  el.innerHTML = options;
  el.dataset.options = options;
  if ([...el.options].some(o => o.value === value)) el.value = value;
}
function workshopAction(t, fields) {
  if (dockedAtHub() || (fields.action === 'plot' && inSector() && P?.alive))
    send({ t, seq: (me.tradeSeq || 0) + 1, ...fields });
}
$('#plot-wreck').onclick = () => workshopAction('workshopItem', { action: 'plot', item: 'wreckLead' });
function setPostEditor(open) {
  $('#post-editor').hidden = !open;
  $('#post-toggle').setAttribute('aria-expanded', String(open));
}
function saveOrderGoal(order) {
  const next = order ? { id: order.id, item: order.item, left: order.left, until: order.until } : null;
  G.pinnedOrder = next;
  store.set('qub3_order_goal_' + N.pid, next);
  renderOrderGoal();
}
function orderGoalText(vault) {
  const goal = G.pinnedOrder;
  if (!goal.left || Date.now() >= goal.until) return postName(goal.item) + ' · order closed';
  const n = (vault ? me.vault : me.cargo)?.[goal.item] || 0;
  return `${postName(goal.item)} ${vault ? 'in vault' : 'aboard'} · ${n}/${goal.left}`;
}
function renderOrderGoal() {
  const goal = G.pinnedOrder;
  $('#order-goal').hidden = !goal;
  if (!goal) return;
  const docked = dockedAtHub();
  $('#order-goal-state').textContent = orderGoalText(docked);
  const review = $('#review-goal');
  review.disabled = !docked;
  review.textContent = docked ? 'Review order at Exchange' : 'Dock at Hub to review order';
}
$('#clear-goal').onclick = () => saveOrderGoal(null);
$('#review-goal').onclick = () => {
  if (!G.pinnedOrder || !dockedAtHub()) return;
  G.stab = 'post';
  show('station');
  setExchangeView('pinned');
  G.postBook = null;
  $('#book-rows').textContent = 'Checking availability…';
  requestPostBook();
};
let exchangeView = 'browse';
function setExchangeView(view) {
  exchangeView = view;
  $('#post-toggle').hidden = view === 'pinned';
  $('.exchange-search').hidden = view === 'pinned';
  for (const button of $$('[data-market-view]'))
    button.setAttribute('aria-pressed', String(button.dataset.marketView === view));
  setPostEditor(false);
  $('#book-side').value = { browse: 'sell', sell: 'buy', mine: '', pinned: 'buy' }[view];
  $('#book-title').textContent = {
    browse: 'Items for sale',
    sell: 'Buy orders',
    mine: 'My open orders',
    pinned: 'Pinned buy order',
  }[view];
  $('#post-toggle').textContent = {
    browse: 'Place buy order',
    sell: 'List from vault',
    mine: 'Place an order',
    pinned: '',
  }[view];
}
function openExchangeOrder(side, item, price) {
  $('#post-side').value = side;
  renderPostInventory();
  if (item) $('#post-item').value = item;
  if (price) $('#post-price').value = price;
  $('#post-n').value = 1;
  postTotal();
  setPostEditor(true);
  $('#post-n').focus();
}
$('#post-toggle').onclick = () => {
  if (!$('#post-editor').hidden) return setPostEditor(false);
  openExchangeOrder(exchangeView === 'browse' ? 'buy' : 'sell');
};
for (const button of $$('[data-market-view]'))
  button.onclick = () => {
    setExchangeView(button.dataset.marketView);
    requestPostBook();
  };
function resetPostListings() {
  clearTimeout(bookSearchTimer);
  setExchangeView('browse');
  $('#book-category').value = '';
  $('#book-search').value = '';
  $('#book-item').value = '';
  $('#book-sort').value = 'best';
  $('#book-filters').open = false;
  G.postBook = null;
  $('#book-rows').textContent = 'Loading listings…';
  $('#book-page').textContent = '';
  $('#book-prev').disabled = $('#book-next').disabled = true;
  $('#station .stationpanel').scrollTop = 0;
}
function requestPostBook(page = 0) {
  if (!dockedAtHub()) return;
  $('#book-tax').hidden = $('#book-side').value === 'sell';
  G.postRead = Date.now();
  send({
    t: 'postBook',
    orderId: exchangeView === 'pinned' ? G.pinnedOrder?.id : undefined,
    side: $('#book-side').value,
    item: $('#book-item').value,
    search: $('#book-search').value,
    sort: $('#book-sort').value,
    mine: exchangeView === 'mine',
    category: $('#book-category').value,
    page,
  });
}
function postTotal() {
  const item = $('#post-item').value,
    n = $('#post-n').valueAsNumber,
    price = $('#post-price').valueAsNumber;
  const sell = $('#post-side').value === 'sell';
  const valid =
    Number.isInteger(n) && n >= 1 && n <= 10000 && Number.isInteger(price) && price >= 1 && price <= 1000000;
  const total = valid ? n * price : 0;
  const tax = S.marketTax(total);
  const debit = tax + (sell ? 0 : total);
  $('#post-total').textContent = valid
    ? `${sell ? n.toLocaleString() + ' units' : total.toLocaleString() + ' cr'} reserved · ${tax.toLocaleString()} cr listing tax · Pay ${debit.toLocaleString()} cr now · ${(me.credits || 0).toLocaleString()} cr available · ${(me.vault?.[item] || 0).toLocaleString()} in vault`
    : 'Enter a valid quantity and unit price.';
  $('#post-submit').disabled =
    !dockedAtHub() || !item || !valid || (sell && n > (me.vault?.[item] || 0)) || debit > me.credits;
}
function baitControls() {
  const type = $('#bait-item').value,
    loaded = me.bait?.n || 0,
    n = $('#bait-n').valueAsNumber,
    available = me.vault?.[type] || 0;
  const rig = S.CRAFT[me.fit?.tool]?.fam === 'rig';
  $('#bait-state').textContent = rig
    ? (loaded ? postName(me.bait.item) : 'Unbaited rig') + ' · ' + loaded + ' / ' + S.BAIT_CAP + ' pieces'
    : 'Equip a fishing rig in the tool slot.';
  $('#bait-effect').textContent = type
    ? S.BAITS[type].effect + ' ' + available + ' in vault. One piece per landed catch.'
    : 'Craft bait in the Workshop or buy it at the Exchange.';
  $('#bait-load').disabled =
    !dockedAtHub() ||
    !rig ||
    !Number.isInteger(n) ||
    n < 1 ||
    n > available ||
    loaded + n > S.BAIT_CAP ||
    (loaded > 0 && me.bait.item !== type);
  $('#bait-unload').disabled = !dockedAtHub() || !loaded;
}
function renderPostInventory() {
  const v = me.vault || {};
  postOptions('#post-item', $('#post-side').value === 'sell' ? postCatalog.filter(k => v[k] > 0) : postCatalog);
  postOptions('#book-item', postCatalog, 'All items');
  postOptions(
    '#bait-item',
    Object.keys(S.BAITS).filter(k => v[k]),
  );
  postTotal();
  baitControls();
  const actions = postCatalog.filter(
    k => v[k] && (S.PAINT_CASES[k] || S.FINISHES[k] || k === 'hunterGlow' || k === 'wreckLead'),
  );
  const inactive = dockedAtHub() ? '' : ' disabled';
  $('#finish-inventory').innerHTML =
    actions
      .map(k => {
        const sealed = S.PAINT_CASES[k],
          collected = me.finishes?.includes(k),
          lead = k === 'wreckLead';
        const action = sealed ? 'identify' : lead ? 'plot' : 'unlock';
        const label = sealed
          ? 'Identify'
          : lead
            ? me.wreckTrip
              ? 'Route plotted'
              : 'Plot Drift wreck'
            : collected
              ? 'Already collected'
              : 'Unlock';
        return `<div class="postrow">${itemCaption(k)} <small>×${v[k]}${sealed ? ' · possible Mk I–V' : ''}</small>${S.FINISHES[k] ? `<button class="btn" data-preview-finish="${k}">Preview</button>` : ''}<button class="btn" data-use-item="${k}" data-use-action="${action}"${collected || (lead && me.wreckTrip) ? ' disabled' : inactive}>${label}</button><button class="textbtn" data-list-item="${k}"${inactive}>List for sale</button></div>`;
      })
      .join('') ||
    '<p class="note">Unload an unidentified paint canister or rare salvage at the Hub to use it here.</p>';
  const available = postCatalog.filter(k => S.FINISHES[k] && (v[k] || me.finishes?.includes(k)));
  postOptions('#preview-paint', available);
  if (G.previewFinish) {
    if (!available.includes(G.previewFinish)) G.previewFinish = available[0];
    if (G.previewFinish) drawFinish();
    else $('#finish-preview').hidden = true;
  }
}
function fillQuote(order, n) {
  const gross = n * order.price;
  if (order.side === 'sell') return 'Buy now · ' + gross.toLocaleString() + ' cr';
  const tax = S.marketTax(gross, order.filledGross);
  return 'Sell now · receive ' + (gross - tax).toLocaleString() + ' cr (' + tax.toLocaleString() + ' cr tax)';
}
function renderPostRows() {
  const book = G.postBook;
  if (!book) return;
  const el = $('#book-rows');
  const entryValues = new Map([...el.querySelectorAll('input')].map(e => [e.dataset.fillQty, e.value]));
  el.innerHTML =
    book.rows
      .map(o => {
        const n = Math.max(1, Math.min(o.left, Math.floor(Number(entryValues.get(o.id))) || 1));
        const expiry = new Date(o.until).toLocaleString(undefined, {
          month: 'short',
          day: 'numeric',
          hour: 'numeric',
          minute: '2-digit',
        });
        const category = S.marketCategory(o.item);
        const art =
          stationArt(S.CRAFT[o.item], o.item) ||
          stationGlyph(S.CRAFT[o.item]?.slot || (category === 'Materials' ? 'part' : 'util'));
        const offerSide = o.side === 'sell' ? 'buy' : 'sell';
        const canOffer = offerSide === 'buy' || me.vault?.[o.item] > 0;
        const actions = o.mine
          ? `<button class="btn" data-cancel="${o.id}">Cancel order</button>`
          : `<input type="number" aria-label="Trade quantity for ${postName(o.item)}" min="1" max="${o.left}" value="${n}" data-fill-qty="${o.id}">
             <button class="btn pri" data-fill="${o.id}">${fillQuote(o, n)}</button>
             ${canOffer ? `<button class="textbtn ex-offer" data-offer="${o.id}">${offerSide === 'buy' ? 'Bid your price' : 'List your price'}</button>` : ''}`;
        return `<div class="postrow" data-order="${o.id}">
          <div class="ex-asset"><span class="ex-icon" aria-hidden="true">${art}</span><div>${itemCaption(o.item)}<small>${category} · Expires ${expiry}</small></div></div>
          <div class="ex-price"><b>${o.price.toLocaleString()} cr each</b><small>${o.left.toLocaleString()} ${o.side === 'sell' ? 'available' : 'wanted'}</small></div>
          <div class="ex-actions">${actions}${o.side === 'buy' && !o.mine ? `<button class="textbtn" data-pin="${o.id}" aria-pressed="${G.pinnedOrder?.id === o.id}">${G.pinnedOrder?.id === o.id ? 'Unpin flight goal' : 'Pin flight goal'}</button>` : ''}</div></div>`;
      })
      .join('') ||
    (book.orderId ? '<p class="note">This buy order has closed.</p>' : '<p class="note">No open orders match.</p>');
  $('#book-page').textContent = book.page + 1 + ' / ' + book.pages;
  $('#book-prev').disabled = !book.page;
  $('#book-next').disabled = book.page + 1 >= book.pages;
}
let finishPreviewTarget;
let lastFinishPreview = '';
function renderLitFinish(sg, canvas, enhanced) {
  const studio = new T.Scene();
  studio.background = new T.Color('#172632');
  studio.add(new T.Mesh(visualFinish(sg), shipFinishMaterials(sg, enhanced)), new T.Mesh(sg.glow, MAT_GLOW));
  studio.add(new T.HemisphereLight(0xf1f7ff, 0x647486, 1.4));
  const key = new T.DirectionalLight(0xffeee0, 1.65);
  key.position.set(-0.55, 1, -0.8);
  studio.add(key);
  if (enhanced) {
    studio.environment = visualEnvironment('hub');
    studio.environmentIntensity = 0.65;
  }
  const { width, height } = canvas;
  const camera = new T.OrthographicCamera(-1, 1, 1, -1, 0.1, 500);
  const sphere = sg.body.boundingSphere,
    center = sphere.center;
  camera.position
    .set(0.95, 0.75, -1.5)
    .normalize()
    .multiplyScalar(sphere.radius * 3)
    .add(center);
  camera.lookAt(center);
  camera.updateMatrixWorld();
  // Fit the projected hull, including long wings or a narrow nose.
  const bounds = new T.Box3().setFromBufferAttribute(sg.body.attributes.position);
  bounds.applyMatrix4(camera.matrixWorldInverse);
  const hw = Math.max((bounds.max.x - bounds.min.x) / 2, ((bounds.max.y - bounds.min.y) * width) / (2 * height)) * 1.04;
  const hh = (hw * height) / width,
    x = (bounds.max.x + bounds.min.x) / 2,
    y = (bounds.max.y + bounds.min.y) / 2;
  Object.assign(camera, { left: x - hw, right: x + hw, top: y + hh, bottom: y - hh });
  camera.updateProjectionMatrix();
  finishPreviewTarget ||= new T.WebGLRenderTarget(width, height, { samples: 4, colorSpace: R.outputColorSpace });
  const prev = R.getRenderTarget(),
    pixels = new Uint8Array(width * height * 4);
  try {
    R.setRenderTarget(finishPreviewTarget);
    R.render(studio, camera);
    R.setRenderTarget(prev);
    R.readRenderTargetPixels(finishPreviewTarget, 0, 0, width, height, pixels);
  } finally {
    R.setRenderTarget(prev);
  }
  const context = canvas.getContext('2d'),
    frame = context.createImageData(width, height);
  const stride = width * 4;
  for (let row = 0; row < height; row++)
    frame.data.set(pixels.subarray(row * stride, (row + 1) * stride), (height - 1 - row) * stride);
  context.putImageData(frame, 0, 0);
}
function drawFinish() {
  const key = G.previewFinish,
    info = S.FINISHES[key];
  if (!info) return;
  const slot = $('#preview-slot').value;
  const lo = { ...me.lo, skin: '', [slot]: info.index };
  const sg = shipGeo(lo, 0x79c6cf, 0);
  const canvas = $('#finish-preview canvas');
  $('#preview-paint').value = key;
  $('#finish-preview').hidden = false;
  $('#preview-name').textContent = info.name + ' · ' + info.finishName + ' · ' + S.HULLS[lo.hull].name;
  const enhanced = VIS.active && VIS.features.materials;
  const cacheKey = JSON.stringify([lo, enhanced]);
  if (cacheKey === lastFinishPreview) return;
  if (R && !R.isWebGPURenderer) renderLitFinish(sg, canvas, enhanced);
  else drawVoxelSwatch(sg.all, canvas);
  lastFinishPreview = cacheKey;
}
function drawVoxelSwatch(vox, canvas) {
  const context = canvas.getContext('2d');
  const points = vox
    .map(([x, y, z, r, g, b]) => ({
      x: x - z * 0.58,
      y: -y + (x * 0.25 + z * 0.43),
      depth: y + z + x * 0.58,
      c: new T.Color(r, g, b).getStyle(),
    }))
    .sort((a, b) => a.depth - b.depth);
  const xs = points.map(p => p.x),
    ys = points.map(p => p.y);
  const x0 = Math.min(...xs),
    y0 = Math.min(...ys),
    width = Math.max(...xs) - x0 + 2,
    height = Math.max(...ys) - y0 + 2;
  const scale = Math.min(250 / width, 132 / height);
  context.clearRect(0, 0, 280, 160);
  for (const point of points) {
    context.fillStyle = point.c;
    context.fillRect(
      (280 - width * scale) / 2 + (point.x - x0) * scale,
      (160 - height * scale) / 2 + (point.y - y0) * scale,
      scale * 1.28,
      scale * 1.2,
    );
  }
}
$('#post-form').addEventListener('submit', e => {
  e.preventDefault();
  if ($('#post-submit').disabled) return;
  workshopAction('postOrder', {
    action: 'post',
    side: $('#post-side').value,
    item: $('#post-item').value,
    n: $('#post-n').valueAsNumber,
    price: $('#post-price').valueAsNumber,
  });
});
$('#stpane-post').addEventListener('input', e => {
  if (e.target.dataset.fillQty) {
    const order = G.postBook?.rows.find(o => o.id === e.target.dataset.fillQty);
    if (!order) return;
    const n = e.target.valueAsNumber,
      button = e.target.parentElement.querySelector('[data-fill]');
    button.disabled = !Number.isInteger(n) || n < 1 || n > order.left;
    button.textContent = button.disabled ? 'Enter a valid quantity' : fillQuote(order, n);
  } else postTotal();
});
$('#post-side').onchange = renderPostInventory;
for (const key of ['item', 'category', 'sort']) $('#book-' + key).onchange = () => requestPostBook();
$('#book-side').onchange = () => {
  const side = $('#book-side').value;
  if (exchangeView !== 'mine') {
    setExchangeView(side === 'buy' ? 'sell' : 'browse');
    $('#book-side').value = side;
    if (!side) $('#book-title').textContent = 'All open orders';
  }
  requestPostBook();
};
let bookSearchTimer;
$('#book-search').oninput = () => {
  clearTimeout(bookSearchTimer);
  bookSearchTimer = setTimeout(() => requestPostBook(), 160);
};
$('#book-refresh').onclick = () => requestPostBook(G.postBook?.page || 0);
$('#book-prev').onclick = () => requestPostBook(G.postBook.page - 1);
$('#book-next').onclick = () => requestPostBook(G.postBook.page + 1);
$('#bait-item').onchange = baitControls;
$('#bait-n').oninput = baitControls;
$('#bait-load').onclick = () =>
  workshopAction('workshopItem', { action: 'loadBait', item: $('#bait-item').value, n: $('#bait-n').valueAsNumber });
$('#bait-unload').onclick = () => workshopAction('workshopItem', { action: 'unloadBait' });
$('#preview-slot').onchange = drawFinish;
$('#preview-paint').onchange = e => {
  G.previewFinish = e.target.value;
  drawFinish();
};
$('#station').addEventListener('click', e => {
  const d = e.target.closest('button')?.dataset;
  if (!d) return;
  if (d.useItem) workshopAction('workshopItem', { action: d.useAction, item: d.useItem });
  if (d.previewFinish) {
    G.previewFinish = d.previewFinish;
    drawFinish();
    $('#finish-preview').scrollIntoView({ block: 'nearest' });
  }
  if (d.listItem) {
    stationTab('post');
    openExchangeOrder('sell', d.listItem);
  }
  if (d.pin) {
    const order = G.postBook?.rows.find(o => o.id === d.pin && o.side === 'buy' && !o.mine);
    if (!order || !dockedAtHub()) return;
    const unpin = G.pinnedOrder?.id === order.id;
    saveOrderGoal(unpin ? null : order);
    if (unpin && exchangeView === 'pinned') {
      setExchangeView('sell');
      requestPostBook();
    } else renderPostRows();
  }
  if (d.offer) {
    const order = G.postBook?.rows.find(o => o.id === d.offer);
    if (order) openExchangeOrder(order.side === 'sell' ? 'buy' : 'sell', order.item, order.price);
  }
  if (d.cancel) workshopAction('postOrder', { action: 'cancel', id: d.cancel });
  if (d.fill) {
    const order = G.postBook?.rows.find(o => o.id === d.fill);
    if (!order) return;
    const n = e.target.closest('.postrow').querySelector('input').valueAsNumber;
    const gross = n * order.price;
    workshopAction('postOrder', {
      action: 'fill',
      id: d.fill,
      n,
      minProceeds: order.side === 'buy' ? gross - S.marketTax(gross, order.filledGross) : undefined,
    });
  }
});

// Instant trades never post to the Exchange. Prices, limits and receipts come only
// from Dockbot; the normal cg profile message remains the sole inventory update.
const dockMarket = (() => {
  const panel = $('#stpane-sell'),
    board = $('#dock-board'),
    review = $('#dock-review'),
    receipt = $('#dock-trade-receipt'),
    status = $('#dock-status'),
    refresh = $('#dock-refresh'),
    quantity = $('#dock-n'),
    action = $('#dock-action'),
    bulk = $('[data-sell="all"]'),
    confirm = $('#dock-confirm');
  const num = n => n.toLocaleString(),
    cr = n => num(n) + ' cr',
    pair = (label, value) => `<div class="dock-pair"><span>${esc(label)}</span><b>${esc(value)}</b></div>`;
  $('#dock-fish-rate').textContent = `Fish pay ${Math.round(S.FISH_SELL * 100)}% of reference value.`;
  let session, unsettled, quoteInFlight;
  const live = () =>
    session &&
    session.ws === N.ws &&
    N.ws?.readyState === 1 &&
    session.pid === N.pid &&
    dockedAtHub() &&
    $('#station.on') &&
    G.stab === 'sell';
  const focus = el => {
    $$('.pf').forEach(e => e.classList.remove('pf'));
    el.focus({ preventScroll: true });
    el.scrollIntoView({ block: 'nearest' });
  };
  function leave() {
    if (!session) return;
    if (quoteInFlight === session && (session.ws !== N.ws || N.ws?.readyState !== 1)) quoteInFlight = null;
    clearInterval(session.timer);
    clearTimeout(session.cooldown);
    session = null;
    board.hidden = review.hidden = receipt.hidden = true;
    $('#dock-rows').replaceChildren();
    $('#dock-species').replaceChildren();
    status.textContent = '';
  }
  function clearTerms(message) {
    session.offer = session.review = session.pending = null;
    board.hidden = review.hidden = true;
    refresh.disabled = false;
    $('#dock-clock').textContent = '';
    status.textContent = message;
  }
  function fail(message) {
    if (quoteInFlight === session) quoteInFlight = null;
    const restore = panel.contains(document.activeElement);
    clearTerms(message);
    if (restore) focus(refresh);
  }
  function request() {
    if (!live() || session.pending || session.review) return;
    clearTerms('Checking prices and vault…');
    if (document.activeElement === refresh) focus(status);
    session.pending = 'quote';
    session.sent = Date.now();
    refresh.disabled = true;
    // Browser quotes have no correlation field. If we just left and reopened
    // this tab on the same socket, drain its ordered reply before asking again.
    if (
      quoteInFlight &&
      quoteInFlight !== session &&
      quoteInFlight.ws === N.ws &&
      Date.now() - quoteInFlight.sent < 10000
    )
      return;
    quoteInFlight = session;
    send({ t: 'dockQuote' });
  }
  function sync() {
    if (session && live()) return tick();
    leave();
    session = { ws: N.ws, pid: N.pid, kind: 'all', timer: setInterval(tick, 250) };
    $('#station .stationpanel').scrollTop = 0;
    request();
  }
  // Spend only against the exact profile quoted by the server. Start the TTL at
  // request time (conservative even with latency); never auto-accept replacement terms.
  function tick() {
    if (!live()) return leave();
    const { pending, sent, offer } = session;
    if (pending && Date.now() - sent > 10000) {
      fail(
        pending === 'trade'
          ? 'No receipt yet. Refresh to check your last trade before trying again.'
          : 'Dockbot did not reply. Refresh prices to reconnect.',
      );
    }
    if (!offer) return false;
    const left = sent + offer.ttlMs - Date.now();
    if (!(left > 0)) return fail('Quote expired. Refresh prices and check the new terms.');
    if (
      offer.seq !== (me.tradeSeq || 0) ||
      offer.credits !== me.credits ||
      offer.fishCount !== S.FISH_KEYS.reduce((n, k) => n + (me.vault?.[k] || 0), 0) ||
      offer.rows.some(r => r.stock !== (me.vault?.[r.item] || 0))
    )
      return fail('Your vault or balance changed. Refresh prices to trade.');
    const time = `Quote · ${Math.ceil(left / 1000)}s`;
    if ($('#dock-clock').textContent !== time) $('#dock-clock').textContent = time;
    return true;
  }
  function showReceipt(r, current) {
    receipt.hidden = false;
    const buy = r.side === 'buy';
    receipt.querySelector('span').textContent =
      `${current ? 'Trade complete' : 'Last Dockbot trade'} · ${buy ? 'Bought' : 'Sold'} ${num(r.n)} ${r.item === 'all' ? 'fish' : '× ' + r.name + ' at ' + cr(r.unit)} · ${buy ? '−' : '+'}${cr(r.total)} · ${cr(r.credits)} left · ${num(r.stock)} in vault`;
  }
  function reply(m) {
    if (m.op === 'quote') {
      const owner = quoteInFlight;
      quoteInFlight = null;
      if (owner !== session) {
        if (live() && session.pending === 'quote') {
          session.pending = null;
          request();
        }
        return;
      }
    }
    if (!live() || !session.pending || session.pending !== m.op) return;
    session.pending = null;
    if (!m.ok) {
      if (m.op === 'trade') unsettled = null;
      return fail(m.msg || 'Dockbot refused the request. Refresh prices.');
    }
    if (m.op === 'trade') {
      if (m.receipt?.id !== unsettled?.id || !m.receipt)
        return fail('Receipt missing. Refresh to check your last trade.');
      unsettled = null;
      session.completed = m.receipt.id;
      showReceipt(m.receipt, true);
      request();
      return;
    }
    const q = m.offer;
    if (!q?.id || !Array.isArray(q.rows) || !Number.isSafeInteger(q.seq) || !Number.isSafeInteger(q.credits))
      return fail('No valid quote. Refresh prices.');
    session.offer = q;
    if (!tick()) return;
    const restore = document.activeElement === status;
    status.textContent = '';
    if (unsettled?.pid === session.pid) {
      if (m.last?.id === unsettled.id) session.completed = unsettled.id;
      else status.textContent = 'No matching receipt. Check your vault and balance before trading again.';
      unsettled = null;
    }
    if (m.last) showReceipt(m.last, m.last.id === session.completed);
    refresh.disabled = false;
    board.hidden = false;
    session.side ||= q.fishCount ? 'sell' : 'buy';
    render();
    if (restore) focus(receipt.hidden ? refresh : receipt.querySelector('button'));
  }
  const buying = () => session.side === 'buy';
  const unit = row => (buying() ? row.ask : row.bid);
  const limit = row => (buying() ? row.maxBuy : row.maxSell);
  function render() {
    const { offer, side, kind } = session;
    const rows = offer.rows
      .filter(r => (buying() ? r.ask > 0 : r.bid > 0 && r.stock > 0) && (kind === 'all' || r.kind === kind))
      .sort((a, b) => Number(b.kind === 'fish') - Number(a.kind === 'fish'));
    for (const b of $$('[data-dock-side]')) b.setAttribute('aria-pressed', String(b.dataset.dockSide === side));
    for (const b of $$('[data-dock-kind]')) {
      b.hidden = buying() && b.dataset.dockKind === 'fish';
      b.setAttribute('aria-pressed', String(b.dataset.dockKind === kind));
    }
    $('#dock-catch').hidden = buying() || !['all', 'fish'].includes(kind);
    bulk.hidden = !offer.fishCount;
    bulk.disabled = !offer.canSellAll || !!session.cooldown;
    bulk.textContent = offer.canSellAll
      ? `Sell all fish · ${num(offer.fishCount)} for ${cr(offer.fishTotal)} →`
      : 'Over bulk limit · sell smaller batches';
    $('#dock-price-label').textContent = buying() ? 'You pay' : 'You get';
    $('#dock-rows').innerHTML =
      rows
        .map(r => {
          const icon = r.kind === 'fish' ? fishSprite(r.item, 30) : stationGlyph(r.kind === 'ore' ? 'util' : 'part');
          return `<button class="dock-line" data-dock-item="${esc(r.item)}"><span>${icon}${esc(r.name)}</span><span>${num(r.stock)}</span><b>${cr(unit(r))}</b></button>`;
        })
        .join('') ||
      (kind === 'fish'
        ? 'No fish in your vault. Fit a Fishing Rig, tow your hook through gas clouds, then dock to unload.'
        : buying()
          ? 'No matching supplies.'
          : 'Nothing here to sell. Dock with a catch, ore or salvage to fill your vault.');
    select(session.item ? rows.find(r => r.item === session.item) : rows[0]);
    if (!session.row && rows.length) status.textContent = 'That item is no longer available. Select another to trade.';
  }
  function select(row) {
    session.row = row;
    $('#dock-ticket').hidden = !row;
    for (const b of $$('[data-dock-item]')) b.setAttribute('aria-pressed', String(b.dataset.dockItem === row?.item));
    if (!row) return;
    session.item = row.item;
    $('#dock-item').textContent = row.name;
    $('#dock-unit').textContent = cr(unit(row)) + ' each';
    $('#dock-use').textContent = row.use;
    $('#dock-reason').textContent =
      buying() || row.kind === 'fish'
        ? row.reason
        : `Dockbot charges ${cr(row.ask)} to buy one back. Pilots may pay more on the Exchange.`;
    $('#dock-reason').classList.toggle('scarce', buying() && ['thin', 'empty'].includes(row.supply));
    $('#dock-limit').textContent = `${num(row.stock)} in vault · Max ${num(limit(row))}`;
    quantity.max = limit(row);
    quantity.value = 1;
    quantity.disabled = !limit(row);
    preview();
  }
  function terms(all = false) {
    const { row, offer, side } = session;
    if (all && (buying() || !offer.canSellAll)) return;
    if (!all && (!row || !/^\d+$/.test(quantity.value))) return;
    const n = all ? offer.fishCount : quantity.valueAsNumber;
    if (!Number.isSafeInteger(n) || n < 1 || (!all && n > limit(row))) return;
    const total = all ? offer.fishTotal : n * unit(row);
    const after = offer.credits + (buying() ? -total : total);
    if (!Number.isSafeInteger(total) || total <= 0 || !Number.isSafeInteger(after) || after < 0) return;
    const summary =
      pair('Vault', `${num(all ? offer.fishCount : row.stock)} → ${num(all ? 0 : row.stock + (buying() ? n : -n))}`) +
      pair(buying() ? 'You pay' : 'You get', cr(total)) +
      pair('Balance', `${cr(offer.credits)} → ${cr(after)}`);
    const check = all || (!buying() && n > 1) || (buying() && (total >= 100 || total >= offer.credits / 4));
    const order = { t: 'dockTrade', quote: offer.id, side, item: all ? 'all' : row.item, n, seq: offer.seq + 1 };
    return { order, summary, check, total };
  }
  function preview() {
    const row = session.row,
      max = limit(row),
      trade = terms();
    $('#dock-less').disabled = !max || quantity.valueAsNumber <= 1;
    $('#dock-more').disabled = !max || quantity.valueAsNumber >= max;
    $('#dock-max').disabled = !max;
    quantity.setAttribute('aria-invalid', String(!!max && !trade));
    $('#dock-totals').innerHTML =
      trade?.summary ||
      (max
        ? `Enter a whole quantity from 1 to ${num(max)}.`
        : buying() && row.ask > session.offer.credits
          ? `Need ${cr(row.ask - session.offer.credits)} more for one.`
          : 'Unavailable at this balance or vault limit.');
    action.disabled = !trade || !!session.cooldown;
    session.preview = trade?.order;
    action.textContent = trade
      ? `${trade.check ? 'Review · ' : ''}${buying() ? 'Buy' : 'Sell'} ${num(trade.order.n)} · ${cr(trade.total)}`
      : 'Unavailable';
  }
  function begin(all) {
    if (!tick() || session.review || session.cooldown) return;
    const trade = terms(all);
    if (!all && (!trade || session.preview?.n !== trade.order.n)) return preview();
    if (!trade) return;
    if (!trade.check) return submit(trade.order);
    session.review = trade;
    const { row, offer } = session;
    $('#dock-review-title').textContent = buying() ? 'Buy from Dockbot?' : 'Sell to Dockbot?';
    $('#dock-summary').innerHTML =
      pair(
        all ? 'All fish only' : row.name,
        all ? `${num(offer.fishCount)} fish` : `${num(trade.order.n)} × ${cr(unit(row))}`,
      ) +
      trade.summary +
      (buying() ? `<span>${esc(row.reason)}</span>` : '');
    $('#dock-species').scrollTop = 0;
    $('#dock-species').innerHTML = all
      ? offer.rows
          .filter(r => r.kind === 'fish' && r.stock && r.bid)
          .map(r => pair(r.name, `${num(r.stock)} × ${cr(r.bid)}`))
          .join('')
      : '';
    confirm.textContent = `Confirm ${buying() ? 'purchase' : 'sale'} · ${cr(trade.total)}`;
    board.hidden = refresh.disabled = true;
    review.hidden = false;
    focus($('#dock-cancel'));
    // A second pointer event from a double click cannot confirm the new surface.
    confirm.disabled = true;
    setTimeout(() => {
      if (session?.review === trade) confirm.disabled = false;
    }, 400);
  }
  function back() {
    if (!session?.review || !live()) return false;
    const all = session.review.order.item === 'all';
    session.review = null;
    review.hidden = true;
    board.hidden = refresh.disabled = false;
    focus(all ? bulk : action);
    return true;
  }
  function submit(order) {
    if (!tick() || session.pending) return;
    clearTerms('Settling with Dockbot…');
    receipt.hidden = true;
    session.completed = null;
    // Avoid a fast round trip turning a double click into a second order.
    const owner = session;
    session.cooldown = setTimeout(() => {
      if (owner !== session) return;
      session.cooldown = null;
      if (session.offer) {
        bulk.disabled = !session.offer.canSellAll;
        if (session.row) preview();
      }
    }, 500);
    session.sent = Date.now();
    session.pending = 'trade';
    unsettled = { id: order.quote, pid: session.pid };
    refresh.disabled = true;
    focus(status);
    send(order);
  }
  refresh.onclick = request;
  $('#dock-cancel').onclick = back;
  confirm.onclick = () => {
    if (!session?.review || confirm.disabled || !tick()) return;
    const { order } = session.review;
    if (terms(order.item === 'all')?.order.n !== order.n) return back();
    submit(order);
  };
  receipt.querySelector('button').onclick = () => {
    if (!live()) return;
    stationTab('vault');
    $('#station .stationpanel').scrollTop = 0;
    focus($('#sttab-vault'));
  };
  quantity.oninput = () => {
    if (tick() && !session.review) preview();
  };
  panel.addEventListener('keydown', e => {
    if (e.repeat && ['Enter', 'NumpadEnter', 'Space'].includes(e.code)) e.preventDefault();
  });
  board.addEventListener('click', e => {
    const button = e.target.closest('button');
    if (!button || button.disabled || !tick() || session.review) return;
    const { dockSide, dockKind, dockItem } = button.dataset;
    if (dockSide || dockKind) {
      session.side = dockSide || session.side;
      session.kind = dockKind || 'all';
      session.item = null;
      render();
    } else if (dockItem) {
      select(session.offer.rows.find(r => r.item === dockItem));
      focus(quantity.disabled ? $('#dock-compare') : quantity);
    } else if (button === bulk || button === action) begin(button === bulk);
    else if (button.id === 'dock-compare') {
      stationTab('post', false, { side: session.side, item: session.item });
      focus($('#sttab-post'));
    } else if (['dock-less', 'dock-more', 'dock-max'].includes(button.id)) {
      const max = limit(session.row);
      quantity.value =
        button.id === 'dock-max'
          ? max
          : Math.min(
              max,
              Math.max(1, (Math.floor(quantity.valueAsNumber) || 0) + (button.id === 'dock-less' ? -1 : 1)),
            );
      preview();
      if (button.disabled) focus(quantity);
    }
  });
  return { sync, leave, reply, back };
})();

// The server's exact route, not a browser-side ingredient substitution. Open on demand.
const galleyPanel = (() => {
  const panel = $('#galley-panel'),
    pick = $('#galley-route'),
    batches = $('#galley-batches');
  let snapshot,
    pending = false;
  function update(m) {
    pending = false;
    if (m.galley && m.plots) {
      snapshot = m;
      const selected = pick.value;
      pick.replaceChildren(...m.galley.map(r => new Option(`${r.name} · ${r.route} · Lv ${r.reqLv}`, r.key)));
      if (m.galley.some(r => r.key === selected)) pick.value = selected;
    }
    $('#galley-notice').textContent = m.note || '';
    render();
  }
  function request(action, extra = {}) {
    if (!dockedAtHub() || (pending && action !== 'snapshot')) return;
    pending = true;
    send({
      t: 'bio',
      action,
      mid: snapshot?.consoleMid,
      revision: snapshot?.revision,
      stockId: snapshot?.stockId,
      ...extra,
    });
    render();
  }
  function render() {
    const r = snapshot?.galley?.find(r => r.key === pick.value);
    const area = $('#galley-preview');
    const eat = $('#galley-eat'),
      cook = $('#galley-cook'),
      compost = $('#galley-compost');
    eat.disabled = cook.disabled = compost.disabled = true;
    area.replaceChildren();
    function line(text) {
      const el = document.createElement('div');
      el.textContent = text;
      area.append(el);
    }
    if (!r) {
      line('Refresh the Hub vault to load available recipes.');
      return;
    }
    const n = Number(batches.value),
      level = snapshot.skills.cooking;
    let ready = level >= r.reqLv;
    line(`Cooking ${level} / ${r.reqLv} required · ${r.blurb}`);
    line(
      `${n} batch${n > 1 ? 'es' : ''} → ${n * r.yieldQty} × ${r.name} · +${n * r.xp} XP · ${snapshot.stock[r.id] || 0} owned`,
    );
    for (const [k, v] of Object.entries(r.cost)) {
      const stock = snapshot.vaultStock[k] || 0,
        missing = Math.max(n * v - stock, 0),
        info = snapshot.ingredients[k];
      if (missing) ready = false;
      line(`${info.name} · ${stock} / ${n * v} in vault${missing ? ' · missing ' + missing : ''} · ${info.source}`);
    }
    let need = n * r.fish,
      loss = n * r.cropValue;
    for (const f of snapshot.pantry) {
      const used = Math.min(f.n, need);
      loss += used * f.price;
      need -= used;
    }
    line(
      `Common / uncommon fish · ${snapshot.fishTotal} / ${n * r.fish}${need ? ' · missing ' + need : ''} · lowest sale price first. Rare and legendary kept.`,
    );
    if (!need) line(`Crop + fish sale value: ${loss} cr. Gas and compost not priced.`);
    line(
      snapshot.buff
        ? `Active at refresh: ${snapshot.buff.name} · ${Math.ceil(snapshot.buff.remSec / 60)} min left`
        : 'One ration at a time · runs offline · not in arenas or the range.',
    );
    cook.disabled = pending || !dockedAtHub() || !ready || need > 0;
    cook.textContent = `Cook ${n} → ${n * r.yieldQty}`;
    eat.hidden = r.kind !== 'buff';
    eat.textContent = snapshot.buff ? 'Replace ration' : 'Eat one';
    eat.disabled = pending || !dockedAtHub() || !snapshot.stock[r.id] || snapshot.buff?.id === r.id;
    compost.disabled = pending || !dockedAtHub() || !snapshot.fishTotal;
  }
  panel.ontoggle = () => {
    if (panel.open) request('snapshot');
  };
  pick.onchange = batches.onchange = render;
  $('#galley-refresh').onclick = () => request('snapshot');
  $('#galley-cook').onclick = () => request('cook', { recipeId: pick.value, qty: Number(batches.value) });
  $('#galley-compost').onclick = () => request('compostFish', { bulk: false });
  $('#galley-eat').onclick = () => request('eatBuff', { recipeId: snapshot.galley.find(r => r.key === pick.value).id });
  return {
    update,
    reset() {
      snapshot = null;
      pending = false;
      panel.open = false;
      pick.replaceChildren();
      render();
    },
  };
})();
