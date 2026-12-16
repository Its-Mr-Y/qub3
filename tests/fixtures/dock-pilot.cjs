// Place synthetic pilots clear of a moving disc's central spire, then dock through real inputs.
const S = require('./shared.js')(require('three'));
const assert = require('node:assert/strict');
// The retired browser retains its time-zero Hub collision boxes. The server and
// Unity move them with the decks. Pick two berths away from those stale pylons
// so this landing-gear check doesn't turn into a collision with a different deck.
// Sample the real moving deck once per second, allowing >10 m between samples
// beyond the pylon radius (60 m) and Fighter radius (3.8 m).
function clearBerthAngle(now = Date.now()) {
  const path = Array.from({ length: 121 }, (_, i) => S.hubDiscPos(0, ((now + i * 1000) % 86400000) / 1000));
  const step = Math.PI / 36;
  const clearance = Array.from({ length: 72 }, (_, i) => {
    const dx = 100 * Math.sin(i * step);
    const dz = 100 * Math.cos(i * step);
    let nearest = Infinity;
    for (const d of path)
      for (const p of S.HUB_DISCS) nearest = Math.min(nearest, Math.hypot(d.x + dx - p.x, d.z + dz - p.z));
    return nearest;
  });
  const pairs = clearance.map((a, i) => Math.min(a, clearance[(i + 6) % clearance.length]));
  const best = Math.max(...pairs);
  assert.ok(best > 75, 'Both landing berths must clear the legacy browser pylons');
  return pairs.indexOf(best) * step;
}
function ringPoint(angle) {
  const d = S.hubDiscPos(0);
  return [d.x + 100 * Math.sin(angle), d.y + 21, d.z + 100 * Math.cos(angle)];
}
async function parkBrowser(page, angle = 0) {
  await page.waitForFunction(() => window.__q3?.P?.alive && __q3.G.sector === 'hub');
  await page.evaluate(p => {
    __q3.send({ t: 'tp', p, q: [0, 0, 0, 1] });
    __q3.G.gearDown = true;
    __q3.G.engineOff = false;
    __q3.P.thr = 0;
  }, ringPoint(angle));
  await page.waitForFunction(() => __q3.G.confirmedDock && !__q3.P.engineOff);
}
// A teleport does not clear the authoritative berth: parked physics would snap
// it straight back to the disc. Release gear and await acknowledgement first.
async function departBrowser(page) {
  await page.evaluate(() => {
    __q3.G.gearDown = false;
    __q3.G.engineOff = false;
    __q3.P.thr = 0;
  });
  await page.waitForFunction(() => !__q3.G.confirmedDock && !__q3.P.park && !__q3.P.gearDown && !__q3.P.engineOff);
}
async function parkProtocol(request, angle = Math.PI / 16) {
  const p = ringPoint(angle);
  const state = await request(
    { t: 'tp', p, q: [0, 0, 0, 1] },
    m => m.t === 'm' && Math.abs(m.p[0] - p[0]) < 1 && Math.abs(m.p[2] - p[2]) < 1,
  );
  await request(
    { t: 'in', sp: state.sp, c: [[state.ack + 1, 0, 0, 0, 0, 0, 0, false, 256]] },
    m => m.t === 'm' && !!m.park && !m.eo,
  );
}
module.exports = { ringPoint, clearBerthAngle, parkBrowser, departBrowser, parkProtocol };
