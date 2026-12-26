"""@file
@brief Test the release signer with disposable data, outside the checkout and without network traffic.
"""
from base64 import b64decode, b64encode
from hashlib import sha256
import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipFile

from cryptography.exceptions import InvalidSignature
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import padding, rsa

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import release  # noqa: E402


class ReleaseTests(unittest.TestCase):
    """@brief Keep all release test keys ephemeral and distinct from application keys."""

    @classmethod
    def setUpClass(cls):
        """@brief Make a test identity for this test process only."""
        cls.key = rsa.generate_private_key(public_exponent=65537, key_size=3072)
        cls.public = release.modulus(cls.key)
        cls.commit = 'ab' * 20
        cls.version = '4.0.1'
        cls.data = b'MZ' + b64encode(cls.public) + b'\0' + '4.0.1.0'.encode('utf-16-le')

    def setUp(self):
        """@brief Isolate inputs and exported files for each test."""
        root = tempfile.TemporaryDirectory()
        self.addCleanup(root.cleanup)
        self.base = Path(root.name)
        self.dest = self.base / 'release'

    def test_format(self):
        """@brief Every field and trailing newline are signed under the Windows product domain."""
        record = release.sign_record(self.key, self.version, self.commit, self.data)
        payload, signature = record.rstrip(b'\n').rsplit(b'\n', 1)
        self.assertEqual(len(signature), 512)
        self.assertLess(len(record), 2048)
        self.assertTrue(record.endswith(b'\n'))
        self.assertEqual(payload.splitlines(), [b'suncat-windows-x64-v1', b'4.0.1',
                         str(len(self.data)).encode(), sha256(self.data).hexdigest().encode(), self.commit.encode()])
        self.key.public_key().verify(b64decode(signature), payload + b'\n', padding.PKCS1v15(), hashes.SHA256())
        for modified in (payload, payload.replace(b'4.0.1', b'4.1.0') + b'\n', payload + b'\r\n'):
            with self.assertRaises(InvalidSignature):
                self.key.public_key().verify(b64decode(signature), modified, padding.PKCS1v15(), hashes.SHA256())

    def test_bounds(self):
        """@brief Never sign a noncanonical or out-of-bounds release."""
        for version in ('00.1.2', '65535.1.0', '2.3', '-1.2.3', '1.2.3\n', '1.2.3/'):
            with self.assertRaises(ValueError):
                release.message(version, self.commit, self.data)
        for rev, data in ((self.commit.upper(), self.data), ('', b'x'), (self.commit, b'')):
            with self.assertRaises(ValueError):
                release.message('1.2.3', rev, data)
        with patch.object(release, 'MAX_SIZE', 10), self.assertRaises(ValueError):
            release.message('1.2.3', self.commit, self.data)

    @unittest.skipUnless(hasattr(os, 'getuid'), 'Signer requires POSIX key permissions')
    def test_key_protection(self):
        """@brief Enforce key permissions, identity and separation from distributable paths."""
        path = self.base / 'private.pem'
        path.write_bytes(self.key.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8,
                                               serialization.NoEncryption()))
        path.chmod(0o644)
        with self.assertRaises(ValueError):
            release.load_key(path, self.dest, self.public)
        path.chmod(0o600)
        self.assertEqual(release.modulus(release.load_key(path, self.dest, self.public)), self.public)
        with self.assertRaises(ValueError):
            release.load_key(path, self.dest, b'wrong')
        with self.assertRaises(ValueError):
            release.load_key(path, self.base, self.public)
        with patch.object(release, 'ROOT', self.base), self.assertRaises(ValueError):
            release.load_key(path, self.dest, self.public)
        link = self.base / 'key-link'
        link.symlink_to(path)
        with self.assertRaises(ValueError):
            release.load_key(link, self.dest, self.public)

    def test_clean_revision(self):
        """@brief No local modifications or unpublished source commits."""
        with patch.object(release, 'git', side_effect=[self.commit, '', self.commit]):
            self.assertEqual(release.source()[0], self.commit)
        for answers in ([self.commit, '?? other'], [self.commit, '', '123']):
            with patch.object(release, 'git', side_effect=answers), self.assertRaises(ValueError):
                release.source()

    def test_bundle(self):
        """@brief Only a checked executable and the expected instructions are publishable."""
        (self.base / 'webview').mkdir()
        (self.base / 'webview/LICENSE.txt').write_text('SDK')
        (self.base / 'Suncat.exe').write_bytes(self.data)
        receipt = self.base / 'Suncat.exe.net48.sha256'
        receipt.write_text(sha256(self.data).hexdigest())
        archive = self.base / 'Suncat-Windows.zip'
        with ZipFile(archive, 'w') as bundle:
            bundle.writestr('Suncat.exe', self.data)
            for filename, source in [('LICENSE.txt', release.ROOT / 'LICENSE'), ('NOTICE.txt', release.ROOT / 'NOTICE'),
                                     ('Start here.txt', release.WINDOWS / 'Start-here.txt'),
                                     ('Suncat-Check.cmd', release.WINDOWS / 'Suncat-Check.cmd')]:
                bundle.writestr(filename, source.read_bytes().replace(b'\r\n', b'\n').replace(b'\n', b'\r\n'))
        with patch.object(release, 'BUILD', self.base):
            artifacts = release.artifacts(self.version, self.public)
            record = release.sign_record(self.key, self.version, self.commit, self.data)
            release.export(self.dest, self.version, self.commit, artifacts, record)
            output = self.dest / 'windows-x64'
            self.assertEqual((output / 'stable.txt').read_bytes(), record)
            self.assertEqual({x.name for x in (output / self.version).iterdir()},
                             {'manifest.txt', 'Suncat.exe', 'Suncat-Windows.zip', 'SOURCE.txt', 'SHA256SUMS'})
            with self.assertRaises(FileExistsError):
                release.export(self.dest, self.version, self.commit, artifacts, record)
            with self.assertRaises(ValueError):
                release.artifacts('4.0.2', self.public)
            with ZipFile(archive, 'a') as bundle:
                bundle.writestr('other', b'extra')
            with self.assertRaises(ValueError):
                release.artifacts(self.version, self.public)
            receipt.write_text('wrong')
            with self.assertRaises(ValueError):
                release.artifacts(self.version, self.public)
