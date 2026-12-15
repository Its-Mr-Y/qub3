// Compare frozen game renders without adding a PNG decoder dependency.
// node tools/review/three-compare.cjs <before-directory> <after-directory>
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const { launchBrowser, browserExecutable } = require('../../test-support/browser.cjs');
(async () => {
  const [before, after] = process.argv.slice(2);
  assert.ok(before && after, 'Supply before and after render directories');
  const browser = await launchBrowser({ headless: true, executablePath: browserExecutable });
  try {
    const page = await browser.newPage(),
      results = [];
    for (const name of fs.readdirSync(before).filter(n => n.endsWith('.png'))) {
      const images = [before, after].map(
        dir => 'data:image/png;base64,' + fs.readFileSync(path.join(dir, name)).toString('base64'),
      );
      const stats = await page.evaluate(async urls => {
        const data = await Promise.all(
          urls.map(async url => {
            const img = new Image();
            img.src = url;
            await img.decode();
            const canvas = document.createElement('canvas');
            canvas.width = img.width;
            canvas.height = img.height;
            const ctx = canvas.getContext('2d');
            ctx.drawImage(img, 0, 0);
            return { width: img.width, height: img.height, pixels: ctx.getImageData(0, 0, img.width, img.height).data };
          }),
        );
        if (data[0].width !== data[1].width || data[0].height !== data[1].height)
          throw Error('Image dimensions differ');
        let sum = 0,
          changed = 0,
          max = 0;
        const [a, b] = data.map(d => d.pixels);
        for (let i = 0; i < a.length; i += 4) {
          let delta = 0;
          for (let j = 0; j < 3; j++) {
            const d = Math.abs(a[i + j] - b[i + j]);
            sum += d;
            delta = Math.max(delta, d);
          }
          if (delta > 8) changed++;
          max = Math.max(max, delta);
        }
        return {
          meanAbsoluteChannelError: sum / ((a.length / 4) * 3),
          pixelsChangedOver8Percent: (100 * changed) / (a.length / 4),
          maximumChannelError: max,
        };
      }, images);
      results.push({ name, ...stats });
    }
    fs.writeFileSync(path.join(after, 'comparison.json'), JSON.stringify({ before, after, results }, null, 2));
    console.log(JSON.stringify(results, null, 2));
    // Allow minor rasterizer/PBR differences, but fail on a palette, brightness or geometry regression.
    assert.ok(
      results.every(r => r.meanAbsoluteChannelError < 2 && r.pixelsChangedOver8Percent < 3),
      'Render drift exceeded review tolerance',
    );
  } finally {
    await browser.close();
  }
})().catch(e => {
  console.error(e);
  process.exitCode = 1;
});
