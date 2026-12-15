const fs = require('node:fs'),
  path = require('node:path');
const search = [
  path.resolve(__dirname, '..'),
  path.dirname(process.execPath),
  path.dirname(path.dirname(process.execPath)),
];
const { chromium } = require(require.resolve('playwright', { paths: search }));
// The Windows headless shell keeps pointer lock inside the virtual browser.
// Full Chrome can clip the real desktop cursor even when launched headless.
const windows = process.platform === 'win32';
const configured = windows ? undefined : process.env.CHROME_PATH;
if (configured && !fs.existsSync(configured)) throw Error('CHROME_PATH does not exist: ' + configured);
const browserExecutable = windows ? undefined : configured || chromium.executablePath();
// CI has no hardware GPU. Opt in only for disposable tests of this repository's
// trusted content; keep normal developer/browser launches on their native GPU.
function launchBrowser(options = {}) {
  const software = process.env.QUB3_SOFTWARE_WEBGL === '1';
  return chromium.launch({
    ...options,
    ...(windows ? { headless: true, channel: undefined, executablePath: undefined } : {}),
    args: [
      ...(windows && !software ? ['--enable-gpu'] : []),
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
