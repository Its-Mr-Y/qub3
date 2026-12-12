#!/usr/bin/env node
'use strict';
// Offline-only verification. Pinned hashes live in code, not in mutable metadata.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const base = path.resolve(__dirname, '..');
const upstream = {
  chakra: 'https://raw.githubusercontent.com/google/fonts/4febb7aee8aa924ee197e5d6e47365ea4bbb1426/ofl/chakrapetch/',
  oxanium: 'https://raw.githubusercontent.com/sevmeyer/oxanium/a8f39e0c71186190027a093e9001459410192d1e/',
};
const entries = [
  [
    'Unity/Assets/Resources/Cockpit/ChakraPetch-Regular.ttf',
    '98fcd638baa5c81ff0316b7538ce330ee3b23b1302726de3526d5933a8ecf986',
    upstream.chakra + 'ChakraPetch-Regular.ttf',
  ],
  [
    'Unity/Assets/Resources/Cockpit/ChakraPetch-Medium.ttf',
    'd480f4f97405fac3600652e2e14fd0b14339031c0af4da11582994878f04d919',
    upstream.chakra + 'ChakraPetch-Medium.ttf',
  ],
  [
    'Unity/Assets/Resources/Cockpit/ChakraPetch-SemiBold.ttf',
    '45264de3204ddbd5fb3e14a2402acd5c630d16650ae5fc221d2c52da46a6734b',
    upstream.chakra + 'ChakraPetch-SemiBold.ttf',
  ],
  [
    'Unity/Assets/Resources/Cockpit/Oxanium-SemiBold.ttf',
    'e2d77ec4ee67b0152166adf5d6393360550a012c2066e0d4589053e14a733cdc',
    upstream.oxanium + 'fonts/ttf/Oxanium-SemiBold.ttf',
  ],
  [
    'Unity/Assets/Resources/Cockpit/Oxanium-ExtraBold.ttf',
    'ee2b56aa6a69d113c7bdf4cdf297bd752869674210860ce166b0b10fe0c926c6',
    upstream.oxanium + 'fonts/ttf/Oxanium-ExtraBold.ttf',
  ],
  [
    'Unity/Assets/StreamingAssets/FontLicenses/ChakraPetch-OFL.txt',
    '13831d02389d917d22fcfa6c79f98f8acbf61d230add0e73a4d4dc5f3bfb9e56',
    upstream.chakra + 'OFL.txt',
  ],
  [
    'Unity/Assets/StreamingAssets/FontLicenses/Oxanium-OFL.txt',
    'fe17c0f2581d71b4e1ea7e636e7f4877c29223e11bb1dd1a871e8c3f2a86336b',
    upstream.oxanium + 'OFL.txt',
  ],
];
function verify(root = base) {
  const manifest = JSON.parse(fs.readFileSync(path.join(root, 'fixtures/font-provenance.json'), 'utf8'));
  if (JSON.stringify(manifest.files) !== JSON.stringify(entries.map(([file, sha256, url]) => ({ file, sha256, url }))))
    throw Error('provenance.json does not match frozen upstream pins');
  for (const [file, expected] of entries) {
    const bytes = fs.readFileSync(path.join(root, file));
    const actual = crypto.createHash('sha256').update(bytes).digest('hex');
    if (actual !== expected) throw Error(`${file}: SHA256 mismatch, expected ${expected}, got ${actual}`);
    if (file.endsWith('OFL.txt')) {
      const text = bytes.toString('utf8');
      if (!text.includes('SIL OPEN FONT LICENSE Version 1.1') || !text.includes('Copyright '))
        throw Error(`${file}: missing OFL text or copyright`);
    }
  }
  return entries.length;
}
if (require.main === module) {
  try {
    console.log(
      `verified ${verify(process.argv[2] ? path.resolve(process.argv[2]) : base)} pinned upstream files (offline)`,
    );
  } catch (e) {
    console.error(e.message);
    process.exitCode = 1;
  }
}
module.exports = { verify, entries };
