#!/usr/bin/env node
'use strict';
// Fail-closed Unity asset metadata verification. Neither repairs nor runs Unity.
const fs = require('node:fs');
const path = require('node:path');
const cp = require('node:child_process');
const { TextDecoder } = require('node:util');
const ASSETS = 'native/Unity/Assets';
const decoder = new TextDecoder('utf-8', { fatal: true });
const guidPattern = /^guid: ([0-9a-f]{32})$/;
const versionPattern = /^fileFormatVersion: 2$/;
function workingTree(repo) {
  const root = path.join(repo, ASSETS);
  // Check the root itself and each directory leading to it before readdir follows any link.
  // A linked Assets (or native/Unity) must not substitute metadata from another tree.
  let current = repo;
  for (const component of ['native', 'Unity', 'Assets']) {
    current = path.join(current, component);
    const relative = path.relative(repo, current).split(path.sep).join('/');
    const entry = fs.lstatSync(current);
    if (entry.isSymbolicLink()) throw Error('Symlink in Unity Assets path: ' + relative);
    if (!entry.isDirectory()) throw Error('Unity Assets path is not a directory: ' + relative);
    const real = fs.realpathSync(current);
    const fromRepo = path.relative(repo, real);
    if (fromRepo === '..' || fromRepo.startsWith('..' + path.sep) || path.isAbsolute(fromRepo))
      throw Error('Unity Assets path escapes repository: ' + relative);
  }
  const rows = [];
  function walk(dir) {
    for (const ent of fs.readdirSync(dir, { withFileTypes: true }).sort((a, b) => a.name.localeCompare(b.name))) {
      const file = path.join(dir, ent.name);
      if (ent.isSymbolicLink()) throw Error('Symlink in Unity Assets: ' + path.relative(repo, file));
      if (ent.isDirectory()) walk(file);
      else if (ent.isFile() && ent.name.endsWith('.meta'))
        rows.push([path.relative(repo, file).split(path.sep).join('/'), fs.readFileSync(file)]);
    }
  }
  walk(root);
  return rows;
}
function gitTree(repo, commit) {
  if (!/^[0-9a-f]{40}$/.test(commit)) throw Error('Commit must be an explicit full lowercase 40-hex SHA');
  const git = (...args) => cp.execFileSync('git', ['-C', repo, ...args], { maxBuffer: 32 * 1024 * 1024 });
  const resolved = git('rev-parse', '--verify', `${commit}^{commit}`).toString('ascii').trim();
  if (resolved !== commit) throw Error('Explicit commit did not resolve to itself');
  const listing = git('ls-tree', '-rz', commit, ASSETS).toString('utf8').split('\0').filter(Boolean);
  const refs = listing
    .map(entry => {
      const tab = entry.indexOf('\t');
      if (tab < 0) throw Error('Malformed Git tree listing');
      const [mode, kind, oid] = entry.slice(0, tab).split(' ');
      const file = entry.slice(tab + 1);
      if (file.endsWith('.meta')) {
        if (mode !== '100644' && mode !== '100755') throw Error('Metadata must be a regular Git blob: ' + file);
        if (kind !== 'blob' || !/^[0-9a-f]{40}$/.test(oid)) throw Error('Malformed metadata Git blob: ' + file);
        return [file, oid];
      }
      return null;
    })
    .filter(Boolean);
  const proc = cp.spawnSync('git', ['-C', repo, 'cat-file', '--batch'], {
    input: refs.map(([, oid]) => oid + '\n').join(''),
    maxBuffer: 64 * 1024 * 1024,
  });
  if (proc.status !== 0 || proc.error) throw Error('Unable to read selected Git metadata blobs');
  const rows = [];
  let offset = 0;
  for (const [file, oid] of refs) {
    const end = proc.stdout.indexOf(10, offset);
    if (end < 0) throw Error('Truncated Git metadata header');
    const header = proc.stdout.subarray(offset, end).toString('ascii').split(' ');
    if (header[0] !== oid || header[1] !== 'blob' || !/^[0-9]+$/.test(header[2]))
      throw Error('Git metadata blob mismatch');
    const size = Number(header[2]);
    if (!Number.isSafeInteger(size)) throw Error('Metadata blob size invalid: ' + file);
    const start = end + 1;
    if (proc.stdout[start + size] !== 10) throw Error('Truncated Git metadata blob: ' + file);
    rows.push([file, proc.stdout.subarray(start, start + size)]);
    offset = start + size + 1;
  }
  if (offset !== proc.stdout.length) throw Error('Unexpected trailing Git metadata bytes');
  return rows;
}
function validate(rows, mode, commit = null) {
  const findings = [],
    owners = new Map();
  if (!rows.length) findings.push({ kind: 'no-metadata', paths: [ASSETS] });
  for (const [file, data] of rows) {
    let text;
    try {
      text = decoder.decode(data);
    } catch {
      findings.push({ kind: 'invalid-utf8', paths: [file] });
      continue;
    }
    const lines = text.split(/\r?\n/);
    const versions = lines.filter(line => line.startsWith('fileFormatVersion:'));
    const guids = lines.filter(line => line.startsWith('guid:'));
    if (!versionPattern.test(lines[0] || '') || versions.length !== 1)
      findings.push({ kind: versions.length > 1 ? 'duplicate-format-field' : 'invalid-format', paths: [file] });
    if (!guids.length) {
      findings.push({ kind: 'missing-guid', paths: [file] });
      continue;
    }
    if (guids.length !== 1) {
      findings.push({ kind: 'duplicate-guid-field', paths: [file] });
      continue;
    }
    if (lines[1] !== guids[0] || !guidPattern.test(guids[0])) {
      findings.push({ kind: 'invalid-guid', paths: [file] });
      continue;
    }
    const guid = guidPattern.exec(guids[0])[1];
    if (!owners.has(guid)) owners.set(guid, []);
    owners.get(guid).push(file);
  }
  for (const paths of owners.values())
    if (paths.length > 1) findings.push({ kind: 'duplicate-guid', paths: paths.sort() });
  findings.sort((a, b) => a.paths[0].localeCompare(b.paths[0]) || a.kind.localeCompare(b.kind));
  return { schema: 'qub3-unity-metadata-v1', mode, commit, checked: rows.length, ok: findings.length === 0, findings };
}
function scan(repo, commit = null) {
  const root = fs.realpathSync(path.resolve(repo));
  return validate(
    commit == null ? workingTree(root) : gitTree(root, commit),
    commit == null ? 'working-tree' : 'commit',
    commit,
  );
}
function parse(args) {
  let repo = path.resolve(__dirname, '../..'),
    commit = null,
    repoExplicit = false;
  for (let i = 0; i < args.length; i++) {
    const key = args[i],
      value = args[++i];
    if (!['--repo', '--commit'].includes(key) || !value || value.startsWith('--'))
      throw Error('Usage: verify-unity-metadata.cjs [--repo DIR] [--commit FULL_SHA]');
    if (key === '--repo') {
      if (repoExplicit) throw Error('Repeated --repo');
      repo = value;
      repoExplicit = true;
    } else {
      if (commit !== null) throw Error('Repeated --commit');
      commit = value;
    }
  }
  if (commit !== null && !repoExplicit)
    throw Error('Commit mode requires explicit --repo; no implicit repository fallback');
  return { repo, commit };
}
if (require.main === module) {
  try {
    const { repo, commit } = parse(process.argv.slice(2));
    const result = scan(repo, commit);
    console.log(JSON.stringify(result, null, 2));
    process.exitCode = result.ok ? 0 : 1;
  } catch (error) {
    console.error(JSON.stringify({ schema: 'qub3-unity-metadata-v1', ok: false, setupError: error.message }));
    process.exitCode = 2;
  }
}
module.exports = { scan, validate, parse };
