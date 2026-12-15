#!/usr/bin/env python3
"""Offline source-only packager for independently built Windows x64 Mono players.

No Unity/Node invocation, downloads, installation or live-service access. A receipt
records the builder's own provenance; this tool can verify bytes, not its claims.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import stat
import sys
import tempfile
import unicodedata
import zipfile

HERE = Path(__file__).resolve().parent
EXE = 'QUB3-Native.exe'
DATA = 'QUB3-Native_Data'
REQUIRED = (EXE, 'UnityPlayer.dll', f'{DATA}/Managed/Assembly-CSharp.dll',
            f'{DATA}/Managed/UnityEngine.CoreModule.dll',
            'MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll',
            'MonoBleedingEdge/etc/mono/config')
HEX40 = re.compile(r'[0-9a-f]{40}\Z')
HEX64 = re.compile(r'[0-9a-f]{64}\Z')
DRIVE = re.compile(r'^[a-zA-Z]:')
BAD_NAMES = re.compile(r'(^|[._ -])(secret|token|password|credential|account|save|session|\.env)([._ -]|$)', re.I)
BASE_DLL = {'UnityPlayer.dll', 'WinPixEventRuntime.dll'}
BASE_EXE = {EXE, 'UnityCrashHandler64.exe'}
BASE_DATA = {'boot.config', 'globalgamemanagers', 'globalgamemanagers.assets',
             'level0', 'app.info', 'resources.assets', 'resources.resource', 'sharedassets0.assets',
             'RuntimeInitializeOnLoads.json', 'ScriptingAssemblies.json'}


def fail(message):
    raise ValueError(message)


def sha256(path):
    digest = hashlib.sha256()
    with open(path, 'rb') as reader:
        for chunk in iter(lambda: reader.read(1024 * 1024), b''):
            digest.update(chunk)
    return digest.hexdigest()


def safe_name(name):
    if not isinstance(name, str) or not name or '\\' in name or DRIVE.match(name) or name.startswith('/'):
        fail('invalid relative filename')
    if unicodedata.normalize('NFC', name) != name or any(ord(c) < 32 for c in name):
        fail('non-normalized or control filename')
    parts = name.split('/')
    if any(not p or p in ('.', '..') or p.endswith((' ', '.')) or ':' in p or
           p.upper().split('.')[0] in {'CON', 'PRN', 'AUX', 'NUL', *('COM' + str(i) for i in range(1, 10)), *('LPT' + str(i) for i in range(1, 10))}
           for p in parts):
        fail('unsafe Windows filename')
    if BAD_NAMES.search(name) or any(p.startswith('.') for p in parts):
        fail('private or hidden filename rejected')
    return name


def runtime_file(name):
    if name == EXE or name in BASE_DLL or name in BASE_EXE:
        return True
    p = name.split('/')
    if len(p) >= 3 and p[0] == DATA and p[1] == 'Managed':
        return name.lower().endswith('.dll')
    if len(p) >= 3 and p[0] == DATA and p[1] == 'StreamingAssets':
        # Only redistributable font licenses are auto-admitted. Other content
        # requires a separately reviewed packaging change, not a wildcard.
        return len(p) == 4 and p[2] == 'FontLicenses' and p[3].lower().endswith(('.txt', '.md', '.ofl'))
    if name == 'MonoBleedingEdge/etc/mono/config':
        return True
    if len(p) >= 3 and p[0] == 'MonoBleedingEdge':
        return (p[1] == 'EmbedRuntime' and len(p) == 3 and p[2].lower().endswith('.dll')) or (p[1] == 'etc' and name.lower().endswith(('.config', '.xml', '.ini', '.map', '.browser', '.aspx')))
    if len(p) == 2 and p[0] == 'D3D12' and p[1] in ('D3D12Core.dll', 'd3d12SDKLayers.dll'):
        return True
    if len(p) == 3 and p[0] == DATA and p[1] == 'Resources':
        return p[2] in ('unity default resources', 'unity_builtin_extra')
    if len(p) == 2 and p[0] == DATA:
        return (p[1] in BASE_DATA or re.fullmatch(r'(?:sharedassets[0-9]+|resources|globalgamemanagers)\.assets\.resS', p[1]) is not None)
    return False


def real_directory(path):
    p = Path(path).absolute()
    if not p.is_dir() or p.is_symlink() or p.resolve() != p:
        fail('build directory must be an existing, non-symlink directory')
    return p


def inventory(build, receipt):
    files = receipt.get('files')
    if not isinstance(files, dict) or not files:
        fail('receipt must contain per-file hashes and byte counts')
    cases = set()
    for name, info in files.items():
        safe_name(name)
        folded = name.casefold()
        if folded in cases:
            fail('case-insensitive filename collision')
        cases.add(folded)
        if (not isinstance(info, dict) or not HEX64.fullmatch(str(info.get('sha256', ''))) or
                type(info.get('bytes')) is not int or info['bytes'] < 0):
            fail('invalid receipt file entry')
    actual = set()
    for root, dirs, names in os.walk(build, followlinks=False):
        for entry in dirs + names:
            path = Path(root) / entry
            rel = path.relative_to(build).as_posix()
            safe_name(rel)
            if path.is_symlink() or not (path.is_dir() or path.is_file()):
                fail('symlink or special file in build: ' + rel)
        for name in names:
            actual.add((Path(root) / name).relative_to(build).as_posix())
    if actual != set(files):
        fail(f'build/receipt inventory mismatch: missing={len(set(files)-actual)}, unrecorded={len(actual-set(files))}')
    accepted = {}
    for name, info in files.items():
        path = build / name
        if path.stat().st_size != info['bytes'] or sha256(path) != info['sha256']:
            fail('changed build file: ' + name)
        if runtime_file(name):
            accepted[name] = {'bytes': info['bytes'], 'sha256': info['sha256']}
        elif not name.lower().endswith(('.pdb', '.mdb', '.debug')):
            fail('unreviewed runtime or potential private file: ' + name)
    if not set(REQUIRED).issubset(accepted):
        fail('missing Windows exe/UnityPlayer/Data/Managed/Mono dependency: ' + ', '.join(sorted(set(REQUIRED)-set(accepted))))
    if (build / EXE).read_bytes()[:2] != b'MZ':
        fail('executable is not a Windows PE image')
    if not any(k.startswith(DATA + '/') and k.endswith('.assets') for k in accepted):
        fail('missing Unity Data assets')
    if not any(k.startswith(DATA + '/StreamingAssets/FontLicenses/') for k in accepted):
        fail('missing redistributable font license files')
    return dict(sorted(accepted.items()))


def package(build, receipt_path, out, replace=False):
    build = real_directory(build)
    receipt_path = Path(receipt_path).absolute()
    if not receipt_path.is_file() or receipt_path.is_symlink():
        fail('explicit build receipt is missing or symlinked')
    receipt = json.loads(receipt_path.read_text(encoding='utf-8'))
    if not HEX40.fullmatch(str(receipt.get('sourceCommit', ''))):
        fail('missing exact source commit')
    if receipt.get('target') != 'StandaloneWindows64' or receipt.get('backend') != 'Mono' or \
            receipt.get('actualWindowsBuildPassed') is not True or type(receipt.get('actualEditorExit')) is not int or receipt['actualEditorExit'] != 0 or \
            receipt.get('inputReadback', {}).get('unchanged') is not True or \
            receipt.get('inputReadback', {}).get('changed') != []:
        fail('receipt is not a passed, unchanged Windows64 Mono build')
    if Path(receipt.get('runtimeDirectory', '')).resolve() != build:
        fail('receipt points to a different build directory')
    build_id = receipt.get('buildId', '')
    if not isinstance(build_id, str) or not re.fullmatch(r'[A-Za-z0-9][A-Za-z0-9_-]{0,63}', build_id):
        fail('invalid build id')
    files = inventory(build, receipt)
    out = Path(out).absolute()
    if out == build or build in out.parents or out == receipt_path.parent or out.is_symlink():
        fail('output must not touch the build directory or receipt parent')
    if not out.parent.is_dir() or out.parent.is_symlink() or out.parent.resolve() != out.parent:
        fail('output parent must be a real existing directory')
    if out.exists() and not replace:
        fail('output exists; explicit --replace required')
    if out.exists() and (not out.is_file() or out.suffix.lower() != '.zip'):
        fail('only an existing zip file can be explicitly replaced')
    metadata = {'schema': 1, 'product': 'QUB3-Native', 'sourceCommit': receipt['sourceCommit'],
                'buildId': build_id, 'receiptSha256': sha256(receipt_path), 'files': files,
                'installerScripts': {n: sha256(HERE / n) for n in ('Common.ps1', 'Uninstall.ps1')}}
    with tempfile.NamedTemporaryFile(prefix='.qub3-package-', suffix='.zip', dir=out.parent, delete=False) as tmp:
        temp = Path(tmp.name)
    try:
        with zipfile.ZipFile(temp, 'w', compression=zipfile.ZIP_DEFLATED, compresslevel=6,
                             allowZip64=True) as archive:
            def add_bytes(name, data):
                entry = zipfile.ZipInfo(name, date_time=(2026, 1, 1, 0, 0, 0))
                entry.compress_type = zipfile.ZIP_DEFLATED
                entry.external_attr = 0o100644 << 16
                archive.writestr(entry, data)
            for name, info in files.items():
                # Repeat hash immediately before reading; ZipFile.write reads after this
                # so stat/read races remain possible. Copy to a private staged byte stream
                # and hash that stream, not the potentially changing source path.
                with (build / name).open('rb') as inp, archive.open('QUB3-Native/' + name, 'w', force_zip64=True) as dest:
                    digest = hashlib.sha256(); size = 0
                    while chunk := inp.read(1024 * 1024):
                        digest.update(chunk); size += len(chunk); dest.write(chunk)
                if size != info['bytes'] or digest.hexdigest() != info['sha256']:
                    fail('source changed during packaging: ' + name)
            add_bytes('PACKAGE-MANIFEST.json', (json.dumps(metadata, indent=2, sort_keys=True) + '\n').encode())
            for filename in ('Install.ps1', 'Uninstall.ps1', 'Common.ps1', 'README.txt'):
                add_bytes(filename, (HERE / filename).read_bytes())
        # New output by default, optional explicit replacement of a single named zip.
        if out.exists() and not replace:
            fail('output appeared during packaging')
        os.replace(temp, out)
        print(json.dumps({'zip': str(out), 'zipSha256': sha256(out), 'receiptSha256': metadata['receiptSha256'],
                          'sourceCommit': metadata['sourceCommit'], 'fileCount': len(files),
                          'buildId': build_id, 'playerTested': False}, indent=2))
    finally:
        temp.unlink(missing_ok=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--build', required=True, help='existing finished directory containing QUB3-Native.exe')
    parser.add_argument('--receipt', required=True, help='existing independent build-receipt.json')
    parser.add_argument('--output', required=True, help='new portable .zip path (parent must exist)')
    parser.add_argument('--replace', action='store_true', help='explicitly replace existing zip only')
    args = parser.parse_args()
    if Path(args.output).suffix.lower() != '.zip':
        parser.error('output must end in .zip')
    try:
        package(args.build, args.receipt, args.output, args.replace)
    except (ValueError, OSError, json.JSONDecodeError) as exc:
        parser.exit(2, f'Packaging refused: {exc}\n')


if __name__ == '__main__':
    main()
