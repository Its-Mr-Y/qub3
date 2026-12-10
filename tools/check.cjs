#!/usr/bin/env node
// Repository checks: Prettier formatting, and generated client files that match their sources.
//   pnpm check                       every file (CI, and before opening a pull request)
//   node tools/check.cjs --staged    only what is staged; the pre-commit hook runs this
// Fix what it reports. Do not skip the hook with --no-verify.
'use strict';
const { execFileSync, spawnSync } = require('node:child_process');
const crypto = require('node:crypto'),
  fs = require('node:fs'),
  path = require('node:path');

const root = path.join(__dirname, '..'),
  staged = process.argv.includes('--staged');
// written by build.cjs; never edit by hand
const GENERATED = ['public/_client.js', 'public/index.html'];
// what build.cjs reads; changing any of these changes the generated files
const BUILD_INPUT =
  /^(build\.cjs|shared\.js|fishvox\.js|guidance\.js|package\.json|pnpm-lock\.yaml|public\/_[^/]+\.(js|html))$/;
const FORMATTED = /\.(js|cjs|css)$/;

const git = (...args) => execFileSync('git', args, { cwd: root, encoding: 'utf8' });
const hash = f => {
  try {
    return crypto
      .createHash('sha1')
      .update(fs.readFileSync(path.join(root, f)))
      .digest('hex');
  } catch (e) {
    return 'missing';
  }
};
let failed = false;
const fail = msg => {
  failed = true;
  console.error('\n' + msg);
};

// files to look at: staged additions and modifications, or everything Prettier covers
const files = staged
  ? git('diff', '--cached', '--name-only', '--diff-filter=ACMR', '-z').split('\0').filter(Boolean)
  : null;

// These checks read the working tree. Refuse relevant index/worktree differences
// before rebuilding anything, rather than approving bytes that will not be committed.
const changes = staged ? git('diff', '--cached', '--name-only', '-z').split('\0').filter(Boolean) : [];
const checkBuild = !staged || changes.some(f => BUILD_INPUT.test(f) || GENERATED.includes(f));
if (staged) {
  const unstaged = git('diff', '--name-only', '-z').split('\0').filter(Boolean);
  const conflicts = unstaged.filter(
    f =>
      (files.includes(f) && FORMATTED.test(f)) ||
      (checkBuild && (BUILD_INPUT.test(f) || GENERATED.includes(f))) ||
      /^\.prettier/.test(f) ||
      f === 'tools/check.cjs',
  );
  if (conflicts.length) {
    console.error(
      'check: FAILED: staged checks require matching index and working-tree contents for:\n' +
        conflicts.join('\n') +
        '\nStage the intended complete files or set the other edits aside, then retry. No files were rebuilt.',
    );
    process.exit(1);
  }
}

// 1. formatting (Prettier skips paths listed in .prettierignore, such as the generated files)
const prettier = path.join(root, 'node_modules', 'prettier', 'bin', 'prettier.cjs');
if (!fs.existsSync(prettier)) {
  fail('Prettier is not installed. Run: pnpm install --frozen-lockfile');
} else {
  const targets = staged ? files.filter(f => FORMATTED.test(f)) : ['**/*.{js,cjs,css}'];
  for (let i = 0; i < targets.length; i += 100) {
    const r = spawnSync(
      process.execPath,
      [prettier, '--check', '--ignore-unknown', '--log-level=warn', ...targets.slice(i, i + 100)],
      { cwd: root, encoding: 'utf8' },
    );
    if (r.status !== 0) {
      fail(
        'Formatting: these files do not match the Prettier style:\n' +
          (r.stdout + r.stderr).trim() +
          '\nRun `pnpm format`, review, and stage the result.',
      );
      break;
    }
  }
}

// 2. generated client: rebuild and compare (staged mode: only when the commit touches the build)
if (checkBuild) {
  const before = GENERATED.map(hash);
  const r = spawnSync(process.execPath, ['--no-deprecation', 'build.cjs'], { cwd: root, encoding: 'utf8' });
  if (r.status !== 0) {
    fail('Build failed (node build.cjs):\n' + (r.stdout + r.stderr).trim());
  } else if (GENERATED.some((f, i) => hash(f) !== before[i])) {
    fail(
      `Build output was out of date with its sources and has now been rebuilt (${r.stdout.trim()}).\n` +
        'Edit the source fragments, never public/_client.js or public/index.html directly.\n' +
        'Review and stage the rebuilt files: git add ' +
        GENERATED.join(' '),
    );
  } else if (staged) {
    // the working tree is fresh; the staged copies must be too
    const unstaged = git('diff', '--name-only', '--', ...GENERATED).trim();
    if (unstaged)
      fail(
        'The staged build output differs from a fresh build. Stage the rebuilt files: git add ' + GENERATED.join(' '),
      );
  }
}

if (failed) {
  console.error('\ncheck: FAILED');
  process.exit(1);
}
console.log('check: ok' + (staged ? ' (staged files)' : ''));
