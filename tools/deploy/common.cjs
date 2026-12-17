'use strict';
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const { execFileSync } = require('node:child_process');
const TOP = new Set([
  'accounts.js',
  'approvals.js',
  'discord-login.cjs',
  'dockbot.js',
  'admin.js',
  'build.cjs',
  'fishvox.js',
  'guidance.js',
  'greenhouse-orbit.cjs',
  'milestones.js',
  'native-protocol.cjs',
  'monitor.js',
  'public/monitor-app.js',
  'progression.js',
  'trading.js',
  'racing.js',
  'server.js',
  'release-info.cjs',
  'shared.js',
  'store.js',
  'package.json',
  'pnpm-lock.yaml',
  'mmo/bio.js',
  'mmo/contracts.js',
  'mmo/db.js',
  'mmo/galaxy.js',
  'mmo/garden.js',
  'mmo/guilds.js',
  'mmo/healing-tree.js',
  'mmo/instances.js',
  'mmo/loot.js',
  'mmo/meta-events.js',
  'mmo/mmo-economy.js',
  'mmo/progression.js',
  'mmo/quests.js',
  'mmo/roles.js',
  'mmo/social-hub.js',
  'mmo/world-events.js',
  'mmo/wvw.js',
]);
const sha = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
const read = file => JSON.parse(fs.readFileSync(file, 'utf8'));
const write = (file, value) => fs.writeFileSync(file, JSON.stringify(value, null, 2) + '\n', { mode: 0o600 });
const run = (exe, args, options = {}) =>
  (execFileSync(exe, args, { encoding: 'utf8', timeout: 120000, ...options }) || '').trim();
const MONITOR_FILTER = '.filter(t => t.registered && !/^tester-\\d+$/i.test(t.label))';
// Exact committed legacy dashboard measured before this repair; no arbitrary missing-filter host is accepted.
const LEGACY_MONITOR_HASH = '7af59bdaa78410737a44ffe0407ffffbfe622dc510978d354256eaea15c2e226';
const monitorUpgradeAllowed = (hash, hasFilter) => hasFilter || hash === LEGACY_MONITOR_HASH;
const PROTECTED = ['site.js', 'testers.js', 'soon.html', 'steam.env', 'public/soon.html'];
function allowed(file) {
  return (
    typeof file === 'string' &&
    !PROTECTED.includes(file.toLowerCase()) &&
    !file
      .toLowerCase()
      .split('/')
      .some(p => ['downloads', 'steam.env', 'soon.html', 'site.js', 'testers.js'].includes(p)) &&
    !file.split('/').some(p => !p || p === '.' || p === '..' || p.startsWith('.')) &&
    !/[\\:\x00-\x1f]/.test(file) &&
    (TOP.has(file) || /^public\/[a-zA-Z0-9_./-]+\.(js|html|css|svg|png|jpg|jpeg|webp|wav|ogg|mp3|woff2?)$/.test(file))
  );
}
function safe(root, file) {
  if (file !== 'release.json' && !allowed(file)) throw Error('Not a runtime path: ' + file);
  root = path.resolve(root);
  const dest = path.resolve(root, file);
  if (!dest.startsWith(root + path.sep)) throw Error('Path escapes root');
  // Reject links in every existing component, including the root itself.
  for (let p = dest; ; p = path.dirname(p)) {
    const s = fs.lstatSync(p, { throwIfNoEntry: false });
    if (s?.isSymbolicLink()) throw Error('Symlink refused: ' + p);
    if (p === path.dirname(p)) break;
  }
  return dest;
}
function fileHash(file) {
  const stat = fs.lstatSync(file, { throwIfNoEntry: false });
  if (!stat) return null;
  if (!stat.isFile() || stat.isSymbolicLink()) throw Error('Expected regular file: ' + file);
  return sha(fs.readFileSync(file));
}
function validateManifest(m) {
  if (!/^[a-f0-9]{40}$/.test(m.commit) || !/^[a-f0-9]{10}$/.test(m.build)) throw Error('Invalid release identity');
  if (
    (m.ciCommit !== undefined || m.verificationHash !== undefined) &&
    (!/^[a-f0-9]{40}$/.test(m.ciCommit) || !/^[a-f0-9]{64}$/.test(m.verificationHash))
  )
    throw Error('Invalid release provenance');
  for (const f of TOP) if (!m.files?.[f]) throw Error('Missing runtime file: ' + f);
  for (const f of ['public/index.html', 'public/_client.js']) if (!m.files?.[f]) throw Error('Missing client: ' + f);
  for (const [f, hash] of Object.entries(m.files)) {
    if (!allowed(f) || !/^[a-f0-9]{64}$/.test(hash)) throw Error('Invalid staged file: ' + f);
  }
}
function manifest(stage) {
  const m = read(safe(stage, 'release.json'));
  validateManifest(m);
  for (const [f, hash] of Object.entries(m.files)) {
    if (fileHash(safe(stage, f)) !== hash) throw Error('Invalid staged file: ' + f);
  }
  if (!fs.readFileSync(safe(stage, 'public/monitor-app.js'), 'utf8').includes(MONITOR_FILTER))
    throw Error('Staged tester filter is missing');
  const html = fs.readFileSync(safe(stage, 'public/index.html'), 'utf8');
  if (
    !html.includes(`const BUILD='${m.build}'`) ||
    html.includes('window.__q3=') ||
    !html.includes('const ALLOW_WEBGPU = false;')
  )
    throw Error('Not the expected production client');
  return m;
}
function tree(root) {
  const result = {};
  function walk(dir) {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      const file = path.join(dir, e.name);
      if (e.isSymbolicLink()) throw Error('Protected tree contains symlink: ' + file);
      if (e.isDirectory()) walk(file);
      else result[path.relative(root, file)] = fileHash(file);
    }
  }
  walk(root);
  return result;
}
function same(a, b, label) {
  const normalized = x => JSON.stringify(Object.entries(x).sort(([a], [b]) => a.localeCompare(b)));
  if (normalized(a) !== normalized(b)) throw Error(label);
}
module.exports = {
  TOP,
  PROTECTED,
  MONITOR_FILTER,
  LEGACY_MONITOR_HASH,
  monitorUpgradeAllowed,
  sha,
  read,
  write,
  run,
  allowed,
  safe,
  fileHash,
  validateManifest,
  manifest,
  tree,
  same,
};
