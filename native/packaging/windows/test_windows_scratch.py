"""Optional Windows PowerShell scratch integration; never uses real LocalAppData."""
import hashlib
import json
import pathlib
import subprocess
import tempfile
import zipfile

from package import package


def win(path):
    return subprocess.check_output(['wslpath', '-w', str(path)], text=True).strip()


def main():
    # Temporary work is on the Windows drive so PowerShell reads real scratch
    # paths, but LocalAppData is overridden before any script runs.
    windows_temp = subprocess.check_output(
        ['powershell.exe', '-NoProfile', '-NonInteractive', '-Command', '$env:TEMP'], text=True).strip()
    parent = pathlib.Path(subprocess.check_output(['wslpath', '-u', windows_temp], text=True).strip())
    assert parent.is_dir(), 'Windows temporary directory is unavailable'
    with tempfile.TemporaryDirectory(prefix='windows packaging scratch ', dir=parent) as tmp:
        root = pathlib.Path(tmp)
        build = root / 'finished build with spaces'
        build.mkdir()
        files = {
            'QUB3-Native.exe': b'MZfixture',
            'UnityPlayer.dll': b'unity',
            'QUB3-Native_Data/Managed/Assembly-CSharp.dll': b'game',
            'QUB3-Native_Data/Managed/UnityEngine.CoreModule.dll': b'engine',
            'QUB3-Native_Data/StreamingAssets/FontLicenses/Oxanium-OFL.txt': b'license',
            'QUB3-Native_Data/globalgamemanagers.assets': b'assets',
            'MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll': b'mono',
            'MonoBleedingEdge/etc/mono/config': b'config',
        }
        for name, content in files.items():
            file = build / name
            file.parent.mkdir(parents=True, exist_ok=True)
            file.write_bytes(content)
        receipt = root / 'fixture receipt.json'
        receipt.write_text(json.dumps({
            'sourceCommit': 'a' * 40, 'buildId': 'synthetic',
            'target': 'StandaloneWindows64', 'backend': 'Mono',
            'actualWindowsBuildPassed': True, 'actualEditorExit': 0,
            'inputReadback': {'unchanged': True, 'changed': []},
            'runtimeDirectory': str(build),
            'files': {k: {'sha256': hashlib.sha256(v).hexdigest(), 'bytes': len(v)}
                      for k, v in files.items()},
        }))
        portable = root / 'portable.zip'
        package(build, receipt, portable)
        unpack = root / 'portable unpack with spaces'
        unpack.mkdir()
        with zipfile.ZipFile(portable) as archive:
            archive.extractall(unpack)
        local = root / 'synthetic LocalAppData'
        local.mkdir()
        (local / 'QUB3').mkdir()
        retained = local / 'QUB3' / 'user-data-keep.txt'
        retained.write_text('preserve')
        def ps(script):
            command = "$ErrorActionPreference='Stop';$env:LOCALAPPDATA='" + win(local) + "';" + script
            result = subprocess.run(['powershell.exe', '-NoProfile', '-NonInteractive', '-Command', command],
                                    capture_output=True, text=True, timeout=45)
            print('PowerShell exit', result.returncode, result.stdout.strip(), result.stderr.strip())
            return result.returncode
        install = win(unpack / 'Install.ps1')
        uninstall = win(local / 'QUB3' / 'NativeClient' / 'Uninstall.ps1')
        assert ps("& '" + install + "'") == 0, 'scratch install failed'
        target = local / 'QUB3' / 'NativeClient'
        assert (target / 'QUB3-Native.exe').read_bytes() == b'MZfixture'
        assert ps("& '" + install + "'") != 0, 'unconfirmed overwrite was allowed'
        extra = target / 'user-created-file.txt'
        extra.write_text('preserve and refuse')
        assert ps("& '" + install + "' -ReplaceExisting") != 0, 'modified install was replaced'
        assert extra.read_text() == 'preserve and refuse', 'modified install was changed'
        extra.unlink()
        assert ps("& '" + install + "' -ReplaceExisting") == 0, 'confirmed replacement failed'
        (target / 'QUB3-Native.exe').write_bytes(b'MZmodified')
        assert ps("& '" + uninstall + "' -ConfirmRemove") != 0, 'modified install was removed'
        (target / 'QUB3-Native.exe').write_bytes(b'MZfixture')
        assert ps("& '" + uninstall + "' -ConfirmRemove") == 0, 'uninstall failed'
        assert retained.read_text() == 'preserve' and not target.exists(), 'user data retention failed'
        print('WINDOWS POWERSHELL SCRATCH PASS: install, overwrite refusal, confirmed replace, uninstall, retained data')

if __name__ == '__main__':
    main()
