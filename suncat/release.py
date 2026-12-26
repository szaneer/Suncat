#!/usr/bin/env python3
"""@file
@brief Sign a tested Windows build in a separate private staging directory. Never publish or start a program.
"""
import argparse
from base64 import b64decode, b64encode
from hashlib import sha256
from io import BytesIO
import os
from pathlib import Path
import re
import stat
import subprocess
from zipfile import ZipFile

from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import padding, rsa

ROOT = Path(__file__).resolve().parents[1]
WINDOWS = ROOT / 'suncat/windows'
BUILD = ROOT / 'cmake-build-suncat'
REPO = 'https://github.com/szaneer/Suncat'
PRODUCT = 'suncat-windows-x64-v1'
MAX_SIZE = 16 * 1024 * 1024
PUBLIC = WINDOWS / 'update-key.txt'


def git(*args):
    """@brief Read local Git metadata only. The signing process has no network steps."""
    return subprocess.check_output(['git', *args], cwd=ROOT, text=True).strip()


def source():
    """@brief Require a committed, published source revision and a matching portable build."""
    revision = git('rev-parse', 'HEAD')
    if git('status', '--porcelain') or git('rev-parse', 'refs/remotes/origin/suncat') != revision:
        raise ValueError('Commit, test and publish the clean suncat source before signing.')
    code = (WINDOWS / 'Program.cs').read_text(encoding='utf-8')
    version, = re.findall(r'^\s*internal const string Release = "([0-9.]+)";', code, re.M)
    return revision, version


def modulus(key):
    """@brief Return the exact big-endian RSA modulus used by Release.cs."""
    if not isinstance(key, rsa.RSAPrivateKey) or key.key_size != 3072:
        raise ValueError('Expected the 3072-bit Windows release key.')
    public = key.public_key().public_numbers()
    if public.e != 65537:
        raise ValueError('Unexpected public exponent.')
    return public.n.to_bytes(384, 'big')


def load_key(path, output, public):
    """@brief Refuse keys in the repository, export directory, shared files or links."""
    resolved = path.resolve(strict=True)
    mode = path.lstat()
    if (not stat.S_ISREG(mode.st_mode) or mode.st_nlink != 1 or mode.st_size > 16384
            or resolved.is_relative_to(ROOT) or resolved.is_relative_to(output.resolve())
            or not hasattr(os, 'getuid') or mode.st_uid != os.getuid() or mode.st_mode & 0o077
            or resolved.parent.stat().st_mode & 0o077):
        raise ValueError('Use a private, owner-only key and directory outside the checkout and export path.')
    key = serialization.load_pem_private_key(resolved.read_bytes(), password=None)
    if modulus(key) != public:
        raise ValueError('The release signer does not match the embedded public key.')
    return key


def message(version, revision, data):
    """@brief Encode the six-line format with the same bounds and canonical integers as the launcher."""
    if (not re.fullmatch(r'(?:0|[1-9][0-9]{0,4})(?:\.(?:0|[1-9][0-9]{0,4})){2}', version)
            or any(int(v) > 65534 for v in version.split('.'))
            or not re.fullmatch(r'[0-9a-f]{40}', revision) or not 0 < len(data) <= MAX_SIZE):
        raise ValueError('Invalid Windows release fields.')
    return f'{PRODUCT}\n{version}\n{len(data)}\n{sha256(data).hexdigest()}\n{revision}\n'.encode('ascii')


def sign_record(key, version, revision, data):
    """@brief Sign the product, release version, exact length, digest and source commit including the final LF."""
    modulus(key)
    payload = message(version, revision, data)
    signature = key.sign(payload, padding.PKCS1v15(), hashes.SHA256())
    key.public_key().verify(signature, payload, padding.PKCS1v15(), hashes.SHA256())
    return payload + b64encode(signature) + b'\n'


def artifacts(version, public):
    """@brief Recheck the build receipt, public key, version marker and the entire five-file bundle."""
    exe = (BUILD / 'Suncat.exe').read_bytes()
    digest = (BUILD / 'Suncat.exe.net48.sha256').read_text(encoding='ascii').strip()
    if (sha256(exe).hexdigest() != digest or not exe.startswith(b'MZ') or b64encode(public) not in exe
            or (version + '.0').encode('utf-16-le') not in exe):
        raise ValueError('Rebuild the verified launcher with the matching version and key.')
    archive = (BUILD / 'Suncat-Windows.zip').read_bytes()
    sources = {'LICENSE.txt': ROOT / 'LICENSE', 'NOTICE.txt': ROOT / 'NOTICE',
               'Start here.txt': WINDOWS / 'Start-here.txt', 'Suncat-Check.cmd': WINDOWS / 'Suncat-Check.cmd'}
    expected = {name: path.read_bytes().replace(b'\r\n', b'\n').replace(b'\n', b'\r\n')
                for name, path in sources.items()}
    expected['Suncat.exe'] = exe
    with ZipFile(BytesIO(archive)) as bundle:
        if (sorted(bundle.namelist()) != sorted(expected) or
                any(bundle.getinfo(name).file_size != len(data) or bundle.read(name) != data
                    for name, data in expected.items())):
            raise ValueError('The Windows ZIP does not match the checkout and verified launcher.')
    return {'Suncat.exe': exe, 'Suncat-Windows.zip': archive}


def export(output, version, revision, files, record):
    """@brief Export into a new directory. No credentials, working tree, local profiles or logs are included."""
    output.mkdir(parents=False, exist_ok=False)
    platform = output / 'windows-x64'
    directory = platform / version
    directory.mkdir(parents=True)
    documents = {
        'manifest.txt': record,
        'SHA256SUMS': ''.join(f'{sha256(data).hexdigest()}  {name}\n'
                              for name, data in sorted(files.items())).encode('ascii'),
        'SOURCE.txt': (f'Suncat {version} for Windows x64\n{REPO}/tree/{revision}\n'
                       f'{REPO}/archive/{revision}.zip\n{REPO}/blob/{revision}/suncat/README.md\n').encode('ascii'),
    }
    for name, data in {**files, **documents}.items():
        (directory / name).write_bytes(data)
    for name in ('LICENSE', 'NOTICE'):
        (output / name).write_bytes((ROOT / name).read_bytes())
    (output / 'WebView2-LICENSE.txt').write_bytes((BUILD / 'webview/LICENSE.txt').read_bytes())
    (output / '.gitattributes').write_text('* -text\n', encoding='ascii')
    (output / 'README.md').write_text(
        f'# Suncat {version} for Windows 11 x64\n\n'
        f'[Source and build guide]({REPO}/tree/{revision}/suncat) · '
        f'[Downloads and SHA-256 checksums](windows-x64/{version}) · '
        f'[Release signature format]({REPO}/blob/{revision}/suncat/windows/Updates.md)\n\n'
        'The Windows launcher is a preview without an Authenticode publisher signature. '
        'Keep Windows protection enabled. The updater verifies the signed manifest and executable. '
        'A 0.1.x launcher requires a one-time manual upgrade. Finish your stream and exit the old '
        'launcher before opening the new copy. Keep your existing config folder.\n\n'
        'Source for every build is linked in its SOURCE.txt. Suncat uses GPLv3. '
        'Microsoft WebView2 components are distributed under the accompanying license. '
        'Third-party notices are also embedded in the launcher.\n', encoding='utf-8')
    (platform / 'stable.txt').write_bytes(record)


def main():
    """@brief Require explicit paths and an independent confirmation of the tested file digest."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--key', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--sha256', required=True, help='SHA-256 from the tested executable')
    args = parser.parse_args()
    if args.output.exists() or args.output.resolve().is_relative_to(ROOT):
        raise ValueError('Choose a new release directory outside the source checkout.')
    revision, version = source()
    public = b64decode(PUBLIC.read_bytes().strip(), validate=True)
    files = artifacts(version, public)
    if sha256(files['Suncat.exe']).hexdigest() != args.sha256:
        raise ValueError('The executable differs from the tested digest.')
    key = load_key(args.key, args.output, public)
    record = sign_record(key, version, revision, files['Suncat.exe'])
    export(args.output, version, revision, files, record)
    print(f'Staged Suncat {version} from {revision}. Verify the exported record before publication.')


if __name__ == '__main__':
    main()
