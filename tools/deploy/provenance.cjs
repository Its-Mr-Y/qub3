'use strict';
const { run, sha } = require('./common.cjs');
const { githubGet, requireGreenMain } = require('./github.cjs');
// Compare all executable sources, assets, native players, tests and CI/build tooling.
// Operational docs, retired desktop-launcher history and the separately deployed/sanitized
// Dockbot are not part of this game-server release. This is not an export allowlist.
function verificationPath(file) {
  return (
    /^(mmo|native|public|tests|test-support|tools|\.github\/workflows)\//.test(file) ||
    (!file.includes('/') && (/\.(?:c?js|json|ya?ml)$/.test(file) || /^\.prettier/.test(file)))
  );
}
function localSnapshot(repo, commit) {
  if (!/^[a-f0-9]{40}$/.test(commit)) throw Error('Invalid source commit');
  return run('git', ['ls-tree', '-rz', '--full-tree', commit], { cwd: repo, maxBuffer: 64 * 1024 * 1024 })
    .split('\0')
    .filter(Boolean)
    .map(line => {
      const m = /^(\d+) (\w+) ([a-f0-9]{40})\t(.+)$/.exec(line);
      if (!m) throw Error('Invalid source tree entry');
      return { path: m[4], mode: m[1], type: m[2], sha: m[3] };
    });
}
function snapshot(entries) {
  const rows = [],
    seen = new Set();
  for (const e of entries) {
    if (e.type === 'tree' || !verificationPath(e.path)) continue;
    if (e.type !== 'blob' || !/^100(?:644|755)$/.test(e.mode) || !/^[a-f0-9]{40}$/.test(e.sha) || seen.has(e.path))
      throw Error('Invalid verification entry: ' + e.path);
    seen.add(e.path);
    rows.push([e.path, e.mode, e.sha]);
  }
  return rows.sort(([a], [b]) => (a < b ? -1 : a > b ? 1 : 0));
}
function verifyExport(local, remote) {
  if (!remote || remote.truncated !== false || !Array.isArray(remote.tree)) throw Error('Incomplete public Git tree');
  const source = snapshot(local),
    published = snapshot(remote.tree);
  for (const f of [
    'server.js',
    'package.json',
    '.github/workflows/ci.yml',
    'tools/deploy/package.cjs',
    'test-support/run.cjs',
  ])
    if (!source.some(([name]) => name === f)) throw Error('Missing verification input: ' + f);
  if (JSON.stringify(source) !== JSON.stringify(published)) {
    const a = new Map(source.map(([p, ...v]) => [p, v.join(':')]));
    const b = new Map(published.map(([p, ...v]) => [p, v.join(':')]));
    const changed = [...new Set([...a.keys(), ...b.keys()])].filter(p => a.get(p) !== b.get(p));
    throw Error(
      'Public export differs from release sources: ' +
        changed.slice(0, 20).join(', ') +
        (changed.length > 20 ? ' …' : ''),
    );
  }
  return sha(Buffer.from(JSON.stringify(source)));
}
async function requireReleaseCI(repo, commit, token = process.env.GITHUB_TOKEN, request = fetch) {
  const get = githubGet(token, request);
  const ciCommit = (await get('git/ref/heads/main')).object?.sha;
  if (!/^[a-f0-9]{40}$/.test(ciCommit)) throw Error('Invalid public main');
  const verificationHash = verifyExport(localSnapshot(repo, commit), await get(`git/trees/${ciCommit}?recursive=1`));
  // Recheck the public head with CI, including changes during tree verification.
  const latest = await requireGreenMain(ciCommit, token, request);
  return { ciCommit, verificationHash, run: latest.html_url };
}
module.exports = { verificationPath, localSnapshot, verifyExport, requireReleaseCI };
