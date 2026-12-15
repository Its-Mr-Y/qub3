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
