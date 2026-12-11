const fs = require('node:fs'),
  path = require('node:path');
const search = [
  path.resolve(__dirname, '..'),
  path.dirname(process.execPath),
  path.dirname(path.dirname(process.execPath)),
];
const { chromium } = require(require.resolve('playwright', { paths: search }));
const { guardWindowsPointerLock } = require('./windows-pointer-lock.cjs');
// Even headless shell clips the Windows desktop when a locked viewport resizes.
const windows = process.platform === 'win32';
const configured = windows ? undefined : process.env.CHROME_PATH;
if (configured && !fs.existsSync(configured)) throw Error('CHROME_PATH does not exist: ' + configured);
const browserExecutable = windows ? undefined : configured || chromium.executablePath();
// CI has no hardware GPU. Opt in only for disposable tests of this repository's
// trusted content; keep normal developer/browser launches on their native GPU.
async function launchBrowser(options = {}) {
  const software = process.env.QUB3_SOFTWARE_WEBGL === '1';
  const browser = await chromium.launch({
    ...options,
    ...(windows ? { headless: true, channel: undefined, executablePath: undefined } : {}),
    args: [
      ...(windows && !software ? ['--enable-gpu'] : []),
      ...(options.args || []),
      ...(software ? ['--use-gl=angle', '--use-angle=swiftshader-webgl', '--enable-unsafe-swiftshader'] : []),
    ],
  });
  return windows ? guardWindowsPointerLock(browser) : browser;
}
// Gameplay fixtures need a responsive simulation on CPU-only runners. Dedicated
// renderer/quality-matrix suites keep their explicit high/low settings.
function fixtureGraphics(settings) {
  return process.env.QUB3_SOFTWARE_WEBGL === '1'
    ? { ...settings, preset: 'low', quality: 'low', scale: 0.5, aa: false }
    : settings;
}
module.exports = {
  chromium: windows ? { launch: launchBrowser } : chromium,
  launchBrowser,
  browserExecutable,
  fixtureGraphics,
};
