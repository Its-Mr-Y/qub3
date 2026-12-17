// Staged by test-support/run.cjs --suite=crafting, never starts a server in the checkout.
'use strict';
const fs = require('node:fs');
const assert = require('node:assert/strict');
module.exports = async ({ S, data, ledger, pilot, register, dock, start, stop }) => {
  const common = S.FISH_KEYS.find(k => S.FISH[k].r === 'common');
  const trophy = S.FISH_KEYS.find(k => S.FISH[k].r === 'legendary');
  const newbie = pilot('TestPantry', 1000, {
    ferrite: 25,
    lumen: 5,
    gas_h2o: 3,
    [common]: 6,
    [trophy]: 1,
    crop_glowkelp: 4,
    crop_tinwhistle: 1,
  });
  const artisan = pilot('TestArtisan', 1000, {
    gas_nitrogen: 6,
    plate: 26,
    scrap: 16,
    crop_lullaby_cane: 1,
    gas_amber: 1,
    [common]: 2,
  });
  const expert = pilot('TestChef', 1000, {
    crop_voidspore: 2,
    gas_void: 3,
    crop_nebula_orchid: 1,
    [common]: 2,
    [trophy]: 1,
  });
  const players = {};
  for (const [p, level] of [
    [newbie, 1],
    [artisan, 18],
    [expert, 50],
  ])
    players[p.token] = {
      callsign: p.name,
      named: true,
      tutDone: true,
      priceV: 1,
      fitMoved: 1,
      lo: S.DEFLO,
      credits: p.credits,
      vault: p.vault,
      skills: { engineering: S.XP_AT[level], cooking: S.XP_AT[level] },
      bio: { seeded: true },
    };
  fs.writeFileSync(data, JSON.stringify({ players }));
  await start();
  for (const p of [newbie, artisan, expert]) await register(p);
  const c = await dock(newbie);
  const cmd = (client, packet, accept = m => m.t === 'cg') => client.request(packet, accept);
  const state = client => cmd(client, { t: 'bio', action: 'snapshot' }, m => m.t === 'bio_state' && m.ok);
  const act = (client, s, action, args = {}, ok = true) =>
    cmd(
      client,
      { t: 'bio', action, revision: s.revision, mid: client.mid, stockId: s.stockId, ...args },
      m => m.t === 'bio_state' && typeof m.ok === 'boolean',
    ).then(m => {
      assert.equal(m.ok, ok, `${action}: ${m.note}`);
      return m;
    });
  const deny = (client, packet, why) => cmd(client, packet, m => m.t === 'note' && why.test(m.msg));
  await deny(c, { t: 'craft', item: 'rig2' }, /recipe has changed/);
  await deny(c, { t: 'refine', r: 'liquidNitrogen', n: 1 }, /recipe has changed/);
  const plate = { t: 'refine', r: 'plate', seq: 1, n: 4 };
  await deny(c, { ...plate, n: 6 }, /needs/);
  await deny(c, { ...plate, n: 0 }, /whole/);
  let cg = await cmd(c, plate);
  assert.equal(cg.tradeSeq, 1);
  assert.equal(cg.vault.plate, 4);
  assert.equal(cg.vault.ferrite, 5);
  cg = await cmd(c, plate);
  assert.equal(cg.tradeSeq, 1);
  assert.equal(cg.vault.plate, 4);
  cg = await cmd(c, { t: 'refine', r: 'plate', n: 1 });
  assert.equal(cg.vault.ferrite, 5, 'no downgrade after sequence use');
  const rig = { t: 'craft', item: 'rig1', seq: 2 };
  cg = await cmd(c, rig);
  assert.equal(cg.vault.rig1, 1);
  assert.equal(cg.vault.plate, 2);
  cg = await cmd(c, rig);
  assert.equal(cg.vault.rig1, 1);
  assert.equal(cg.vault.plate, 2);
  cg = await cmd(c, { t: 'refine', r: 'lens', seq: 3, n: 1 });
  assert.equal(cg.vault.lens, 1);
  cg = await cmd(c, { t: 'craft', item: 'scoop1', seq: 4 });
  assert.equal(cg.vault.scoop1, 1);
  assert.equal(cg.vault.plate, 0);
  assert.equal(cg.skills.engineering, 31);
  console.log('PASS real starter refinery and first tools, 4 sequences, oversized/zero and 2 replays denied');
  let s = await state(c);
  assert.equal(s.galley.length, 42);
  assert.equal(s.fishTotal, 6);
  assert.equal(s.vaultStock.seed_glowkelp, 0);
  await act(c, s, 'cook', { recipeId: 'food_void_banquet', qty: 1 }, false);
  await act(c, s, 'cook', { recipeId: 'dock_stock', qty: 3 }, false);
  const old = s;
  s = await act(c, s, 'cook', { recipeId: 'dock_stock', qty: 1 });
  assert.equal(s.fishTotal, 3);
  assert.equal(s.vaultStock.food_miners_feast, 1);
  assert.equal(s.skills.cookingXp, 40);
  await act(c, old, 'cook', { recipeId: 'dock_stock', qty: 1 }, false);
  s = await act(c, s, 'eatBuff', { recipeId: 'food_miners_feast' });
  assert.equal(s.buff.remSec, 1800);
  const q = await cmd(c, { t: 'dockQuote' }, m => m.t === 'dockMarket');
  assert(q.ok);
  s = await act(c, s, 'sellCrop', { itemId: 'crop_glowkelp', qty: 1 });
  assert.equal(s.vaultStock.crop_glowkelp, 3);
  const stale = await cmd(
    c,
    { t: 'dockTrade', item: 'ferrite', side: 'buy', n: 1, quote: q.offer.id, seq: q.offer.seq + 1 },
    m => m.t === 'dockMarket',
  );
  assert(!stale.ok);
  const sale = await cmd(c, { t: 'sell', k: common, n: 1 });
  assert.equal(sale.vault[common], 2);
  assert.equal(sale.vault[trophy], 1);
  const fresh = await act(c, s, 'cook', { recipeId: 'harvest_tinwhistle', qty: 1 }, false);
  assert.match(fresh.note, /Vault changed/);
  s = await act(c, fresh, 'cook', { recipeId: 'harvest_tinwhistle', qty: 1 });
  assert.equal(s.vaultStock.food_solara_skewer, 2);
  assert.equal(s.fishTotal, 0);
  s = await act(c, s, 'eatBuff', { recipeId: 'food_solara_skewer' });
  assert.equal(s.buff.stat, 'dmg');
  assert.equal(s.vaultStock.food_solara_skewer, 1);
  await act(c, s, 'eatBuff', { recipeId: 'food_solara_skewer' }, false);
  await act(c, s, 'compostFish', { bulk: false }, false);
  console.log(
    'PASS actual crop sale invalidates Dockbot; legacy fish sale invalidates Galley; trophy, one-meal limit and replacement',
  );
  const a = await dock(artisan);
  cg = await cmd(a, { t: 'refine', r: 'liquidNitrogen', n: 2, seq: 1 });
  assert.equal(cg.vault.liquidNitrogen, 2);
  cg = await cmd(a, { t: 'craft', item: 'cargo2', seq: 2 });
  assert.equal(cg.vault.liquidNitrogen, 1);
  assert.equal(cg.vault.cargo2, 1);
  const mid = await act(a, await state(a), 'cook', { recipeId: 'harvest_lullaby_cane', qty: 1 });
  assert.equal(mid.vaultStock.food_cryo_broth, 3);
  const e = await dock(expert);
  const high = await act(e, await state(e), 'cook', { recipeId: 'food_void_banquet', qty: 1 });
  assert.equal(high.vaultStock.food_void_banquet, 2);
  const eaten = await act(e, high, 'eatBuff', { recipeId: 'food_void_banquet' });
  assert.equal(eaten.buff.remSec, 2700);
  console.log('PASS real midgame coolant and Cargo II, harvest option, L50 banquet production and 45-minute ration');
  await stop();
  const saved = JSON.parse(fs.readFileSync(data)).players;
  const profile = saved[newbie.token];
  assert.equal(profile.vault[trophy], 1);
  assert.equal(profile.vault.food_solara_skewer, 1);
  assert.equal(profile.bio.buff.stat, 'dmg');
  assert.equal(profile.skills.cooking, 190);
  assert.equal(profile.tradeSeq, 4);
  assert.equal(profile.credits, 1125 + S.fishPrice(common));
  assert.equal(saved[expert.token].vault[trophy], 1);
  assert.equal(saved[artisan.token].vault.cargo2, 1);
  const entries = fs
    .readFileSync(ledger, 'utf8')
    .trim()
    .split('\n')
    .map(s => JSON.parse(s));
  assert.equal(entries.filter(x => x.vault?.rig1 === 1).length, 1);
  assert.equal(entries.filter(x => x.vault?.food_solara_skewer === 2).length, 1);
  Object.assign(newbie, { vault: profile.vault, credits: profile.credits, seq: 4 });
  await start();
  const resumed = await dock(newbie);
  const restored = await state(resumed);
  assert.equal(restored.buff.stat, 'dmg');
  assert(restored.buff.remSec > 0 && restored.buff.remSec <= 1800);
  assert.equal(restored.vaultStock.food_solara_skewer, 1);
  const replay = await cmd(resumed, rig);
  assert.equal(replay.tradeSeq, 4);
  assert.equal(replay.vault.rig1, 1);
  await stop();
  console.log(
    'PASS real save verification and restart: exact vault, XP, credits, ration and sequence; no replay after reconnect',
  );
};
