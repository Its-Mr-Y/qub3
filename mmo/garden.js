'use strict';

const PODS = 4;
const DAY = 86400000;

// Old timers are already paid through readyAt (no nextAt). Keep occupied
// overflow at its original index for claim only, even if slot 5 is empty.
function ensure(bio) {
  const prev = Array.isArray(bio.plots) ? bio.plots : [];
  const length = prev[5] ? 6 : prev[4] ? 5 : PODS;
  let changed = false;
  if (prev.length !== length) {
    bio.plots = Array.from({ length }, (_, i) => prev[i] || null);
    changed = true;
  }
  if (!bio.reservoirCenti) {
    bio.reservoirCenti = {};
    changed = true;
  }
  return changed;
}

function units(stock) {
  return Object.fromEntries(Object.entries(stock).map(([id, n]) => [id, n / 100]));
}

function reservoir(bio) {
  return units(bio.reservoirCenti);
}

function cost(seed, benefits) {
  return Object.fromEntries(Object.entries(seed.care).map(([id, n]) => [id, (n * (100 - benefits.savePct)) / 100]));
}

function durationSec(seed, benefits) {
  return Math.ceil((seed.growSec * (100 - benefits.speedPct)) / 100);
}

function missing(bio, care) {
  return Object.keys(care).filter(id => (bio.reservoirCenti[id] || 0) < care[id]);
}

function labels(S, ids) {
  return ids.map(id => S.NAMES2[id] || id).join(', ');
}

function water(bio, care) {
  for (const [id, n] of Object.entries(care)) bio.reservoirCenti[id] -= n;
}

// Replay care events, not elapsed ticks. Earliest due wins, then lowest pod
// index. A failed event spends nothing and waits for a future refill.
function advance(bio, now) {
  const due = [];
  for (const [i, pl] of bio.plots.entries()) {
    if (pl?.nextAt != null && pl.nextAt <= now) due.push(i);
  }
  let changed = false;
  while (due.length) {
    due.sort((a, b) => bio.plots[a].nextAt - bio.plots[b].nextAt || a - b);
    const i = due.shift();
    const pl = bio.plots[i];
    if (missing(bio, pl.careCenti).length) {
      if (!pl.paused) {
        pl.paused = true;
        changed = true;
      }
      continue;
    }
    water(bio, pl.careCenti);
    changed = true;
    if (pl.paused) {
      // The dry interval earns no growth and creates no missed water bills.
      pl.readyAt += now - pl.nextAt;
      pl.nextAt = now;
      pl.paused = false;
    }
    pl.nextAt += DAY;
    if (pl.nextAt >= pl.readyAt) pl.nextAt = null;
    else if (pl.nextAt <= now) due.push(i);
  }
  return changed;
}

function ready(pl, now) {
  return !!pl.pending || (pl.nextAt == null && pl.readyAt <= now);
}

function bundle(name, { qty, seed }) {
  return `${qty} ${name}${seed ? ' + seed' : ''}`;
}

function space({ qty, seed }) {
  return qty + Number(seed);
}

function plots(bio, now, S) {
  const out = [];
  for (const [idx, pl] of bio.plots.entries()) {
    if (!pl) {
      if (idx < PODS) out.push({ idx, empty: true, nextSec: -1, cost: {}, paused: false, missing: '', pending: '' });
      continue;
    }
    const seed = S.BIO_SEEDS[pl.seedId];
    const name = seed?.cropName || pl.seedId;
    const ripe = ready(pl, now);
    const total = pl.durationMs || Math.max(1, pl.readyAt - pl.plantedAt);
    const remaining = ripe ? 0 : pl.readyAt - Math.min(now, pl.nextAt ?? now);
    out.push({
      idx,
      empty: false,
      seedId: pl.seedId,
      cropId: seed?.crop || pl.seedId,
      name,
      fertilized: !!pl.fertilized,
      ready: ripe,
      remSec: Math.ceil(remaining / 1000),
      progress: Math.max(0, (total - remaining) / total),
      paused: !!pl.paused,
      missing: pl.paused ? labels(S, missing(bio, pl.careCenti)) : '',
      nextSec: pl.nextAt == null ? -1 : Math.max(0, Math.ceil((pl.nextAt - now) / 1000)),
      cost: units(pl.careCenti || {}),
      pending: pl.pending ? `${bundle(name, pl.pending)} · need ${space(pl.pending)} free` : '',
    });
  }
  return out;
}

function result(ok, note, changed = ok) {
  return { ok, note, changed };
}

function refill(p, { itemId, qty }, { S, now }) {
  if (typeof itemId !== 'string' || !Object.values(S.BIO_SEEDS).some(s => Object.hasOwn(s.care, itemId))) {
    return result(false, 'Select a greenhouse supply.');
  }
  const tank = p.bio.reservoirCenti;
  const name = S.NAMES2[itemId] || itemId;
  if (!Number.isSafeInteger(qty) || qty <= 0 || !Number.isSafeInteger((tank[itemId] || 0) + qty * 100)) {
    return result(false, 'Choose a whole refill amount.');
  }
  if ((p.vault[itemId] || 0) < qty) return result(false, `Need ${qty} ${name} in the vault.`);
  p.vault[itemId] -= qty;
  tank[itemId] = (tank[itemId] || 0) + qty * 100;
  // The caller advanced with pre-refill stock. Resume any dry pods at now.
  advance(p.bio, now);
  return result(true, `Added ${qty} ${name} to the reservoir.`);
}

function plant(p, indices, seedId, { S, now, benefits }) {
  if (typeof seedId !== 'string' || !Object.hasOwn(S.BIO_SEEDS, seedId)) return result(false, 'Select a seed.');
  const seed = S.BIO_SEEDS[seedId];
  if (S.levelOf(p.skills.botany || 0) < seed.reqLv) return result(false, `Requires Botany Lv ${seed.reqLv}.`);
  const careCenti = Object.fromEntries(
    Object.entries(cost(seed, benefits)).map(([id, n]) => [id, Math.round(n * 100)]),
  );
  const durationMs = durationSec(seed, benefits) * 1000;
  let count = 0;
  for (const i of indices) {
    if (i >= PODS || p.bio.plots[i]) continue;
    if ((p.vault[seedId] || 0) < 1) break;
    const short = missing(p.bio, careCenti);
    if (short.length) {
      if (!count) return result(false, `Refill the reservoir: ${labels(S, short)}.`);
      break;
    }
    p.vault[seedId]--;
    water(p.bio, careCenti);
    p.bio.plots[i] = {
      seedId,
      plantedAt: now,
      readyAt: now + durationMs,
      durationMs,
      nextAt: durationMs > DAY ? now + DAY : null,
      careCenti,
      yieldPct: benefits.yieldPct,
      fertilized: false,
    };
    count++;
  }
  return count
    ? result(true, `Planted ${count} × ${seed.name}.`)
    : result(false, `Need an empty pod and ${seed.name} in the vault.`);
}

function fertilize(p, indices, now) {
  let count = 0;
  for (const i of indices) {
    const pl = p.bio.plots[i];
    if (i >= PODS || !pl || pl.fertilized || ready(pl, now)) continue;
    if ((p.vault.bio_compost || 0) < 1) break;
    p.vault.bio_compost--;
    pl.fertilized = true;
    count++;
  }
  return count
    ? result(true, `Composted ${count} · +1 plant per pod.`)
    : result(false, 'Need Bio-Compost in the vault and an unfertilized growing pod.');
}

function roll(pl, seed, random) {
  const base = seed.yieldMin + Math.floor(random() * (seed.yieldMax - seed.yieldMin + 1));
  const scaled = base * (100 + (pl.yieldPct || 0));
  const fraction = scaled % 100;
  const extra = fraction && random() < fraction / 100 ? 1 : 0;
  const qty = Math.max(2, Math.floor(scaled / 100) + extra) + (pl.fertilized ? 1 : 0);
  return { qty, seed: random() < 0.5 };
}

function harvest(p, indices, { S, now, free, random = Math.random }) {
  const gained = [];
  let xp = 0;
  let blocked = 0;
  let changed = false;
  for (const i of indices) {
    const pl = p.bio.plots[i];
    if (!pl || !ready(pl, now)) continue;
    const seed = S.BIO_SEEDS[pl.seedId];
    if (!seed) continue;
    if (!pl.pending) {
      pl.pending = roll(pl, seed, random);
      changed = true;
    }
    const need = space(pl.pending);
    if (!Number.isFinite(free) || free < need) {
      blocked++;
      continue;
    }
    free -= need;
    p.cargo[seed.crop] = (p.cargo[seed.crop] || 0) + pl.pending.qty;
    if (pl.pending.seed) p.cargo[seed.id] = (p.cargo[seed.id] || 0) + 1;
    gained.push(bundle(seed.cropName, pl.pending));
    xp += seed.xp;
    p.bio.plots[i] = null;
    changed = true;
  }
  if (!changed && !blocked) return result(false, 'No crops ready to harvest.');
  if (xp) p.skills.botany = (p.skills.botany || 0) + xp;
  const note = gained.length ? `Cargo: ${gained.join(', ')} (+${xp} Botany XP).` : '';
  const wait = blocked ? `${blocked} pending · free cargo space to collect.` : '';
  return result(gained.length > 0, [note, wait].filter(Boolean).join(' '), changed);
}

// Caller authorizes and advances to now first. Persist changed even on a
// blocked harvest: the entire rolled bundle belongs to that pod until claimed.
function act(p, m, ctx) {
  if (m.action === 'refill') return refill(p, m, ctx);
  const all = typeof m.action === 'string' && m.action.endsWith('All');
  if (!all && (!Number.isInteger(m.idx) || m.idx < 0 || m.idx >= p.bio.plots.length))
    return result(false, 'Select a pod.');
  const indices = all ? [...p.bio.plots.keys()] : [m.idx];
  switch (m.action) {
    case 'plant':
    case 'plantAll':
      return plant(p, indices, m.seedId, ctx);
    case 'fertilize':
    case 'fertilizeAll':
      return fertilize(p, indices, ctx.now);
    case 'harvest':
    case 'harvestAll':
      return harvest(p, indices, ctx);
    default:
      return result(false, 'Unknown greenhouse action.');
  }
}

module.exports = { PODS, ensure, advance, plots, reservoir, act, cost, durationSec };
