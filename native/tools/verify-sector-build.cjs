#!/usr/bin/env node
'use strict';

// Compile only. Never starts Unity, a player, an importer, or a server.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const { spawnSync } = require('node:child_process');
const metadata = require('./verify-unity-metadata.cjs');

const PIN = '6000.0.62f1';
const REVISION = 'f99f05b3e950';
const PACKAGES = {
  'com.unity.inputsystem': '1.11.2',
  'com.unity.nuget.newtonsoft-json': '3.2.1',
};
const SECTOR_SOURCES = [
  'Core/SectorWorldBudget.cs',
  'Core/SectorVoxelEdits.cs',
  'Runtime/SectorView.cs',
  'Runtime/NativeSectorSmoke.cs',
  'Runtime/SectorVoxelMeshBuilder.cs',
  'Runtime/SectorClouds.cs',
  'Runtime/SectorGateVisual.cs',
  'Runtime/SectorSky.cs',
  'Runtime/SectorRiskPanel.cs',
  'Runtime/SectorActorVisual.cs',
  'Runtime/SectorNavigation.cs',
  'Runtime/SectorLoadingOverlay.cs',
  'Runtime/NativeSectorMetrics.cs',
  'Editor/SectorSkyImport.cs',
  'Editor/SectorLifecycleChecks.cs',
].map(p => `native/Unity/Assets/QUB3/${p}`);
const HELP = `Usage: node native/tools/verify-sector-build.cjs
  --output DIR          New/empty evidence directory OUTSIDE the checkout
  --unity-editor FILE   Installed Unity ${PIN} executable (read, never run)
  --dotnet FILE         .NET host executable (compiler host, NOT target profile)
  --library DIR         Already-imported Unity Library (read-only)
  [--overlay DIR]       Proposal root containing existing native/Unity/Assets/QUB3/Core/*.cs replacements
  [--repo DIR]          Checkout to verify (default: this script's checkout)
  [--runtime-rsp FILE]  Explicit real Linux player Assembly-CSharp.rsp
  [--editor-rsp FILE]   Explicit real Editor-context Assembly-CSharp.rsp
  [--editor-tools-rsp FILE] Real Assembly-CSharp-Editor.rsp
  [--editor-module-reference FILE] Explicit ImageConversion/ScreenCapture Editor module, repeatable
  [--require-source FILE] Additional repo-relative required source, repeatable

All available Assets/**/*.cs compile, including new/untracked helpers. Missing
assigned sector modules fail completeness, but do not suppress compiler diagnostics.
Runtime: C#9 + Unity's real .NET Standard 2.1 Linux Mono player references.
Editor-context runtime and Editor tools compile separately with real Editor refs.
All Assets/**/*.meta are checked for format, GUID syntax and global uniqueness before compilation.
No restore, generated Unity stubs, source changes, golden refresh or Unity launch.
Exit 0 = all three compiles pass, all sources present, inputs unchanged.
Exit 1 = compiler/completeness/fingerprint failure. Exit 2 = setup unsupported.
Standalone compilation is NOT player/runtime/Windows/shader acceptance.
`;

function fail(message) {
  throw new Error(message);
}
function sha(data) {
  return crypto.createHash('sha256').update(data).digest('hex');
}
function slash(p) {
  return p.split(path.sep).join('/');
}
function inside(parent, child) {
  const rel = path.relative(parent, child);
  return rel === '' || (!rel.startsWith(`..${path.sep}`) && rel !== '..' && !path.isAbsolute(rel));
}
function real(p) {
  return fs.realpathSync(path.resolve(p));
}
function walk(dir) {
  if (!fs.existsSync(dir)) return [];
  return fs
    .readdirSync(dir, { withFileTypes: true })
    .sort((a, b) => a.name.localeCompare(b.name))
    .flatMap(e => {
      const p = path.join(dir, e.name);
      if (e.isSymbolicLink()) fail(`Symlink in source/reference discovery: ${p}`);
      return e.isDirectory() ? walk(p) : e.isFile() ? [p] : [];
    });
}
function parseArgs(args) {
  const options = { repo: path.resolve(__dirname, '../..'), requireSource: [], editorModuleReference: [] };
  const names = {
    '--output': 'output',
    '--repo': 'repo',
    '--unity-editor': 'unityEditor',
    '--dotnet': 'dotnet',
    '--library': 'library',
    '--overlay': 'overlay',
    '--runtime-rsp': 'runtimeRsp',
    '--editor-rsp': 'editorRsp',
    '--editor-tools-rsp': 'editorToolsRsp',
  };
  for (let i = 0; i < args.length; i++) {
    const key = args[i];
    if (key === '--help' || key === '-h') {
      options.help = true;
      continue;
    }
    if (!['--require-source', '--editor-module-reference'].includes(key) && !names[key]) fail(`Unknown option: ${key}`);
    const value = args[++i];
    if (!value || value.startsWith('--')) fail(`Missing value for ${key}`);
    if (key === '--require-source') options.requireSource.push(value);
    else if (key === '--editor-module-reference') options.editorModuleReference.push(value);
    else if (Object.hasOwn(options, names[key]) && key !== '--repo') fail(`Repeated option: ${key}`);
    else options[names[key]] = value;
  }
  return options;
}
// Read PE/CLI structure only; never load or execute a plugin. A corrupt managed
// directory must not be mistaken for an unmanaged plugin and silently omitted.
function classifyPe(data, label = 'PE input') {
  const bad = message => fail(`${label}: malformed/unsupported PE: ${message}`);
  const need = (offset, size) => {
    if (
      !Number.isSafeInteger(offset) ||
      !Number.isSafeInteger(size) ||
      offset < 0 ||
      size < 0 ||
      offset + size > data.length
    )
      bad('truncated structure');
  };
  need(0, 64);
  if (data.toString('ascii', 0, 2) !== 'MZ') bad('DOS signature');
  const pe = data.readUInt32LE(60);
  if (pe < 64) bad('PE offset');
  need(pe, 24);
  if (data.readUInt32LE(pe) !== 0x4550) bad('PE signature');
  const machine = data.readUInt16LE(pe + 4),
    sections = data.readUInt16LE(pe + 6);
  const optionalSize = data.readUInt16LE(pe + 20),
    characteristics = data.readUInt16LE(pe + 22);
  const optional = pe + 24;
  need(optional, optionalSize);
  if (!sections || sections > 96 || optionalSize < 2) bad('COFF header');
  const magic = data.readUInt16LE(optional);
  const directoryOffset = magic === 0x20b ? 112 : magic === 0x10b ? 96 : 0;
  if (
    !directoryOffset ||
    optionalSize < directoryOffset ||
    ![0x14c, 0x8664, 0xaa64].includes(machine) ||
    (machine === 0x14c ? magic !== 0x10b : magic !== 0x20b)
  )
    bad('machine/optional header');
  const count = data.readUInt32LE(optional + directoryOffset - 4);
  if (count < 15 || count > 16 || optionalSize < directoryOffset + count * 8) bad('data directories');
  const headers = data.readUInt32LE(optional + 60),
    sectionTable = optional + optionalSize;
  need(sectionTable, sections * 40);
  if (headers < sectionTable + sections * 40 || headers > data.length) bad('header extent');
  const ranges = [];
  for (let i = 0; i < sections; i++) {
    const at = sectionTable + i * 40,
      rva = data.readUInt32LE(at + 12);
    const size = data.readUInt32LE(at + 16),
      raw = data.readUInt32LE(at + 20);
    if (size) {
      need(raw, size);
      if (raw < headers) bad('section overlaps headers');
    }
    ranges.push({ rva, size, raw });
  }
  const locate = (rva, size) => {
    if (!rva || !size || rva + size > 0x100000000) bad('empty/overflowing RVA');
    const matches = ranges.filter(r => rva >= r.rva && rva + size <= r.rva + r.size);
    if (matches.length !== 1) bad('unmapped/ambiguous RVA');
    return matches[0].raw + rva - matches[0].rva;
  };
  const cli = optional + directoryOffset + 14 * 8;
  const cliRva = data.readUInt32LE(cli),
    cliSize = data.readUInt32LE(cli + 4);
  const result = { machine, format: magic === 0x20b ? 'PE32+' : 'PE32', characteristics, cliRva, cliSize };
  if (!cliRva && !cliSize) return { ...result, kind: 'native' };
  if (!cliRva || cliSize < 72) bad('CLI directory');
  const cor = locate(cliRva, cliSize);
  if (data.readUInt32LE(cor) < 72 || data.readUInt32LE(cor) > cliSize) bad('CLI header size');
  const metadataRva = data.readUInt32LE(cor + 8),
    metadataSize = data.readUInt32LE(cor + 12);
  if (metadataSize < 20) bad('CLI metadata size');
  const root = locate(metadataRva, metadataSize),
    end = root + metadataSize;
  if (data.readUInt32LE(root) !== 0x424a5342) bad('CLI metadata signature');
  const versionSize = data.readUInt32LE(root + 12);
  let cursor = root + 16 + versionSize;
  if (!versionSize || versionSize % 4 || cursor + 4 > end || data[cursor - 1] !== 0) bad('CLI metadata version');
  const streams = data.readUInt16LE(cursor + 2);
  cursor += 4;
  const names = new Set();
  for (let i = 0; i < streams; i++) {
    if (cursor + 8 > end) bad('CLI stream header');
    const offset = data.readUInt32LE(cursor),
      size = data.readUInt32LE(cursor + 4);
    const start = cursor + 8;
    const zero = data.indexOf(0, start);
    if (zero < start || zero >= Math.min(start + 32, end)) bad('CLI stream name');
    const name = data.toString('ascii', start, zero);
    if (!name || names.has(name) || offset + size > metadataSize) bad('CLI stream extent/name');
    names.add(name);
    cursor = start + Math.ceil((zero - start + 1) / 4) * 4;
  }
  if (!streams || (!names.has('#~') && !names.has('#-'))) bad('CLI metadata tables absent');
  return { ...result, kind: 'managed', metadataRva, metadataSize };
}
function requireManaged(file) {
  const classification = classifyPe(fs.readFileSync(file), file);
  if (classification.kind !== 'managed') fail(`Native binary cannot be a managed compiler reference/analyzer: ${file}`);
  return classification;
}
function nativePlugin(file) {
  const classification = classifyPe(fs.readFileSync(file), file);
  if (classification.kind !== 'native') fail(`Managed asset plugin requires explicit Unity assembly handling: ${file}`);
  if (!(classification.characteristics & 0x2000)) fail(`Native plugin is not a DLL: ${file}`);
  const meta = `${file}.meta`,
    text = fs.readFileSync(meta, 'utf8');
  if (!/^PluginImporter:\s*$/m.test(text) || !/^  platformData:\s*$/m.test(text) || /^MonoImporter:/m.test(text))
    fail(`Native plugin needs explicit PluginImporter metadata: ${meta}`);
  return { path: file, ...classification, metadata: meta, metadataSha256: sha(text) };
}
function sourceLayout(entries, repo) {
  const plugins = entries.filter(e => e.path.endsWith('.dll')).map(e => nativePlugin(path.join(repo, e.path)));
  const unsupported = entries.filter(e => /\.(asmdef|asmref|rsp)$/.test(e.path));
  if (unsupported.length)
    fail(
      `Source layout requires explicit Unity assembly/plugin handling (not guessed): ${unsupported.map(e => e.path).join(', ')}`,
    );
  return plugins;
}
function additionalEditorModules(requested, unityData, editor, tools) {
  if (
    requested.length &&
    (path.dirname(editor.path) !== path.dirname(tools.path) ||
      path.basename(editor.path) !== 'Assembly-CSharp.rsp' ||
      path.basename(tools.path) !== 'Assembly-CSharp-Editor.rsp')
  )
    fail(
      'Additional Editor modules require matched imported Editor/Editor-tools responses from the same artifact directory',
    );
  const allowed = new Set(['UnityEngine.ImageConversionModule.dll', 'UnityEngine.ScreenCaptureModule.dll']);
  const seen = new Set();
  return requested.map(file => {
    const p = real(file),
      name = path.basename(p);
    if (!allowed.has(name) || p !== path.join(unityData, 'Managed/UnityEngine', name))
      fail(`Additional reference must be an explicitly supported installed Editor module: ${p}`);
    if (seen.has(p) || editor.references.includes(p)) fail(`Repeated/already present Editor module: ${p}`);
    if (!tools.references.includes(p)) fail(`Editor module absent from matched real Editor-tools response: ${p}`);
    requireManaged(p);
    seen.add(p);
    return {
      path: p,
      sha256: sha(fs.readFileSync(p)),
      fromResponse: tools.path,
      responseSha256: sha(fs.readFileSync(tools.path)),
      addedTo: 'editor-context-runtime',
    };
  });
}
function validateProfiles(unityData, player, editor, tools) {
  for (const rsp of [player, editor, tools])
    if (!rsp.defines.includes('UNITY_6000_0_62')) fail(`Compiler response is not pinned Unity ${PIN}: ${rsp.path}`);
  for (const rsp of [player, editor]) {
    if (
      !rsp.references.includes(path.join(unityData, 'NetStandard/ref/2.1.0/netstandard.dll')) ||
      !rsp.defines.includes('NET_STANDARD_2_1')
    )
      fail(`Not the actual Unity .NET Standard 2.1 profile: ${rsp.path}`);
  }
  if (player.references.some(p => /UnityEditor|unity-4\.8-api/.test(p)))
    fail('Runtime response includes Editor/.NET4.8 references; refusing false runtime-profile evidence.');
  if (
    !player.references.some(
      p => p.includes('PlaybackEngines/LinuxStandaloneSupport/') && p.endsWith('UnityEngine.CoreModule.dll'),
    )
  )
    fail('Runtime response must use installed Linux player managed modules.');
  if (
    !tools.defines.includes('NET_UNITY_4_8') ||
    !tools.references.includes(path.join(unityData, 'UnityReferenceAssemblies/unity-4.8-api/mscorlib.dll'))
  )
    fail('Editor-tools response must use the installed Unity .NET 4.8 reference profile.');
}
function inventory(repo) {
  const project = path.join(repo, 'native/Unity');
  const assets = walk(path.join(project, 'Assets')).filter(p =>
    /\.(cs|asmdef|asmref|rsp|dll|shader|cginc|hlsl|meta)$/.test(p),
  );
  const controls = [
    ...walk(path.join(project, 'Packages')).filter(p => /\.json$/.test(p)),
    ...walk(path.join(project, 'ProjectSettings')),
    path.join(repo, 'native/tools/verify-sector-build.cjs'),
    path.join(repo, 'native/tools/verify-unity-metadata.cjs'),
  ];
  return [...new Set([...assets, ...controls])].sort().map(p => ({
    path: slash(path.relative(repo, p)),
    sha256: sha(fs.readFileSync(p)),
  }));
}
function overlayInventory(root, repo) {
  if (!root) return [];
  const core = path.join(root, 'native/Unity/Assets/QUB3/Core');
  const files = walk(core).filter(p => p.endsWith('.cs'));
  if (!files.length) fail(`Overlay has no real proposed Core .cs files: ${core}`);
  return files
    .map(p => {
      const rel = slash(path.relative(root, p));
      if (!fs.existsSync(path.join(repo, rel)))
        fail(`Overlay may replace existing Core files only, not introduce substitute APIs: ${rel}`);
      return { path: rel, sha256: sha(fs.readFileSync(p)) };
    })
    .sort((a, b) => a.path.localeCompare(b.path));
}
function canonicalDestination(p) {
  const absolute = path.resolve(p);
  let current = absolute;
  const suffix = [];
  while (!fs.existsSync(current)) {
    suffix.unshift(path.basename(current));
    const parent = path.dirname(current);
    if (parent === current) fail(`Cannot resolve output ancestor: ${p}`);
    current = parent;
  }
  return path.join(real(current), ...suffix);
}
function fingerprint(entries) {
  return sha(JSON.stringify(entries));
}
function changed(before, after) {
  const a = new Map(before.map(e => [e.path, e.sha256]));
  const b = new Map(after.map(e => [e.path, e.sha256]));
  return [...new Set([...a.keys(), ...b.keys()])].sort().filter(p => a.get(p) !== b.get(p));
}
function unquote(value) {
  const text = value.trim();
  return text.startsWith('"') && text.endsWith('"') ? text.slice(1, -1) : text;
}
function readRsp(file, library) {
  const text = fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, '');
  const lines = text.split(/\r?\n/).map(line => line.trim());
  const resolve = value => path.resolve(path.dirname(library), unquote(value));
  return {
    path: file,
    defines: lines
      .filter(l => l.startsWith('-define:'))
      .flatMap(l => l.slice(8).split(';'))
      .sort(),
    references: [...new Set(lines.filter(l => l.startsWith('-r:')).map(l => resolve(l.slice(3))))].sort(),
    analyzers: [...new Set(lines.filter(l => l.startsWith('-analyzer:')).map(l => resolve(l.slice(10))))].sort(),
  };
}
function selectRsp(files, library, explicit, kind) {
  const candidates = (
    explicit
      ? [real(explicit)]
      : files.filter(
          p => path.basename(p) === (kind === 'editor-tools' ? 'Assembly-CSharp-Editor.rsp' : 'Assembly-CSharp.rsp'),
        )
  )
    .map(p => {
      if (!inside(path.join(library, 'Bee/artifacts'), p))
        fail(`Response must come from the imported Library/Bee/artifacts: ${p}`);
      return readRsp(p, library);
    })
    .filter(r => {
      const editor = r.defines.includes('UNITY_EDITOR');
      return kind === 'player' ? !editor && r.defines.includes('UNITY_STANDALONE_LINUX') : editor;
    });
  if (!candidates.length)
    fail(`No actual ${kind} compiler response file. Coordinator must import/build with Unity first.`);
  const valid = candidates.filter(r => [...r.references, ...r.analyzers].every(p => fs.existsSync(p)));
  if (!valid.length) fail(`All ${kind} response files have missing real DLLs; do not substitute stubs.`);
  const signatures = new Set(valid.map(r => fingerprint([r.defines, r.references, r.analyzers])));
  if (signatures.size !== 1 && !explicit)
    fail(
      `Ambiguous ${kind} response files; select an explicit --${kind === 'player' ? 'runtime' : kind === 'editor-tools' ? 'editor-tools' : 'editor'}-rsp.`,
    );
  return valid.sort((a, b) => a.path.localeCompare(b.path))[0];
}
function quote(value) {
  if (/["\r\n]/.test(value)) fail(`Unsupported quote/newline in compiler argument: ${value}`);
  return `"${value}"`;
}
function git(repo, args) {
  const result = spawnSync('git', ['-C', repo, ...args], {
    encoding: 'utf8',
    timeout: 15000,
    env: { ...process.env, GIT_OPTIONAL_LOCKS: '0' },
  });
  return result.status === 0 ? result.stdout.trim() : null;
}
function save(output, name, data) {
  fs.writeFileSync(path.join(output, name), `${JSON.stringify(data, null, 2)}\n`);
}
function compile(options, report, name, rsp, sources, references) {
  const dir = path.join(options.output, name);
  fs.mkdirSync(dir);
  const assembly = path.join(dir, name === 'editor-tools' ? 'Assembly-CSharp-Editor.dll' : 'Assembly-CSharp.dll');
  const context = path.join(dir, `${path.basename(assembly, '.dll')}.UnityAdditionalFile.txt`);
  fs.writeFileSync(context, path.join(options.output, 'source/native/Unity'));
  const args = [
    '-nostdlib+',
    '-target:library',
    '-langversion:9.0',
    '-deterministic+',
    '-debug:portable',
    '-optimize-',
    '-nologo',
    '-utf8output',
    '-nullable:disable',
    '-warn:4',
    `-additionalfile:${quote(context)}`,
    `-out:${quote(assembly)}`,
    ...rsp.defines.map(d => `-define:${d}`),
    ...references.map(p => `-r:${quote(p)}`),
    ...rsp.analyzers.map(p => `-analyzer:${quote(p)}`),
    ...sources.map(p => quote(path.join(options.output, 'source', p))),
  ];
  const response = path.join(dir, 'compile.rsp');
  fs.writeFileSync(response, `${args.join('\n')}\n`);
  const start = Date.now();
  const result = spawnSync(
    options.dotnet,
    ['exec', '--roll-forward', 'Major', options.compiler, '-noconfig', `@${response}`],
    {
      cwd: options.output,
      encoding: 'utf8',
      timeout: 120000,
      maxBuffer: 32 * 1024 * 1024,
      env: { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: '1', DOTNET_SKIP_FIRST_TIME_EXPERIENCE: '1' },
    },
  );
  const log = `${result.stdout || ''}${result.stderr || ''}${result.error ? `\n${result.error.message}\n` : ''}`;
  fs.writeFileSync(path.join(dir, 'compiler.log'), log);
  const pass = result.status === 0 && fs.existsSync(assembly);
  const entry = {
    name,
    pass,
    exitCode: result.status,
    signal: result.signal,
    elapsedMs: Date.now() - start,
    sourceCount: sources.length,
    referenceCount: references.length,
    defines: rsp.defines,
    template: rsp.path,
    response: path.relative(options.output, response),
    log: `${name}/compiler.log`,
    assemblySha256: pass ? sha(fs.readFileSync(assembly)) : null,
    errors: log.split(/\r?\n/).filter(l => /\berror\s+(CS|AD)\d+\b/.test(l)),
  };
  report.compilations.push(entry);
  console.log(`${name}: ${pass ? 'PASS' : 'FAIL'} (${sources.length} sources, ${references.length} references)`);
  if (!pass) console.log(log.trim());
  return pass ? assembly : null;
}

function main(args) {
  const options = parseArgs(args);
  if (options.help) {
    console.log(HELP);
    return 0;
  }
  for (const key of ['output', 'unityEditor', 'dotnet', 'library']) {
    if (!options[key]) fail(`Required --${key.replace(/[A-Z]/g, c => `-${c.toLowerCase()}`)}; see --help`);
  }
  options.repo = real(options.repo);
  options.unityEditor = real(options.unityEditor);
  options.dotnet = real(options.dotnet);
  options.library = real(options.library);
  options.output = canonicalDestination(options.output);
  if (options.overlay) options.overlay = real(options.overlay);
  const unityData = path.join(path.dirname(options.unityEditor), 'Data');
  for (const protectedRoot of [
    options.repo,
    options.library,
    path.dirname(options.unityEditor),
    ...(options.overlay ? [options.overlay] : []),
  ]) {
    if (inside(protectedRoot, options.output))
      fail(`Evidence output must be outside read-only inputs: ${protectedRoot}`);
  }
  if (fs.existsSync(options.output) && fs.readdirSync(options.output).length)
    fail('Output directory must be new/empty; never overwrite earlier evidence.');
  fs.mkdirSync(options.output, { recursive: true });
  const report = {
    schema: 'qub3-sector-compile-v1',
    startedUtc: new Date().toISOString(),
    pass: false,
    compileOnly: true,
    repo: options.repo,
    library: options.library,
    expectedUnity: `${PIN} (${REVISION})`,
    language: 'C# 9.0',
    runtimeProfile: '.NET Standard 2.1',
    compilations: [],
    limitations: [
      'Does not run Unity Editor/player, gameplay, helper tests, shader compiler or asset importer.',
      'Does not validate IL postprocessing, player linking, rendering or physical input. UnityAdditionalFile context points to the evidence source snapshot.',
      "Editor tool compilation uses Unity Editor's own .NET 4.8 reference profile, not player-runtime evidence.",
      'Source snapshot covers Assets code/shaders, Packages JSON, ProjectSettings and this verifier; binary art/audio assets are outside compile scope.',
    ],
  };
  let before;
  let overlayBefore;
  let inputEntries;
  let effective;
  try {
    report.metadataPreflight = metadata.scan(options.repo); // exact worktree, including untracked .meta
    save(options.output, 'metadata-preflight.json', report.metadataPreflight);
    if (!report.metadataPreflight.ok) fail('Unity metadata preflight refused input; see metadata-preflight.json');
    const project = path.join(options.repo, 'native/Unity');
    const versionFile = path.join(project, 'ProjectSettings/ProjectVersion.txt');
    const libraryVersion = path.join(path.dirname(options.library), 'ProjectSettings/ProjectVersion.txt');
    for (const p of [versionFile, libraryVersion]) {
      const text = fs.readFileSync(p, 'utf8');
      if (!text.includes(`m_EditorVersion: ${PIN}`) || !text.includes(`(${REVISION})`))
        fail(`Pinned Unity project version mismatch: ${p}`);
    }
    if (!slash(options.unityEditor).includes(PIN))
      fail(
        'Unity executable path must identify the pinned installation; executable is never invoked to probe its version.',
      );
    options.compiler = path.join(unityData, 'DotNetSdkRoslyn/csc.dll');
    if (!fs.existsSync(options.compiler)) fail(`Missing real pinned Roslyn compiler: ${options.compiler}`);
    report.unityExecutable = options.unityEditor;
    report.compiler = options.compiler;
    report.compilerHost = options.dotnet;
    report.git = {
      head: git(options.repo, ['rev-parse', 'HEAD']),
      branch: git(options.repo, ['branch', '--show-current']),
      status: git(options.repo, ['status', '--short']),
    };
    before = inventory(options.repo);
    overlayBefore = overlayInventory(options.overlay, options.repo);
    report.overlayRoot = options.overlay || null;
    report.overlayIsProposalNotIntegrated = !!options.overlay;
    save(options.output, 'overlay.before.json', overlayBefore);
    report.overlayFingerprintBefore = fingerprint(overlayBefore);
    report.sourceFingerprintBefore = fingerprint(before);
    report.combinedSourceFingerprintBefore = fingerprint({ checkout: before, overlay: overlayBefore });
    save(options.output, 'sources.before.json', before);
    report.nativePlugins = sourceLayout(before, options.repo);
    const sources = before.filter(e => e.path.endsWith('.cs')).map(e => e.path);
    if (!sources.length) fail('No actual Unity C# sources found.');
    const required = [...new Set([...SECTOR_SOURCES, ...options.requireSource])];
    for (const p of required) {
      if (path.isAbsolute(p) || !inside(options.repo, path.resolve(options.repo, p)) || !p.endsWith('.cs'))
        fail(`Required source must be a repo-relative .cs file: ${p}`);
    }
    report.missingSectorSources = required.filter(p => !sources.includes(p));
    report.sectorSourcesComplete = report.missingSectorSources.length === 0;
    const manifest = JSON.parse(fs.readFileSync(path.join(project, 'Packages/manifest.json'), 'utf8'));
    report.packages = [];
    const packageManifests = [];
    for (const [name, version] of Object.entries(PACKAGES)) {
      if (manifest.dependencies[name] !== version) fail(`Project must pin ${name} ${version}`);
      const candidates = fs
        .readdirSync(path.join(options.library, 'PackageCache'))
        .filter(p => p.startsWith(`${name}@`))
        .map(p => path.join(options.library, 'PackageCache', p, 'package.json'))
        .filter(p => fs.existsSync(p) && JSON.parse(fs.readFileSync(p, 'utf8')).version === version);
      if (candidates.length !== 1)
        fail(`Expected exactly one imported real ${name} ${version} package, found ${candidates.length}`);
      packageManifests.push(candidates[0]);
      report.packages.push({ name, version, manifest: candidates[0] });
    }
    const allRsp = walk(path.join(options.library, 'Bee/artifacts')).filter(p => p.endsWith('.rsp'));
    const player = selectRsp(allRsp, options.library, options.runtimeRsp, 'player');
    const editor = selectRsp(allRsp, options.library, options.editorRsp, 'editor');
    const tools = selectRsp(allRsp, options.library, options.editorToolsRsp, 'editor-tools');
    validateProfiles(unityData, player, editor, tools);
    report.additionalEditorModules = additionalEditorModules(options.editorModuleReference, unityData, editor, tools);
    editor.references = [...editor.references, ...report.additionalEditorModules.map(e => e.path)].sort();
    const inputFiles = new Set([
      options.unityEditor,
      options.compiler,
      options.dotnet,
      versionFile,
      libraryVersion,
      ...packageManifests,
    ]);
    const libraryManifest = path.join(path.dirname(options.library), 'Packages/manifest.json');
    const libraryLock = path.join(path.dirname(options.library), 'Packages/packages-lock.json');
    const imported = JSON.parse(fs.readFileSync(libraryManifest, 'utf8'));
    const importedLock = JSON.parse(fs.readFileSync(libraryLock, 'utf8'));
    for (const [name, version] of Object.entries(PACKAGES)) {
      if (imported.dependencies[name] !== version || importedLock.dependencies[name]?.version !== version)
        fail(`Read-only Library project does not resolve pinned ${name} ${version}`);
    }
    inputFiles.add(libraryManifest);
    inputFiles.add(libraryLock);
    for (const p of walk(path.join(unityData, 'DotNetSdkRoslyn')).filter(p => /\.(dll|json)$/.test(p)))
      inputFiles.add(p);
    for (const rsp of [player, editor, tools]) {
      for (const p of [...rsp.references, ...rsp.analyzers]) {
        if (!inside(unityData, p) && !inside(options.library, p))
          fail(`Unexpected reference outside pinned Unity/Library: ${p}`);
        requireManaged(p);
        // Never compile against a previous game's Assembly-CSharp; replace below.
        if (!/^Assembly-CSharp(?:-Editor)?(?:\.ref)?\.dll$/.test(path.basename(p))) inputFiles.add(p);
      }
      inputFiles.add(rsp.path);
      if (!rsp.references.some(p => /Unity\.InputSystem(?:\.ref)?\.dll$/.test(p)))
        fail(`Real InputSystem reference absent: ${rsp.path}`);
      const jsonDll = rsp.references.find(p => path.basename(p) === 'Newtonsoft.Json.dll');
      if (
        !jsonDll ||
        !inside(path.dirname(packageManifests.find(p => p.includes('com.unity.nuget.newtonsoft-json@'))), jsonDll)
      )
        fail(`Real pinned Newtonsoft package reference absent: ${rsp.path}`);
    }
    inputEntries = [...inputFiles].sort().map(p => ({ path: p, sha256: sha(fs.readFileSync(p)) }));
    save(options.output, 'references.before.json', inputEntries);
    report.referenceFingerprintBefore = fingerprint(inputEntries);
    report.windows = {
      supported: fs.existsSync(path.join(unityData, 'PlaybackEngines/WindowsStandaloneSupport')),
      playerBuilt: false,
      reason: 'Standalone C# check is never a Windows player build. No Windows compilation is attempted.',
    };
    if (!report.windows.supported)
      report.windows.reason =
        'Windows Build Support is not installed. Windows player/runtime validation is unsupported; not passed.';
    effective = [];
    for (const source of sources) {
      const dest = path.join(options.output, 'source', source);
      const replacement = overlayBefore.find(e => e.path === source);
      const origin = replacement ? options.overlay : options.repo;
      const data = fs.readFileSync(path.join(origin, source));
      const expected = replacement || before.find(e => e.path === source);
      effective.push({ path: source, origin: replacement ? 'overlay' : 'checkout', sha256: expected.sha256 });
      if (sha(data) !== expected.sha256) fail(`Source changed while making snapshot: ${source}`);
      fs.mkdirSync(path.dirname(dest), { recursive: true });
      fs.writeFileSync(dest, data);
    }
    save(options.output, 'effective-sources.json', effective);
    report.effectiveSourceFingerprint = fingerprint(effective);
    const runtimeSources = sources.filter(p => !p.split('/').includes('Editor'));
    const editorSources = sources.filter(p => p.split('/').includes('Editor'));
    compile(options, report, 'linux-player-profile', player, runtimeSources, player.references);
    const editorAssembly = compile(
      options,
      report,
      'editor-context-runtime',
      editor,
      runtimeSources,
      editor.references,
    );
    if (editorAssembly) {
      const refs = tools.references.filter(p => !/^Assembly-CSharp(?:\.ref)?\.dll$/.test(path.basename(p)));
      compile(options, report, 'editor-tools', tools, editorSources, [...refs, editorAssembly]);
    } else
      report.compilations.push({
        name: 'editor-tools',
        pass: false,
        blocked: 'Editor-context runtime compilation failed; never substitute old Assembly-CSharp.',
      });
  } catch (error) {
    report.setupError = error.message;
    console.error(`SETUP/UNSUPPORTED: ${error.message}`);
  } finally {
    if (before) {
      try {
        const after = inventory(options.repo);
        save(options.output, 'sources.after.json', after);
        report.sourceFingerprintAfter = fingerprint(after);
        report.changedSources = changed(before, after);
        const overlayAfter = overlayInventory(options.overlay, options.repo);
        save(options.output, 'overlay.after.json', overlayAfter);
        report.overlayFingerprintAfter = fingerprint(overlayAfter);
        report.changedOverlaySources = changed(overlayBefore, overlayAfter);
        report.combinedSourceFingerprintAfter = fingerprint({ checkout: after, overlay: overlayAfter });
      } catch (e) {
        report.fingerprintError = e.message;
      }
    }
    if (inputEntries) {
      try {
        const after = inputEntries.map(e => ({
          path: e.path,
          sha256: fs.existsSync(e.path) ? sha(fs.readFileSync(e.path)) : null,
        }));
        save(options.output, 'references.after.json', after);
        report.referenceFingerprintAfter = fingerprint(after);
        report.changedReferences = changed(inputEntries, after);
      } catch (e) {
        report.fingerprintError = e.message;
      }
    }
    if (effective) {
      try {
        const snapshot = walk(path.join(options.output, 'source'))
          .filter(p => p.endsWith('.cs'))
          .map(p => ({
            path: slash(path.relative(path.join(options.output, 'source'), p)),
            sha256: sha(fs.readFileSync(p)),
          }))
          .sort((a, b) => a.path.localeCompare(b.path));
        const expected = effective.map(({ path, sha256 }) => ({ path, sha256 }));
        save(options.output, 'snapshot.after.json', snapshot);
        report.changedSnapshotSources = changed(expected, snapshot);
      } catch (e) {
        report.fingerprintError = e.message;
      }
    }
    report.inputsUnchanged =
      !!before &&
      !!inputEntries &&
      !report.fingerprintError &&
      report.changedSources.length === 0 &&
      report.changedOverlaySources.length === 0 &&
      report.changedReferences.length === 0 &&
      report.changedSnapshotSources?.length === 0;
    report.pass =
      !report.setupError &&
      report.inputsUnchanged &&
      report.sectorSourcesComplete &&
      report.compilations.length === 3 &&
      report.compilations.every(c => c.pass);
    report.finishedUtc = new Date().toISOString();
    save(options.output, 'report.json', report);
    console.log(
      `Sector compile verification: ${report.pass ? 'PASS' : 'FAIL'}; inputs unchanged: ${report.inputsUnchanged}`,
    );
    if (report.missingSectorSources?.length) console.log(`Not ready: ${report.missingSectorSources.join(', ')}`);
    console.log(`Report: ${path.join(options.output, 'report.json')}`);
  }
  return report.metadataPreflight && !report.metadataPreflight.ok
    ? 1
    : report.setupError
      ? before && inputEntries && !report.inputsUnchanged
        ? 1
        : 2
      : report.pass
        ? 0
        : 1;
}

if (require.main === module) {
  try {
    process.exitCode = main(process.argv.slice(2));
  } catch (error) {
    console.error(error.message);
    process.exitCode = 2;
  }
}
module.exports = {
  main,
  parseArgs,
  inventory,
  fingerprint,
  changed,
  readRsp,
  inside,
  overlayInventory,
  canonicalDestination,
  SECTOR_SOURCES,
  classifyPe,
  requireManaged,
  sourceLayout,
  nativePlugin,
  additionalEditorModules,
  validateProfiles,
};
