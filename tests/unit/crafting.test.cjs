// Uses the real Bio handler, clock and private inventory. Can also run directly with node --test.
'use strict';
const test = require('node:test'),
  assert = require('node:assert/strict');
const path = require('node:path'),
  fs = require('node:fs');
const root = fs.existsSync(path.join(__dirname, 'shared.js')) ? __dirname : path.resolve(__dirname, '../..');
const S = require(root + '/shared.js')(require('three')),
  B = require(root + '/mmo/bio.js'),
  M = require(root + '/dockbot.js');
const cheap = S.FISH_KEYS.find(k => S.FISH[k].r === 'common'),
  expensive = S.FISH_KEYS.filter(k => S.FISH[k].r === 'uncommon').at(-1),
  rare = S.FISH_KEYS.find(k => S.FISH[k].r === 'rare'),
  legend = S.FISH_KEYS.find(k => S.FISH[k].r === 'legendary');
function rig(level = 1, stock = {}) {
  const p = {
      lo: S.DEFLO,
      fit: {},
      skills: { cooking: S.XP_AT[level] },
      vault: { ...stock },
      cargo: {},
      bio: { seeded: true },
    },
    c = { tok: 'local', prof: p, match: { sector: 'hub', id: 8, t: 1 }, ship: { alive: true, park: 1 } };
  const log = [],
    marks = [],
    messages = [];
  const ctx = {
    S,
    now: Date.now(),
    send: (_, m) => messages.push(m),
    save: t => marks.push(t),
    ledger: (...a) => log.push(a),
    cgMsg: () => ({ t: 'cg' }),
    dockedAtHub: o => o.match.sector === 'hub' && o.ship.park > 0 && o.ship.alive,
  };
  const snap = () => B.buildBioSnapshot(p, S, ctx.now);
  const act = (action, data = {}, before = snap()) => {
    messages.length = 0;
    B.handleBioAction(c, { action, mid: c.match.id, revision: before.revision, stockId: before.stockId, ...data }, ctx);
    const state = messages.find(m => m.t === 'bio_state');
    assert(state);
    return state;
  };
  return { act, c, p, log, marks, messages, snap, ctx };
}
test('all 42 routes: 1, 5 and 10 batches, exact XP, stock, receipt, replay, gate and missing inputs', () => {
  assert.equal(B.GALLEY_BOOK.length, 42);
  assert.equal(new Set(B.GALLEY_BOOK.map(x => x.key)).size, 42);
  const crops = new Set();
  for (const r of B.GALLEY_BOOK) {
    assert(S.VAULT_KEYS.includes(r.id));
    assert(r.xp > 0 && r.yieldQty > 0);
    assert.equal(r.id, B.BIO_RECIPES[r.id].id);
    for (const [k, n] of Object.entries(r.cost)) {
      assert(S.VAULT_KEYS.includes(k) && Number.isSafeInteger(n) && n > 0);
      assert(B.GALLEY_INPUTS[k].source && B.GALLEY_INPUTS[k].name);
      if (k.startsWith('crop_')) crops.add(k);
    }
    for (const qty of [1, 5, 10]) {
      const stock = { [cheap]: qty * r.fish, [legend]: 3, [rare]: 2, [r.id]: 7 };
      for (const [k, n] of Object.entries(r.cost)) stock[k] = qty * n;
      const { act, p, log, marks, messages, snap } = rig(r.reqLv, stock);
      const old = snap();
      const args = { recipeId: r.key, qty };
      const got = act('cook', args, old);
      assert(got.ok, `${r.key}: ${got.note}`);
      assert.equal(got.revision, old.revision + 1);
      assert.equal(got.skills.cookingXp, old.skills.cookingXp + r.xp * qty);
      assert.equal(p.vault[r.id], 7 + r.yieldQty * qty);
      for (const k in r.cost) assert.equal(p.vault[k], 0);
      assert.equal(p.vault[cheap], 0);
      assert.equal(p.vault[legend], 3);
      assert.equal(p.vault[rare], 2);
      assert.equal(log.length, 1);
      assert.deepEqual(marks, ['local']);
      assert.equal(messages.filter(m => m.t === 'cg').length, 1);
      const check = structuredClone(p);
      assert(!act('cook', args, old).ok);
      assert.deepEqual(p, check);
      assert.equal(log.length, 1);
      const k = Object.keys(r.cost)[0];
      const miss = rig(60, { ...stock, [k]: stock[k] - 1 });
      miss.p.cargo[k] = 500;
      assert(!miss.act('cook', args).ok);
      assert.equal(miss.p.vault[r.id], 7);
      assert.equal(miss.p.cargo[k], 500);
      assert.equal(miss.log.length, 0);
      if (r.reqLv > 1) {
        const low = rig(r.reqLv - 1, stock);
        assert(!low.act('cook', args).ok);
        assert.equal(low.marks.length, 0);
      }
    }
  }
  assert.deepEqual(crops, new Set(Object.values(S.BIO_SEEDS).map(r => r.crop)));
});
test('invalid amounts, prototypes, overflow, wrong berth and stale fish selection fail before mutation', () => {
  const { p, c, act, log, marks, snap } = rig(60, { [cheap]: 20, gas_h2o: 10 });
  const r = { recipeId: 'dock_stock', qty: 1 };
  for (const qty of [0, -1, 11, 0.25, undefined, null, NaN, Infinity, '1', true])
    assert(!act('cook', { ...r, qty }).ok);
  for (const recipeId of ['constructor', '__proto__', 'toString', {}, null, 'crop_tinwhistle'])
    assert(!act('cook', { ...r, recipeId }).ok);
  c.match.sector = 'greenhouse';
  assert(!act('cook', r).ok);
  c.match.sector = 'hub';
  assert(!act('cook', { ...r, mid: 7 }).ok);
  const old = snap();
  p.vault[cheap]--;
  assert(!act('cook', r, old).ok);
  p.vault.food_miners_feast = Number.MAX_SAFE_INTEGER;
  assert(!act('cook', r).ok);
  assert.equal(p.vault.gas_h2o, 10);
  assert.equal(p.vault[cheap], 19);
  assert.equal(log.length + marks.length, 0);
});
test('compost uses cheapest first, 1 common/2 uncommon, 6 XP each, never trophies or cargo', () => {
  const { p, act } = rig(1, { [rare]: 8, [legend]: 9, [cheap]: 2, [expensive]: 3 });
  p.cargo[cheap] = 5;
  assert(act('compostFish', { bulk: false }).ok);
  assert.equal(p.vault[cheap], 1);
  assert(act('compostFish', { bulk: true }).ok);
  assert.equal(p.vault.bio_compost, 8);
  assert.equal(p.skills.botany, 30);
  assert(!act('compostFish', { bulk: false }).ok);
  assert(!act('compostFish', { bulk: true }).ok);
  assert.equal(p.vault[rare], 8);
  assert.equal(p.vault[legend], 9);
  assert.equal(p.cargo[cheap], 5);
});
test('all seven single-slot rations: no arena use, cargo first, no extension, precise expiry and offline restore', () => {
  for (const r of Object.values(B.BIO_RECIPES).filter(r => r.buff)) {
    const { c, p, act, ctx } = rig(1, { [r.id]: 1 });
    p.cargo[r.id] = 1;
    const args = { recipeId: r.id };
    c.match.sector = null;
    c.match.mode = 'tdm';
    assert(!act('eatBuff', args).ok);
    c.match.sector = 'gravlab';
    c.match.cfg = { gravityLab: true };
    assert(!act('eatBuff', args).ok);
    c.match.sector = 'quarry';
    c.match.cfg = { pve: true };
    assert(act('eatBuff', args).ok);
    assert.equal(p.cargo[r.id], 0);
    assert.equal(p.vault[r.id], 1);
    const end = ctx.now + 1000 * r.buff.durSec;
    assert.equal(p.bio.buff.expiresAt, end);
    ctx.now += 1000;
    assert(!act('eatBuff', args).ok);
    assert.equal(p.bio.buff.expiresAt, end);
    for (const key of ['dmg', 'rof', 'def', 'agi', 'heal', 'gather']) {
      assert.equal(B.buffMultiplier(p, key, true), 1);
      assert.equal(
        B.buffMultiplier(p, key),
        r.buff.stat === key || (r.buff.stat === 'all' && key !== 'gather') ? r.buff.mult : 1,
      );
    }
    const clone = JSON.parse(JSON.stringify(p));
    assert.equal(B.getActiveBuff(clone, end - 1).id, r.id);
    assert.equal(B.getActiveBuff(clone, end), null);
    assert.equal(B.getActiveBuff(clone, end + 1), null);
  }
});
test('four tactical items: deny Hub, private berth and arena; apply once, respect cooldown after reload', () => {
  for (const id of B.TACTICAL_ORDER) {
    const { c, p, act, ctx } = rig(1, { [id]: 3 });
    const use = () => act('useConsumable', { itemId: id });
    assert(!use().ok);
    c.match.sector = 'greenhouse';
    c.match.cfg = { privateGarden: true };
    assert(!use().ok);
    c.match.sector = null;
    c.match.mode = 'duel';
    assert(!use().ok);
    c.match.sector = 'quarry';
    c.match.cfg = { pve: true };
    Object.assign(c.ship, { park: 0, st: { hp: 100, sh: 100 }, hp: 10, sh: 10, boostE: 0, heat: 1 });
    assert(use().ok);
    assert.equal(p.vault[id], 2);
    const deadline = ctx.now + B.BIO_RECIPES[id].cdSec * 1000;
    assert.equal(p.bio.cds[id], deadline);
    if (id === 'cons_hull_patch') assert.equal(c.ship.hp, 35);
    if (id === 'cons_shield_cell') assert.equal(c.ship.sh, 45);
    if (id === 'cons_thermal_purge') assert.equal(c.ship.coolUntil, 6);
    if (id === 'cons_overdrive_cell') assert.equal(c.ship.overdriveUntil, 7);
    p.bio = JSON.parse(JSON.stringify(p.bio));
    ctx.now = deadline - 1;
    assert(!use().ok);
    ctx.now = deadline;
    assert(use().ok);
    assert.equal(p.vault[id], 1);
  }
});
test('all manufacturing paths are acyclic; exact NPC closure, prices and starter recipes', () => {
  const makers = { ...S.CRAFT };
  for (const [k, r] of Object.entries(S.REFINE)) makers[k] = { cost: { [r.from]: r.n } };
  const npc = { ferrite: 5, scrap: 8, circuitry: 24 };
  function bill(k, seen = []) {
    assert(S.VAULT_KEYS.includes(k), k);
    assert(!seen.includes(k), k);
    if (!makers[k]) return npc[k] ?? Infinity;
    return (
      Object.entries(makers[k].cost).reduce((total, [id, n]) => {
        assert(n > 0 && Number.isSafeInteger(n));
        assert(S.MATERIAL_ORIGIN[id], id);
        return total + n * bill(id, [...seen, k]);
      }, 0) / (makers[k].yield || 1)
    );
  }
  for (const id of Object.keys(makers)) assert(bill(id) > 0);
  let rolls = 0;
  for (const [id, r] of Object.entries(S.CRAFT))
    if (r.slot && !r.part) {
      const cap = M.craftSalvageLimit(S, r);
      if (Number.isFinite(bill(id))) {
        assert(cap >= 0 && cap < bill(id));
        rolls++;
      } else assert.equal(cap, undefined, id);
    }
  assert.equal(rolls, 12);
  assert.equal(bill('rig1'), 50);
  assert.deepEqual(S.CRAFT.scoop1.cost, { plate: 2, lens: 1 });
  assert.equal(S.CRAFT.scoop1.eng, 1);
  for (const r of B.GALLEY_BOOK) assert(Object.keys(r.cost).some(k => !Number.isFinite(bill(k))));
  for (const seed of Object.values(S.BIO_SEEDS))
    for (const k of Object.keys(seed.care)) assert(!Number.isFinite(bill(k)));
});

test('server refit: range suppression even though PvE, replacement, idle expiry, no free repairs', () => {
  const src = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
  const start = src.indexOf('  refit(s) {'),
    end = src.indexOf('  enter(c, via, at, teamOverride)', start);
  assert(start > 0 && end > start);
  const { p, c, ctx, act } = rig(60, { food_cryo_broth: 2, food_solar_elixir: 1 });
  const db = { players: { local: p } };
  p.mounts = {};
  const Match = new Function(
    'S',
    'BIO',
    'DB',
    'cargoUsed',
    'computeGearModifiers',
    `return class {${src.slice(start, end)}}`,
  )(S, B, db, () => 0, require(root + '/mmo/loot.js').computeGearModifiers);
  const m = new Match();
  Object.assign(m, { sector: 'drift', cfg: S.SECTORS.drift, id: 8 });
  c.match = m;
  const ship = Object.assign(c.ship, { tok: 'local', up: {}, human: c, hp: 8, sh: 6 });
  ctx.refreshRation = () => m.refreshRation(ship);
  m.refit(ship);
  const base = { ...ship.st };
  assert(act('eatBuff', { recipeId: 'food_cryo_broth' }).ok);
  assert.equal(ship.hp, 8);
  assert.equal(ship.sh, 6);
  assert.equal(ship.st.hp, base.hp * 1.12);
  m.sector = 'gravlab';
  m.cfg = S.SECTORS.gravlab;
  assert(m.cfg.pve);
  m.refit(ship);
  assert.equal(ship.st.hp, base.hp);
  assert.equal(ship.rationUntil, 0);
  m.sector = 'drift';
  m.cfg = S.SECTORS.drift;
  m.refit(ship);
  assert.equal(ship.st.hp, base.hp * 1.12);
  ship.hp = ship.st.hp;
  assert(act('eatBuff', { recipeId: 'food_solar_elixir' }).ok);
  assert.equal(ship.hp, base.hp);
  assert.equal(ship.st.spd, base.spd * 1.1);
  assert.equal(ship.rationRecovery, 1.1);
  const from = src.indexOf('      if (s.tok && s.rationUntil'),
    to = src.indexOf('      if (!s.human && s.ghost', from);
  assert(from > 0 && to > from);
  const tick = new Function('s', 'DB', 'BIO', 'save', 'sendBio', src.slice(from, to)),
    marks = [];
  const advance = () =>
    tick.call(
      m,
      ship,
      db,
      B,
      k => marks.push(k),
      () => {},
    );
  advance();
  assert.equal(marks.length, 0);
  p.bio.buff.expiresAt = ship.rationUntil = Date.now() - 1;
  assert.equal(B.getActiveBuff(p), null);
  assert(p.bio.buff, 'read alone is pure');
  advance();
  advance();
  assert.deepEqual(marks, ['local']);
  assert.equal(ship.st.spd, base.spd);
  assert.equal(ship.rationRecovery, 1);
  assert.equal(p.bio.buff, null);
});
