"""@file
@brief Validate the Mac source overlay, release archive checks and bundle without an Apple SDK or network.
"""
from io import BytesIO
from pathlib import Path
import plistlib
import stat
import struct
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipFile, ZipInfo

import build_client as build


class ClientBuild(unittest.TestCase):
    """@brief Only synthetic archives and mock command invocations are used."""

    def setUp(self):
        """@brief Use separate, disposable directories."""
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.base = Path(temp.name).resolve()

    def test_unpacked_files(self):
        """@brief Reject traversals, unknown top-level entries, symlinks and existing paths."""
        for name in ('../outside', '/absolute', 'lib/./thing', 'lib/../../thing', 'lib/..\\thing',
                     'lib/one:two', '.git/config', 'bin/a', 'include/link', 'lib/a//b'):
            blob = BytesIO()
            with ZipFile(blob, 'w') as archive:
                info = ZipInfo(name)
                if name == 'include/link':
                    info.external_attr = (stat.S_IFLNK | 0o777) << 16
                archive.writestr(info, b'test')
            with self.assertRaises(ValueError):
                build.unpack(blob.getvalue(), self.base, {'lib', 'include'})
        archive = BytesIO()
        with ZipFile(archive, 'w') as z:
            z.writestr('lib/libtest.dylib', b'valid')
        build.unpack(archive.getvalue(), self.base)
        with self.assertRaises(FileExistsError):
            build.unpack(archive.getvalue(), self.base)
        self.assertEqual((self.base / 'lib/libtest.dylib').read_bytes(), b'valid')

    def test_modified_dependency(self):
        """@brief Never extract a damaged vendor file or accept another download host."""
        file = self.base / 'download'
        file.write_bytes(b'zip?')
        with self.assertRaises(ValueError):
            build.dependencies(self.base / 'unchecked', file)
        self.assertFalse((self.base / 'unchecked').exists())
        for url in ('http://release-assets.githubusercontent.com/a', 'https://evil.example/download',
                    'https://release-assets.githubusercontent.com@evil.example/a'):
            with self.assertRaises(ValueError):
                build.ReleaseRedirect().redirect_request(None, None, 302, '', {}, url)

    def test_identity_and_icon(self):
        """@brief No source overlay can silently rely on a private file outside this package."""
        client = build.HERE / 'client'
        self.assertEqual(set(build.EXTRA), {p.relative_to(client).as_posix() for p in client.rglob('*') if p.is_file()})
        for relative, repository, commit in build.MODULES:
            self.assertRegex(commit, r'^[a-f0-9]{40}$')
            self.assertRegex(repository, r'^[a-zA-Z0-9_-]+/[a-zA-Z0-9_-]+$')
            self.assertNotIn('..', relative)
        ico = (client / 'suncat.icns').read_bytes()
        self.assertEqual(ico[:4], b'icns')
        self.assertEqual(struct.unpack('>I', ico[4:8])[0], len(ico))
        sizes = {}
        pos = 8
        while pos < len(ico):
            tag, length = struct.unpack('>4sI', ico[pos:pos+8])
            self.assertGreater(length, 32)
            self.assertEqual(ico[pos+8:pos+16], b'\x89PNG\r\n\x1a\n')
            width, height = struct.unpack('>II', ico[pos+24:pos+32])
            self.assertEqual(width, height)
            sizes[tag] = width
            pos += length
        self.assertEqual(pos, len(ico))
        self.assertEqual(len(sizes), 11)
        self.assertEqual(sizes[b'ic10'], 1024)
        self.assertEqual(sizes[b'icp4'], 16)

    def test_platform_recipe(self):
        """@brief Verify deployment and signature verification run only after a successful local build."""
        src = self.base / 'source'
        src.mkdir()
        (src / 'LICENSE').write_text('license')
        commands = []

        def fake_run(cwd, *args, **kwargs):
            """@brief Create an empty bundle at the point where make would have finished."""
            commands.append([str(word) for word in args])
            if args[0] == 'make':
                contents = cwd / 'app/Suncat.app/Contents'
                resources = contents / 'Resources'
                resources.mkdir(parents=True)
                (resources / 'suncat.icns').write_bytes(b'icon')
                (contents / 'Info.plist').write_bytes(plistlib.dumps({
                    'CFBundleIdentifier': build.BUNDLE, 'CFBundleShortVersionString': '0.1.0'}))

        with patch.object(build, 'run', side_effect=fake_run):
            bundle = build.build(self.base, src, ('qmake', 'macdeployqt'), 3)
        self.assertEqual(bundle.name, 'Suncat.app')
        self.assertIn('QMAKE_APPLE_DEVICE_ARCHS=arm64', commands[0])
        self.assertIn('macdeployqt', commands[3])
        self.assertIn('--verify', commands[-1])
        self.assertFalse(any('sudo' in line or 'xattr' in line for line in commands))


if __name__ == '__main__':
    unittest.main()
