"""@file
@brief Test independent kit signatures with an ephemeral key, synthetic resources and no executable launches.
"""
from base64 import b64encode
from io import BytesIO
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipFile

from cryptography.exceptions import InvalidSignature
from cryptography.hazmat.primitives import hashes
from cryptography.hazmat.primitives.asymmetric import padding, rsa

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import kit  # noqa: E402


class SessionKit(unittest.TestCase):
    """@brief Exercise the exact signing format without a release credential."""
    @classmethod
    def setUpClass(cls):
        """@brief A temporary key and synthetic launcher exist in memory only."""
        cls.signer = rsa.generate_private_key(65537, 3072)
        cls.public = cls.signer.public_key()
        cls.revision = '1' * 40
        cls.assets = {name: name.encode('ascii') for name in kit.FILE_NAMES}

    def setUp(self):
        """@brief Never modify a production binary to create a fixture."""
        self.pin = patch.object(kit, 'LAUNCHER', kit.fingerprint(self.assets['Suncat.exe']))
        self.pin.start()
        self.addCleanup(self.pin.stop)
        self.archive = kit.bundle(self.assets)
        self.body = kit.payload(self.archive, self.assets[kit.EXE], self.revision)

    def record(self, message):
        """@brief Produce the reviewable detached test signature."""
        return message + b64encode(self.signer.sign(message, padding.PKCS1v15(), hashes.SHA256())) + b'\n'

    def test_success(self):
        """@brief Verify the signed kit and a deterministic, bounded file list."""
        self.assertEqual(kit.verify(self.archive, self.record(self.body), self.public), self.revision)
        self.assertEqual(kit.bundle(self.assets), self.archive)
        with ZipFile(BytesIO(self.archive)) as archive:
            self.assertEqual(set(archive.namelist()), kit.FILE_NAMES)
        self.assertEqual(len(kit.public()), 384)
        self.assertNotEqual(kit.DOMAIN, kit.release.PRODUCT)

    def test_archive(self):
        """@brief Reject substituted launchers, unplanned files and unauthorized bytes."""
        for change in ({'Suncat.exe': b'other'}, {'credentials.txt': b'example'}):
            with self.assertRaises(ValueError):
                kit.bundle({**self.assets, **change})
        with self.assertRaises(ValueError):
            kit.verify(self.archive + b'changed', self.record(self.body), self.public)
        with self.assertRaises(ValueError):
            kit.verify(self.archive, self.record(kit.payload(self.archive, b'other', self.revision)), self.public)
        with self.assertRaises(ValueError):
            kit.payload(self.archive, b'data', 'branch')

    def test_record(self):
        """@brief A signed message for the Windows updater cannot authorize a kit."""
        record = self.record(self.body)
        for bad in (record[:-1], record + b'\n', b'x' * 2049, record.replace(b'\n', b'\r\n')):
            with self.assertRaises(ValueError):
                kit.verify(self.archive, bad, self.public)
        with self.assertRaises(InvalidSignature):
            kit.verify(self.archive, record.replace(kit.VERSION.encode() + b'\n', b'1.0.1\n', 1), self.public)
        with self.assertRaises(ValueError):
            other = self.body.replace(kit.DOMAIN.encode(), kit.release.PRODUCT.encode())
            kit.verify(self.archive, self.record(other), self.public)

    def test_legacy(self):
        """@brief The requested version comes from the verifier. Old downloads need an explicit selection."""
        previous = self.record(kit.payload(self.archive, self.assets[kit.EXE], self.revision, '1.0.0'))
        self.assertEqual(kit.verify(self.archive, previous, self.public, '1.0.0'), self.revision)
        with self.assertRaises(ValueError):
            kit.verify(self.archive, previous, self.public)
        with self.assertRaises(ValueError):
            kit.verify(self.archive, self.record(self.body), self.public, '1.0.0')
        with self.assertRaises(ValueError):
            kit.payload(self.archive, self.assets[kit.EXE], self.revision, 'unknown')

    def test_receipts(self):
        """@brief Packaging refuses stale or missing metadata receipts and oversized resources."""
        with tempfile.TemporaryDirectory() as tmp, patch.object(kit.release, 'BUILD', Path(tmp)):
            for name in ('Suncat.exe', kit.EXE):
                (Path(tmp) / name).write_bytes(self.assets[name])
                (Path(tmp) / (name + '.net48.sha256')).write_text(kit.fingerprint(self.assets[name]), encoding='ascii')
            self.assertEqual(kit.files()[kit.EXE], self.assets[kit.EXE])
            with self.assertRaises(ValueError):
                kit.read(Path(tmp) / kit.EXE, 2)
            with self.assertRaises(ValueError):
                kit.read(Path(tmp) / 'missing')
            (Path(tmp) / kit.EXE).write_bytes(b'other')
            with self.assertRaises(ValueError):
                kit.files()


if __name__ == '__main__':
    unittest.main()
