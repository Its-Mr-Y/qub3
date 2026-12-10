#!/usr/bin/env node
// Points git at the repository's hooks in .githooks/. `pnpm install` runs this (the "prepare" script).
// It does nothing outside a git checkout (for example an installed copy on a server), and it leaves a
// different core.hooksPath that someone set on purpose alone.
'use strict';
const { execFileSync } = require('node:child_process');
const path = require('node:path');

const root = path.join(__dirname, '..');
const git = (...args) =>
  execFileSync('git', args, { cwd: root, encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).trim();
const same = (a, b) => {
  const n = p => path.resolve(p).toLowerCase();
  return process.platform === 'win32' ? n(a) === n(b) : path.resolve(a) === path.resolve(b);
};

function main() {
  let top;
  try {
    top = git('rev-parse', '--show-toplevel');
  } catch (e) {
    return; // no git, or not a checkout
  }
  if (!same(top, root)) return; // this folder sits inside some other repository
  let current = '';
  try {
    current = git('config', '--get', 'core.hooksPath');
  } catch (e) {} // not set
  if (current === '.githooks') return;
  if (current) {
    console.warn(
      `install-hooks: core.hooksPath is already "${current}"; leaving it. The repository hooks are in .githooks/.`,
    );
    return;
  }
  git('config', 'core.hooksPath', '.githooks');
  console.log(
    'install-hooks: git now runs the repository hooks in .githooks/ (pre-commit: node tools/check.cjs --staged)',
  );
}
main();
