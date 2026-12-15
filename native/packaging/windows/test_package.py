"""No Unity, server, real build tree or account access; scratch-only zip fixture."""
import hashlib
import json
from pathlib import Path
import tempfile
import unittest
import zipfile
from package import package, safe_name, runtime_file

SOURCE = 'a' * 40
FILES = {
    'QUB3-Native.exe': b'MZfake-synthetic-PE',
    'UnityPlayer.dll': b'UnityPlayer fixture',
    'QUB3-Native_Data/Managed/Assembly-CSharp.dll': b'assembly fixture',
    'QUB3-Native_Data/Managed/UnityEngine.CoreModule.dll': b'engine fixture',
    'QUB3-Native_Data/StreamingAssets/FontLicenses/Oxanium-OFL.txt': b'public-font-license-fixture',
    'QUB3-Native_Data/globalgamemanagers.assets': b'assets fixture',
    'MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll': b'mono fixture',
    'MonoBleedingEdge/etc/mono/config': b'mono config fixture',
    'D3D12/D3D12Core.dll': b'd3d fixture',
    'QUB3-Native_Data/Managed/Assembly-CSharp.pdb': b'debug-symbol-omitted',
}

class Packaging(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix='QUB3 packaging spaces ')
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name)
        self.build = self.root / 'finished build with spaces'
        self.build.mkdir()
        self.receipt_file = self.root / 'receipt with spaces.json'
        self.zip = self.root / 'portable output with spaces.zip'
        for name, content in FILES.items():
            target = self.build / name
            target.parent.mkdir(exist_ok=True, parents=True)
            target.write_bytes(content)
        self.receipt = {
            'sourceCommit': SOURCE, 'buildId': 'synthetic-test-1',
            'target': 'StandaloneWindows64', 'backend': 'Mono',
            'actualWindowsBuildPassed': True, 'actualEditorExit': 0,
            'inputReadback': {'unchanged': True, 'changed': []},
            'runtimeDirectory': str(self.build),
            'files': {k: {'sha256': hashlib.sha256(v).hexdigest(), 'bytes': len(v)}
                      for k, v in FILES.items()},
        }
        self.save()

    def save(self):
        self.receipt_file.write_text(json.dumps(self.receipt))

    def run_package(self, **kw):
        package(self.build, self.receipt_file, self.zip, **kw)

    def refused(self):
        with self.assertRaises(ValueError):
            self.run_package()
        self.assertFalse(self.zip.exists())

    def test_spaces_portable_and_manifest(self):
        self.run_package()
        with zipfile.ZipFile(self.zip) as z:
            self.assertEqual(z.testzip(), None)
            names = z.namelist()
            self.assertIn('Install.ps1', names)
            self.assertIn('Uninstall.ps1', names)
            self.assertIn('Common.ps1', names)
            self.assertNotIn('QUB3-Native/QUB3-Native_Data/Managed/Assembly-CSharp.pdb', names)
            self.assertIn('QUB3-Native/QUB3-Native.exe', names)
            info = json.loads(z.read('PACKAGE-MANIFEST.json'))
            self.assertEqual(info['sourceCommit'], SOURCE)
            for name, data in info['files'].items():
                self.assertEqual(hashlib.sha256(z.read('QUB3-Native/' + name)).hexdigest(), data['sha256'])
            self.assertNotIn('runtimeDirectory', info)
        self.assertEqual((self.build / 'QUB3-Native.exe').read_bytes(), FILES['QUB3-Native.exe'])

    def test_explicit_replace_only(self):
        self.zip.write_bytes(b'prior content')
        with self.assertRaisesRegex(ValueError, 'replace'):
            self.run_package()
        self.assertEqual(self.zip.read_bytes(), b'prior content')
        self.run_package(replace=True)
        self.assertTrue(zipfile.is_zipfile(self.zip))

    def test_missing_receipt(self):
        self.receipt_file.unlink()
        self.refused()

    def test_missing_build_directory(self):
        with self.assertRaises(ValueError):
            package(self.root / 'absent build', self.receipt_file, self.zip)
        self.assertFalse(self.zip.exists())

    def test_missing_file(self):
        (self.build / 'UnityPlayer.dll').unlink()
        self.refused()

    def test_changed_file(self):
        (self.build / 'UnityPlayer.dll').write_bytes(b'altered')
        self.refused()

    def test_unrecorded_file(self):
        (self.build / 'extra.cfg').write_bytes(b'unknown')
        self.refused()

    def test_symlink(self):
        (self.build / 'link.dll').symlink_to(self.build / 'UnityPlayer.dll')
        self.refused()

    def test_unsafe_and_case_colliding_paths(self):
        for name in ('../secret.txt', 'CON.dll', 'foo\\bar', '/absolute', 'a//b', 'DATA/.env'):
            with self.subTest(name=name), self.assertRaises(ValueError):
                safe_name(name)
        (self.build / 'unityplayer.DLL').write_bytes(b'duplicate')
        self.receipt['files']['unityplayer.DLL'] = {
            'sha256': hashlib.sha256(b'duplicate').hexdigest(), 'bytes': len(b'duplicate')}
        self.save()
        self.refused()

    def test_false_receipt(self):
        self.receipt['inputReadback']['unchanged'] = False
        self.save()
        self.refused()

    def test_unreviewed_private_content(self):
        name = 'QUB3-Native_Data/StreamingAssets/customer-data.json'
        (self.build / name).write_bytes(b'private!')
        self.receipt['files'][name] = {'sha256': hashlib.sha256(b'private!').hexdigest(), 'bytes': 8}
        self.save()
        self.refused()

    def test_receipt_must_match_build(self):
        self.receipt['runtimeDirectory'] = str(self.root / 'other build')
        self.save()
        self.refused()

    def test_existing_build_not_output(self):
        with self.assertRaises(ValueError):
            package(self.build, self.receipt_file, self.build / 'bad.zip')

if __name__ == '__main__':
    unittest.main(verbosity=2)
