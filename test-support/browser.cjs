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
const browserExecutable = configured || (installed && fs.existsSync(installed) ? installed : undefined);
module.exports = { chromium, browserExecutable };
