// Fail early when a test runner cannot render WebGL 2, before running the game suites.
const assert = require('node:assert/strict');
const { launchBrowser, browserExecutable } = require('./browser.cjs');

async function checkWindowsPointerLock(page) {
  const session = await page.context().newCDPSession(page);
  const { frameTree } = await session.send('Page.getFrameTree');
  const { executionContextId } = await session.send('Page.createIsolatedWorld', { frameId: frameTree.frame.id });
  // The isolated world shares Chromium's document but has its original DOM prototypes.
  async function assertNativeCursorFree() {
    const { result } = await session.send('Runtime.evaluate', {
      contextId: executionContextId,
      expression: `document.pointerLockElement === null && Function.prototype.toString.call(
        Object.getOwnPropertyDescriptor(Document.prototype, 'pointerLockElement').get).includes('[native code]')`,
    });
    assert.equal(result.value, true, 'Chromium must keep native pointer lock released');
  }
  await assertNativeCursorFree();
  await page.mouse.click(20, 20);
  await page.evaluate(async () => {
    if (Function.prototype.toString.call(document.body.requestPointerLock).includes('[native code]'))
      throw Error('Windows pointer-lock guard is missing; refusing to capture the desktop cursor');
    window.lockChanges = [];
    document.addEventListener('pointerlockchange', () =>
      window.lockChanges.push(document.pointerLockElement === document.body),
    );
    document.addEventListener('mousemove', event => {
      if (document.pointerLockElement) window.lockedMovement = [event.movementX, event.movementY];
    });
    await document.body.requestPointerLock();
  });
  await page.waitForFunction(() => window.lockChanges.length > 0);
  assert.deepEqual(await page.evaluate(() => window.lockChanges), [true]);
  await assertNativeCursorFree();
  await page.mouse.move(33, 37);
  assert.deepEqual(await page.evaluate(() => window.lockedMovement), [13, 17]);
  for (const [width, height] of [
    [960, 540],
    [1280, 800],
    [800, 600],
  ]) {
    await page.setViewportSize({ width, height });
    assert.ok(await page.evaluate(() => document.pointerLockElement === document.body));
    await assertNativeCursorFree();
  }
  await page.evaluate(() => document.exitPointerLock());
  await page.waitForFunction(() => window.lockChanges.length > 1);
  assert.deepEqual(await page.evaluate(() => window.lockChanges), [true, false]);
  assert.equal(await page.evaluate(() => document.pointerLockElement), null);
  await assertNativeCursorFree();
  // Replacing a document removes its listeners, including the test's Escape handler.
  await page.setContent('<button>Capture</button>');
  await page.evaluate(() => {
    document.querySelector('button').onclick = () => document.body.requestPointerLock();
  });
  for (let i = 0; i < 2; i++) {
    await page.getByRole('button').click();
    await page.waitForFunction(() => document.pointerLockElement === document.body);
    await assertNativeCursorFree();
    await page.keyboard.press('Escape');
    await page.waitForFunction(() => document.pointerLockElement === null);
  }
  await session.detach();
}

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
    if (process.platform === 'win32') await checkWindowsPointerLock(page);
    console.log(JSON.stringify({ browser: browser.version(), ...result }));
  } finally {
    await browser.close();
  }
})().catch(error => {
  console.error(error);
  process.exitCode = 1;
});
