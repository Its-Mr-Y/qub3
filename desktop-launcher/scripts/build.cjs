'use strict';

// Keep Windows resource editing (icon/version info), but build unsigned by default.
process.env.CSC_IDENTITY_AUTO_DISCOVERY = 'false';
const { build, Platform, Arch } = require('electron-builder');
const fs = require('node:fs');
const path = require('node:path');
const target = process.argv[2];
if (!['nsis', 'zip', 'steam-playtest'].includes(target)) throw new Error('Expected nsis, zip, or steam-playtest');
const config = {
  // electron-builder loads package.json itself; pass only overrides so arrays
  // such as extraFiles are not merged twice and copied concurrently.
  extraMetadata: { qub3Distribution: target },
  ...(target === 'zip'
    ? {
        // ZIPs have no installer update lifecycle. Keep their artifacts separate.
        directories: { output: 'dist/zip' },
        publish: null,
        win: { artifactName: 'QUB3-${version}-win-x64.zip' },
      }
    : {}),
  ...(target === 'steam-playtest' ? { directories: { output: 'dist/steam-playtest' }, publish: null } : {}),
};
const packageTarget = target === 'steam-playtest' ? 'dir' : target;
build({ targets: Platform.WINDOWS.createTarget([packageTarget], Arch.x64), config, publish: 'never' })
  .then(() => {
    if (target === 'nsis') {
      const root = path.resolve(__dirname, '..');
      fs.copyFileSync(path.join(root, 'launcher/news.json'), path.join(root, 'dist/launcher-news.yml'));
    }
  })
  .catch(error => {
    console.error(error);
    process.exitCode = 1;
    process.on('exit', () => {
      process.exitCode = 1;
    });
  });
