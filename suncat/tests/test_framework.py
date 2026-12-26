"""@file
@brief Offline tests for reproducible .NET Framework targeting and the release packaging check.
"""
from contextlib import redirect_stdout
from hashlib import sha256
from io import BytesIO, StringIO
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipFile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import build  # noqa: E402
import framework  # noqa: E402
import pack  # noqa: E402


class FrameworkTests(unittest.TestCase):
    """@brief Use only temporary files, fake packages and a mocked compiler."""

    def setUp(self):
        """@brief Isolate build results from live project files."""
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        self.launcher = self.root / 'Suncat.exe'
        self.receipt = self.root / 'Suncat.exe.net48.sha256'
        self.archive = self.root / 'preview.zip'
        self.launcher.write_bytes(b'fixture')

    def test_download_and_cache(self):
        """@brief Verify before parsing and recheck local packages even during offline builds."""
        data = BytesIO()
        with ZipFile(data, 'w') as archive:
            archive.writestr('test.dll', b'example')
        blob = data.getvalue()
        pin = ('test', '1', len(blob), sha256(blob).hexdigest())
        with patch.object(framework, 'urlopen', return_value=BytesIO(blob)) as request:
            for _ in range(2):
                with framework.dependency(self.root, pin) as package:
                    self.assertEqual(package.read('test.dll'), b'example')
            request.assert_called_once_with('https://api.nuget.org/v3-flatcontainer/test/1/test.1.nupkg', timeout=90)
            for bad in [blob[:-1], b'!' + blob[1:], blob + b'!']:
                (self.root / 'test.1.nupkg').write_bytes(bad)
                with self.assertRaises(ValueError):
                    framework.dependency(self.root, pin)
            self.assertEqual(request.call_count, 1)

    def test_bad_download(self):
        """@brief A bad response cannot populate the build cache."""
        with patch.object(framework, 'urlopen', return_value=BytesIO(b'bad')), self.assertRaises(ValueError):
            framework.dependency(self.root, ('test', '1', 3, sha256(b'abc').hexdigest()))
        self.assertFalse((self.root / 'test.1.nupkg').exists())

    def test_stage_only_declared_dependencies(self):
        """@brief Keep the reference directory independent of other assemblies in a NuGet package."""
        refs = {f'build/.NETFramework/v4.8/{name}.dll': name.encode() for name in framework.ASSEMBLIES}
        packages = []
        sdk = {path: path.encode() for path in framework.WEB_FILES}
        for files in (refs, {'lib/net40/Mono.Cecil.dll': b'validator'}, sdk):
            data = BytesIO()
            with ZipFile(data, 'w') as bundle:
                for name, content in files.items():
                    bundle.writestr(name, content)
                bundle.writestr('unused.dll', b'unused')
            packages.append(ZipFile(data))
        with patch.object(framework, 'dependency', side_effect=packages):
            framework.stage(self.root)
        staged = {path.name: path.read_bytes() for path in (self.root / 'net48').iterdir()}
        self.assertEqual(staged, {Path(key).name: value for key, value in refs.items()})
        self.assertEqual((self.root / 'Mono.Cecil.dll').read_bytes(), b'validator')
        self.assertEqual({p.name: p.read_bytes() for p in (self.root / 'webview').iterdir()},
                         {Path(key).name: value for key, value in sdk.items()})
        self.assertFalse((self.root / 'unused.dll').exists())

    def test_explicit_framework(self):
        """@brief Require the pinned mscorlib for the test and production builds alike."""
        for tests in (False, True):
            args = build.compiler_args(tests)
            self.assertIn('-nostdlib+', args)
            self.assertIn('-r:net48/mscorlib.dll', args)
            self.assertEqual([a for a in args if a.startswith('-r:')],
                             [f'-r:net48/{name}.dll' for name in framework.ASSEMBLIES] +
                             [f'-r:webview/{name}.dll' for name in framework.WEB_ASSEMBLIES])
            self.assertIn('-resource:resources/webview.zip,webview.zip', args)
            self.assertIn('-resource:windows/update-key.txt,update-key.txt', args)
            self.assertNotIn('tests/FrameworkCheck.cs', args)

    def test_compile_both(self):
        """@brief Check the real launcher on every build, including when the installer tests are omitted."""
        for archive in (None, self.archive):
            with patch.object(build, 'OUT', self.root), patch.object(build.subprocess, 'run') as run, redirect_stdout(StringIO()):
                build.compile_staged('compiler', archive)
            calls = [call.args[0] for call in run.call_args_list]
            self.assertTrue(all(c.kwargs['check'] for c in run.call_args_list))
            self.assertIn(['compiler', '-noconfig', '@build.rsp'], calls)
            self.assertIn(['compiler', '-noconfig', '@verify.rsp'], calls)
            check, = [c for c in calls if str(self.root / 'FrameworkCheck.exe') in c]
            self.assertIn('Suncat.exe', check)
            self.assertEqual('Suncat.Tests.exe' in check, bool(archive))
            self.assertEqual(self.receipt.read_text().strip(), sha256(b'fixture').hexdigest())

    def test_failed_verification(self):
        """@brief An unsuccessful metadata check cannot authorize packaging."""
        self.receipt.write_text(sha256(b'fixture').hexdigest())
        failed = subprocess.CalledProcessError(1, 'FrameworkCheck')
        with patch.object(build, 'OUT', self.root), patch.object(build.subprocess, 'run', side_effect=[None, None, failed]):
            with self.assertRaises(subprocess.CalledProcessError):
                build.compile_staged('compiler')
        self.assertFalse(self.receipt.exists())

    def test_pack_rejects_unchecked_or_changed_file(self):
        """@brief Archive only the bytes that passed verification, preserving any earlier valid archive."""
        files = {'Suncat.exe': self.launcher}
        with self.assertRaises(ValueError):
            pack.bundle(self.archive, files)
        self.assertFalse(self.archive.exists())
        self.receipt.write_text(sha256(b'fixture').hexdigest())
        with redirect_stdout(StringIO()):
            pack.bundle(self.archive, files)
        self.launcher.write_bytes(b'different')
        with self.assertRaises(ValueError):
            pack.bundle(self.archive, files)
        with ZipFile(self.archive) as package:
            self.assertEqual(package.read('Suncat.exe'), b'fixture')
