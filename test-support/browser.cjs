const fs = require('node:fs'),
  path = require('node:path');
const search = [
  path.resolve(__dirname, '..'),
  path.dirname(process.execPath),
  path.dirname(path.dirname(process.execPath)),
];
const { chromium } = require(require.resolve('playwright', { paths: search }));
const configured = process.env.CHROME_PATH;
if (configured && !fs.existsSync(configured)) throw Error('CHROME_PATH does not exist: ' + configured);
const installed = process.platform === 'win32' ? 'C:/Program Files/Google/Chrome/Application/chrome.exe' : undefined;
// Use the full pinned Chromium on GPU-less runners as well as local validation.
// An undefined executable selects Playwright's separate headless-shell build.
const browserExecutable = configured || (installed && fs.existsSync(installed) ? installed : chromium.executablePath());
// CI has no hardware GPU. Opt in only for disposable tests of this repository's
// trusted content; keep normal developer/browser launches on their native GPU.
function launchBrowser(options = {}) {
  const software = process.env.QUB3_SOFTWARE_WEBGL === '1';
  return chromium.launch({
    ...options,
    args: [
      ...(options.args || []),
      ...(software ? ['--use-gl=angle', '--use-angle=swiftshader-webgl', '--enable-unsafe-swiftshader'] : []),
    ],
  });
}
// Gameplay fixtures need a responsive simulation on CPU-only runners. Dedicated
// renderer/quality-matrix suites keep their explicit high/low settings.
function fixtureGraphics(settings) {
  return process.env.QUB3_SOFTWARE_WEBGL === '1'
    ? { ...settings, preset: 'low', quality: 'low', scale: 0.5, aa: false }
    : settings;
}
module.exports = { chromium, launchBrowser, browserExecutable, fixtureGraphics };
