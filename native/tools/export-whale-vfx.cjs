'use strict';
// Offline only: execute the original browser Canvas drawing, never JavaScript
// inside the Unity client. Verify by default; --write must be explicit.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const { chromium } = require('playwright');
const root = path.resolve(__dirname, '../..');
const art = path.join(root, 'native/Unity/Assets/Resources/Whale');
const whale = fs.readFileSync(path.join(root, 'public/_whale.js'), 'utf8');
const partA = fs.readFileSync(path.join(root, 'public/_partA.js'), 'utf8');
const shared = fs.readFileSync(path.join(root, 'shared.js'), 'utf8');
const section = (text, from, to) => {
  const i = text.indexOf(from),
    j = text.indexOf(to, i + from.length);
  assert.ok(i >= 0 && j > i && text.indexOf(from, i + 1) < 0, `unique source ${from}`);
  return text.slice(i, j);
};
(async () => {
  const browser = await chromium.launch({ headless: true, args: ['--no-sandbox'] });
  try {
    const images = await browser.newPage().then(page =>
      page.evaluate(
        ({ rngCode, portalCode, glowCode }) => {
          const rng = new Function(rngCode + '\nreturn rng;')();
          const S = { rng };
          class CanvasTexture {
            constructor(canvas) {
              this.canvas = canvas;
            }
          }
          const T = { CanvasTexture, SRGBColorSpace: 'srgb' };
          const portal = new Function(
            'S',
            'T',
            'document',
            portalCode + '\nreturn whalePortalTexture().canvas.toDataURL("image/png");',
          )(S, T, document);
          const glow = new Function('T', 'document', glowCode + '\nreturn radTex().canvas.toDataURL("image/png");')(
            T,
            document,
          );
          return { portal, glow };
        },
        {
          rngCode: section(shared, '  function rng(seed) {', '  // asteroid field:'),
          portalCode: section(whale, 'function whalePortalTexture() {', 'function buildWhaleView('),
          glowCode: section(partA, 'function radTex() {', 'const GLOW = radTex();'),
        },
      ),
    );
    for (const [name, data] of Object.entries(images)) {
      assert.ok(data.startsWith('data:image/png;base64,'));
      const bytes = Buffer.from(data.slice('data:image/png;base64,'.length), 'base64');
      const file = path.join(art, name + '.png');
      if (process.argv.includes('--write')) fs.writeFileSync(file, bytes);
      else assert.deepEqual(fs.readFileSync(file), bytes, `${name} image drift from original Canvas source`);
      console.log(name, bytes.length, crypto.createHash('sha256').update(bytes).digest('hex'));
    }
    console.log(
      process.argv.includes('--write')
        ? 'EXPORTED source Canvas whale VFX'
        : 'PASS original source Canvas whale VFX bytes',
    );
  } finally {
    await browser.close();
  }
})().catch(error => {
  console.error(error);
  process.exitCode = 1;
});
