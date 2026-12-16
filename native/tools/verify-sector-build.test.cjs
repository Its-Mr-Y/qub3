'use strict';
// Structural PE fixtures only: none are executed, loaded, or used as Unity/compiler stubs.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const crypto = require('node:crypto');
const V = require('./verify-sector-build.cjs');
const hash = b => crypto.createHash('sha256').update(b).digest('hex');
function pe(managed = false, plus = true) {
  const b = Buffer.alloc(2048),
    head = 0x80,
    opt = head + 24;
  const optSize = plus ? 240 : 224,
    dir = opt + (plus ? 112 : 96);
  b.write('MZ');
  b.writeUInt32LE(head, 60);
  b.writeUInt32LE(0x4550, head);
  b.writeUInt16LE(plus ? 0x8664 : 0x14c, head + 4);
  b.writeUInt16LE(1, head + 6);
  b.writeUInt16LE(optSize, head + 20);
  b.writeUInt16LE(0x2002, head + 22);
  b.writeUInt16LE(plus ? 0x20b : 0x10b, opt);
  b.writeUInt32LE(512, opt + 60);
  b.writeUInt32LE(16, dir - 4);
  const section = opt + optSize;
  b.write('.text', section);
  b.writeUInt32LE(1536, section + 8);
  b.writeUInt32LE(0x2000, section + 12);
  b.writeUInt32LE(1536, section + 16);
  b.writeUInt32LE(512, section + 20);
  if (managed) {
    b.writeUInt32LE(0x2000, dir + 14 * 8);
    b.writeUInt32LE(72, dir + 14 * 8 + 4);
    b.writeUInt32LE(72, 512);
    b.writeUInt16LE(2, 516);
    b.writeUInt16LE(5, 518);
    b.writeUInt32LE(0x2100, 520);
    b.writeUInt32LE(128, 524);
    const root = 768;
    b.writeUInt32LE(0x424a5342, root);
    b.writeUInt16LE(1, root + 4);
    b.writeUInt16LE(1, root + 6);
    b.writeUInt32LE(4, root + 12);
    b.write('v4', root + 16);
    b.writeUInt16LE(1, root + 22);
    b.writeUInt32LE(40, root + 24);
    b.writeUInt32LE(24, root + 28);
    b.write('#~', root + 32);
  }
  return b;
}
function sandbox(fn) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-compile-classification-'));
  try {
    return fn(dir);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
}
function put(dir, name, data) {
  const file = path.join(dir, name);
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, data);
  return file;
}
const meta =
  'fileFormatVersion: 2\nguid: aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\nPluginImporter:\n  platformData:\n  - first:\n      Any:\n    second:\n      enabled: 0\n';
test('PE32 and PE32+ are native only with a structurally present, empty CLI directory', () => {
  for (const plus of [false, true]) {
    const native = V.classifyPe(pe(false, plus));
    assert.equal(native.kind, 'native');
    assert.equal(native.cliRva, 0);
    assert.equal(native.cliSize, 0);
    const managed = V.classifyPe(pe(true, plus));
    assert.equal(managed.kind, 'managed');
    assert.equal(managed.metadataRva, 0x2100);
  }
});
test('unknown/truncated PE and malformed CLI metadata never downgrade to native', () => {
  const cases = [Buffer.alloc(0), Buffer.from('not a DLL'), pe(true).subarray(0, 600)];
  const mutations = [
    b => b.writeUInt32LE(0xfffffff0, 60), // Invalid PE offset.
    b => b.writeUInt32LE(0, 0x80), // Bad PE signature.
    b => b.writeUInt16LE(0, 0x80 + 6), // No sections.
    b => b.writeUInt16LE(0xffff, 0x80 + 4), // Unknown architecture.
    b => b.writeUInt32LE(14, 0x80 + 24 + 108), // No CLI directory: not proof of native.
    b => b.writeUInt32LE(71, 0x80 + 24 + 112 + 14 * 8 + 4), // Short CLI header.
    b => b.writeUInt32LE(0, 0x80 + 24 + 112 + 14 * 8), // Half-empty directory.
    b => b.writeUInt32LE(0xffff0000, 520), // Metadata points outside sections.
    b => b.writeUInt32LE(0, 768), // Missing BSJB signature.
    b => b.writeUInt32LE(0xffff, 768 + 12), // Metadata version extent.
    b => b.writeUInt16LE(0, 768 + 22), // Missing tables stream.
    b => b.writeUInt32LE(129, 768 + 24), // Stream outside metadata root.
    b => b.write('#x', 768 + 32), // No tables stream.
  ];
  for (const mutate of mutations) {
    const b = pe(true);
    mutate(b);
    cases.push(b);
  }
  for (const b of cases) assert.throws(() => V.classifyPe(b), /malformed\/unsupported PE/);
});
test('native asset DLLs need importer metadata, managed/unknown plugins remain unsupported', () =>
  sandbox(dir => {
    const name = 'native/Unity/Assets/Plugins/x86_64/plugin.dll',
      file = put(dir, name, pe());
    assert.throws(() => V.sourceLayout([{ path: name }], dir), /ENOENT/);
    put(dir, name + '.meta', meta);
    assert.equal(V.sourceLayout([{ path: name }], dir)[0].kind, 'native');
    assert.throws(() => V.requireManaged(file), /Native binary cannot be a managed compiler reference/);
    fs.writeFileSync(file, pe(true));
    assert.equal(V.requireManaged(file).kind, 'managed');
    assert.throws(() => V.sourceLayout([{ path: name }], dir), /Managed asset plugin requires explicit/);
    fs.writeFileSync(file, Buffer.from('unknown'));
    assert.throws(() => V.sourceLayout([{ path: name }], dir), /malformed/);
    fs.writeFileSync(file, pe());
    fs.writeFileSync(file + '.meta', meta.replace('PluginImporter:', 'MonoImporter:'));
    assert.throws(() => V.nativePlugin(file), /PluginImporter metadata/);
    const executable = pe();
    executable.writeUInt16LE(2, 0x80 + 22);
    fs.writeFileSync(file, executable);
    assert.throws(() => V.nativePlugin(file), /not a DLL/);
    for (const ext of ['asmdef', 'asmref', 'rsp'])
      assert.throws(
        () => V.sourceLayout([{ path: 'native/Unity/Assets/custom.' + ext }], dir),
        /explicit Unity assembly/,
      );
  }));
test('Editor additions require exact named installed modules and matched response provenance', () =>
  sandbox(dir => {
    const data = path.join(dir, 'Editor/Data'),
      name = 'UnityEngine.ImageConversionModule.dll';
    const file = put(data, 'Managed/UnityEngine/' + name, pe(true));
    const tools = {
      path: put(dir, 'Library/Bee/artifacts/E/Assembly-CSharp-Editor.rsp', '-define:UNITY_EDITOR\n'),
      references: [file],
    };
    const editor = {
      path: put(dir, 'Library/Bee/artifacts/E/Assembly-CSharp.rsp', '-define:UNITY_EDITOR\n'),
      references: [],
    };
    const result = V.additionalEditorModules([file], data, editor, tools);
    assert.equal(result[0].sha256, hash(fs.readFileSync(file)));
    assert.equal(result[0].responseSha256, hash(fs.readFileSync(tools.path)));
    assert.equal(result[0].fromResponse, tools.path);
    assert.equal(result[0].addedTo, 'editor-context-runtime');
    assert.deepEqual(editor.references, [], 'never silently mutate template or player references');
    assert.throws(() => V.additionalEditorModules([file, file], data, editor, tools), /Repeated/);
    assert.throws(
      () => V.additionalEditorModules([file], data, { ...editor, references: [file] }, tools),
      /already present/,
    );
    assert.throws(
      () => V.additionalEditorModules([file], data, editor, { ...tools, references: [] }),
      /absent from matched/,
    );
    assert.throws(
      () => V.additionalEditorModules([file], data, editor, { ...tools, path: path.join(dir, 'other.rsp') }),
      /matched imported/,
    );
    const outside = put(dir, 'outside/' + name, pe(true));
    assert.throws(() => V.additionalEditorModules([outside], data, editor, tools), /supported installed Editor module/);
    const arbitrary = put(data, 'Managed/UnityEngine/UnityEngine.OtherModule.dll', pe(true));
    assert.throws(
      () => V.additionalEditorModules([arbitrary], data, editor, tools),
      /supported installed Editor module/,
    );
    fs.writeFileSync(file, pe());
    assert.throws(() => V.additionalEditorModules([file], data, editor, tools), /Native binary cannot/);
    fs.writeFileSync(file, Buffer.from('broken managed input'));
    assert.throws(() => V.additionalEditorModules([file], data, editor, tools), /malformed/);
  }));
test('native exclusion does not remove DLL/meta or new C# files from source fingerprints', () =>
  sandbox(dir => {
    const name = 'native/Unity/Assets/Plugins/x86_64/plugin.dll';
    put(dir, name, pe());
    put(dir, name + '.meta', meta);
    for (const file of ['native/tools/verify-sector-build.cjs', 'native/tools/verify-unity-metadata.cjs'])
      put(dir, file, '// control');
    put(dir, 'native/Unity/Assets/QUB3/Runtime/NewUntracked.cs', '// untracked runtime source');
    put(dir, 'native/Unity/Assets/QUB3/Editor/NewUntracked.cs', '// untracked Editor source');
    const before = V.inventory(dir);
    assert.ok(before.some(e => e.path.endsWith('/Runtime/NewUntracked.cs')));
    assert.ok(before.some(e => e.path.endsWith('/Editor/NewUntracked.cs')));
    assert.ok(before.some(e => e.path === name));
    assert.ok(before.some(e => e.path === name + '.meta'));
    V.sourceLayout(before, dir);
    assert.equal(V.fingerprint(before), V.fingerprint(V.inventory(dir)));
    fs.appendFileSync(path.join(dir, name), Buffer.from([0]));
    fs.appendFileSync(path.join(dir, name + '.meta'), '\n');
    assert.deepEqual(V.changed(before, V.inventory(dir)), [name, name + '.meta']);
  }));
test('additional module argument is explicit, repeatable and requires a value', () => {
  assert.deepEqual(
    V.parseArgs(['--editor-module-reference', 'a', '--editor-module-reference', 'b']).editorModuleReference,
    ['a', 'b'],
  );
  assert.throws(() => V.parseArgs(['--editor-module-reference']), /Missing value/);
  assert.throws(() => V.parseArgs(['--all-editor-modules']), /Unknown option/);
});
test('Unity version and player/Editor profiles cannot be replaced by other framework references', () => {
  const data = '/pinned/Editor/Data';
  const standard = path.join(data, 'NetStandard/ref/2.1.0/netstandard.dll');
  // This entry models a Linux player response regardless of the test host.
  const linux = path.posix.join(data, 'PlaybackEngines/LinuxStandaloneSupport/Managed/UnityEngine.CoreModule.dll');
  const mscorlib = path.join(data, 'UnityReferenceAssemblies/unity-4.8-api/mscorlib.dll');
  const good = () => [
    { path: 'player.rsp', defines: ['UNITY_6000_0_62', 'NET_STANDARD_2_1'], references: [standard, linux] },
    { path: 'editor.rsp', defines: ['UNITY_6000_0_62', 'NET_STANDARD_2_1'], references: [standard] },
    { path: 'tools.rsp', defines: ['UNITY_6000_0_62', 'NET_UNITY_4_8'], references: [mscorlib] },
  ];
  V.validateProfiles(data, ...good());
  for (const index of [0, 1, 2]) {
    const rsps = good();
    rsps[index].defines = rsps[index].defines.filter(d => d !== 'UNITY_6000_0_62');
    assert.throws(() => V.validateProfiles(data, ...rsps), /not pinned Unity/);
  }
  for (const index of [0, 1]) {
    const rsps = good();
    rsps[index].references = rsps[index].references.filter(r => r !== standard);
    assert.throws(() => V.validateProfiles(data, ...rsps), /Standard 2.1/);
  }
  const editorInPlayer = good();
  editorInPlayer[0].references.push(mscorlib);
  assert.throws(() => V.validateProfiles(data, ...editorInPlayer), /Runtime response includes Editor/);
  const noLinux = good();
  noLinux[0].references = [standard];
  assert.throws(() => V.validateProfiles(data, ...noLinux), /Linux player managed modules/);
  const wrongPlayer = good();
  wrongPlayer[0].references = [standard, linux.replace('LinuxStandaloneSupport', 'WindowsStandaloneSupport')];
  assert.throws(() => V.validateProfiles(data, ...wrongPlayer), /Linux player managed modules/);
  const wrongTools = good();
  wrongTools[2].references = [standard];
  assert.throws(() => V.validateProfiles(data, ...wrongTools), /Editor-tools.*4.8/);
});
