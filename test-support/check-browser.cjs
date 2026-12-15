// Fail early when a test runner cannot render WebGL 2, before running the game suites.
const assert = require('node:assert/strict');
const { launchBrowser, browserExecutable } = require('./browser.cjs');
(async () => {
  const browser = await launchBrowser({ headless: true, executablePath: browserExecutable });
  try {
    const page = await browser.newPage();
    const result = await page.evaluate(() => {
      const canvas = document.createElement('canvas');
      canvas.width = canvas.height = 2;
      const gl = canvas.getContext('webgl2');
      if (!gl) return { error: 'WebGL 2 context unavailable' };
      gl.clearColor(1, 0, 0, 1);
      gl.clear(gl.COLOR_BUFFER_BIT);
      const pixel = new Uint8Array(4);
      gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, pixel);
      const ext = gl.getExtension('WEBGL_debug_renderer_info');
      return {
        pixel: Array.from(pixel),
        error: gl.getError(),
        renderer: gl.getParameter(ext ? ext.UNMASKED_RENDERER_WEBGL : gl.RENDERER),
      };
    });
    assert.equal(result.error, 0, JSON.stringify(result));
    assert.deepEqual(result.pixel, [255, 0, 0, 255]);
    if (process.env.QUB3_SOFTWARE_WEBGL === '1') assert.match(result.renderer, /SwiftShader/i);
    console.log(JSON.stringify({ browser: browser.version(), ...result }));
  } finally {
    await browser.close();
  }
})().catch(error => {
  console.error(error);
  process.exitCode = 1;
});
