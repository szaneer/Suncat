#!/usr/bin/env python3
"""@file
@brief Package or verify the independent, opt-in Suncat Session kit. Never write launcher update metadata.
"""
import argparse
from base64 import b64decode, b64encode
from hashlib import sha256
from io import BytesIO
from pathlib import Path
import re
import sys
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

from cryptography.hazmat.primitives import hashes
from cryptography.hazmat.primitives.asymmetric import padding, rsa

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
import release  # noqa: E402

DOMAIN = 'suncat-session-kit-x64-v1'
VERSION = '1.1.0'
SUPPORTED = ('1.0.0', VERSION)
LAUNCHER = '0f9d0153918f297fb20c7f4fbe61a5af13c9ab74d550d5b52630d9f54553f27a'
EXE = 'Suncat-Session.exe'
ZIP = 'Suncat-Session-Kit.zip'
LIMIT = 4 * 1024 * 1024
FILE_NAMES = {EXE, 'Suncat.exe', 'Start here.txt', 'LICENSE.txt', 'NOTICE.txt'}


def read(file, maximum=LIMIT):
    """@brief Check regular files and bound allocations before packaging or verification."""
    if file.is_symlink() or not file.is_file():
        raise ValueError(f'Missing or linked file {file.name}')
    with file.open('rb') as stream:
        data = stream.read(maximum + 1)
    if not data or len(data) > maximum:
        raise ValueError(f'Unexpected size of {file.name}')
    return data


def fingerprint(data):
    """@brief Compute the public SHA-256 checksum used by each receipt."""
    return sha256(data).hexdigest()


def files():
    """@brief Refuse an unverified rebuild of either Windows executable."""
    result = {
        'Suncat.exe': read(release.BUILD / 'Suncat.exe'),
        EXE: read(release.BUILD / EXE),
        'Start here.txt': read(HERE / 'Start-here.txt'),
        'LICENSE.txt': read(release.ROOT / 'LICENSE'),
        'NOTICE.txt': read(release.ROOT / 'NOTICE'),
    }
    if fingerprint(result['Suncat.exe']) != LAUNCHER:
        raise ValueError('Use the original, metadata-checked Suncat 0.2.2 executable for this kit.')
    for name in ('Suncat.exe', EXE):
        if fingerprint(result[name]) != read(release.BUILD / (name + '.net48.sha256'), 100).decode('ascii').strip():
            raise ValueError('Missing or incorrect .NET Framework build receipt.')
    return result


def bundle(assets):
    """@brief Reproducible portable ZIP. The launcher, its stable record and its updater stay unchanged."""
    if set(assets) != FILE_NAMES or fingerprint(assets['Suncat.exe']) != LAUNCHER:
        raise ValueError('Unexpected kit contents.')
    result = BytesIO()
    with ZipFile(result, 'w') as archive:
        for name, data in sorted(assets.items()):
            entry = ZipInfo(name, (2026, 1, 1, 0, 0, 0))
            entry.create_system = 3
            entry.external_attr = (0o100644 if name.endswith('.txt') else 0o100755) << 16
            if name.endswith('.txt'):
                data = data.replace(b'\r\n', b'\n').replace(b'\n', b'\r\n')
            archive.writestr(entry, data, compress_type=ZIP_DEFLATED, compresslevel=9)
    raw = result.getvalue()
    if len(raw) > LIMIT:
        raise ValueError('Unexpected archive size.')
    return raw


def payload(archive, helper, revision, version=VERSION):
    """@brief Domain separation prevents a kit from being authorized as a Windows launcher."""
    if version not in SUPPORTED or not re.fullmatch('[0-9a-f]{40}', revision) or not 0 < len(archive) <= LIMIT:
        raise ValueError('Invalid release identity.')
    return f'{DOMAIN}\n{version}\n{len(archive)}\n{fingerprint(archive)}\n{fingerprint(helper)}\n{revision}\n'.encode('ascii')


def verify(archive, record, verifier, version=VERSION):
    """@brief Check the signature before parsing any ZIP members. No extraction or execution."""
    if len(record) > 2048 or not 0 < len(archive) <= LIMIT:
        raise ValueError('Unbounded release.')
    parts = record.split(b'\n')
    if len(parts) != 8 or parts[-1] or len(parts[6]) != 512:
        raise ValueError('Malformed record.')
    body = b'\n'.join(parts[:6]) + b'\n'
    verifier.verify(b64decode(parts[6], validate=True), body, padding.PKCS1v15(), hashes.SHA256())
    if (version not in SUPPORTED or parts[0] != DOMAIN.encode('ascii') or parts[1] != version.encode('ascii')
            or parts[2] != str(len(archive)).encode('ascii') or parts[3] != fingerprint(archive).encode('ascii')):
        raise ValueError('The archive or product changed.')
    with ZipFile(BytesIO(archive)) as contents:
        if sorted(contents.namelist()) != sorted(FILE_NAMES) or any(item.file_size > LIMIT for item in contents.infolist()):
            raise ValueError('Incorrect file list.')
        if contents.testzip() or fingerprint(contents.read('Suncat.exe')) != LAUNCHER:
            raise ValueError('Incorrect launcher.')
        revision = parts[5].decode('ascii')
        if body != payload(archive, contents.read(EXE), revision, version):
            raise ValueError('The companion or source changed.')
    return revision


def public():
    """@brief Read only the public release modulus from a trusted clone, never from the downloaded kit."""
    raw = b64decode(read(release.PUBLIC, 2048).strip(), validate=True)
    if fingerprint(raw) != 'c39d7a51463e328ae6b6d0e1f2f421405ee84828e88fdd71fea2a6fcded60a0a':
        raise ValueError('Unexpected project public key.')
    return raw


def main():
    """@brief Build locally, sign only a committed tested build, or verify an independently downloaded kit."""
    parser = argparse.ArgumentParser()
    sub = parser.add_subparsers(dest='command', required=True)
    build = sub.add_parser('build')
    build.add_argument('output', type=Path)
    sign = sub.add_parser('sign')
    sign.add_argument('--key', required=True, type=Path)
    sign.add_argument('--sha256', required=True)
    sign.add_argument('output', type=Path)
    check = sub.add_parser('verify')
    check.add_argument('--version', choices=SUPPORTED, default=VERSION, help='Explicitly select an earlier kit for verification.')
    check.add_argument('kit', type=Path)
    check.add_argument('record', type=Path)
    opts = parser.parse_args()
    if opts.command == 'verify':
        verifier = rsa.RSAPublicNumbers(65537, int.from_bytes(public(), 'big')).public_key()
        revision = verify(read(opts.kit), read(opts.record, 2048), verifier, opts.version)
        print('Verified Session', opts.version, 'and Suncat 0.2.2 from source revision', revision)
        return
    assets = files()
    archive = bundle(assets)
    if opts.command == 'build':
        with opts.output.open('xb') as stream:
            stream.write(archive)
        print(fingerprint(archive), opts.output.name)
        return
    revision, version = release.source()
    if opts.output.exists() or opts.output.resolve().is_relative_to(release.ROOT) or version != '0.2.2':
        raise ValueError('Use a new directory outside the repository and the exact 0.2.2 source.')
    if opts.sha256 != fingerprint(archive):
        raise ValueError('The tested archive does not match the current build.')
    checks = read(HERE.parent / 'SHA256SUMS', 65536).decode('ascii').splitlines()
    if (f'{opts.sha256}  Suncat-Session-Kit-{VERSION}.zip' not in checks
            or f'{fingerprint(assets[EXE])}  Suncat-Session-{VERSION}.exe' not in checks):
        raise ValueError('These checksums have not been published on the source branch.')
    signer = release.load_key(opts.key, opts.output, public())
    body = payload(archive, assets[EXE], revision)
    record = body + b64encode(signer.sign(body, padding.PKCS1v15(), hashes.SHA256())) + b'\n'
    if verify(archive, record, signer.public_key()) != revision:
        raise ValueError('Signature verification failed.')
    opts.output.mkdir(mode=0o700)
    (opts.output / ZIP).write_bytes(archive)
    (opts.output / EXE).write_bytes(assets[EXE])
    (opts.output / 'kit-manifest.txt').write_bytes(record)
    (opts.output / 'SHA256SUMS').write_text(
        f'{fingerprint(archive)}  {ZIP}\n{fingerprint(assets[EXE])}  {EXE}\n', encoding='ascii')
    source = f'{release.REPO}/tree/{revision}/suncat/session'
    (opts.output / 'SOURCE.txt').write_text(
        f'Suncat Session {VERSION} for Windows x64\n{source}\n{release.REPO}/archive/{revision}.zip\n'
        f'{release.REPO}/tree/suncat-releases/windows-x64/0.2.2\n', encoding='ascii')
    print('Verified separate kit signature and exported', revision)


if __name__ == '__main__':
    main()
