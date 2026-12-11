// Fixture positioning uses the local test server. Landing still goes through normal flight inputs.
async function parkBrowser(page, padIndex = 0) {
  await page.waitForFunction(() => window.__q3?.P?.alive && __q3.G.sector === 'hub');
  await page.evaluate(index => {
    const pad = QUB3.HUB_PADS[index];
    __q3.send({ t: 'tp', p: [pad.x, pad.y + 20, pad.z] });
    __q3.G.gearDown = true;
    __q3.G.engineOff = true;
    __q3.P.thr = 0;
  }, padIndex);
  await page.waitForFunction(index => __q3.G.confirmedBerth === index + 1, padIndex);
}
async function parkProtocol(request, padIndex = 0) {
  const S = require('./shared')(require('three'));
  const pad = S.HUB_PADS[padIndex];
  const state = await request(
    { t: 'tp', p: [pad.x, pad.y + 20, pad.z] },
    m => m.t === 'm' && Math.abs(m.p[0] - pad.x) < 1 && Math.abs(m.p[2] - pad.z) < 1,
  );
  await request(
    { t: 'in', sp: state.sp, c: [[state.ack + 1, 0, 0, 0, 0, 0, 0, false, 384]] },
    m => m.t === 'm' && m.park === padIndex + 1,
  );
}
module.exports = { parkBrowser, parkProtocol };
