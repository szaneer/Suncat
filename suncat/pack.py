#!/usr/bin/env python3
"""@file
@brief Bundle the unsigned Windows preview, license and instructions with deterministic ZIP metadata.
"""
import argparse
from hashlib import sha256
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent


def bundle(destination, files):
    """@brief Assemble only named deliverables. No saved configs, keys or test logs are eligible."""
    launcher = files['Suncat.exe']
    data_exe = launcher.read_bytes()
    receipt = launcher.with_suffix('.exe.net48.sha256')
    if not receipt.is_file() or receipt.read_text(encoding='ascii').strip() != sha256(data_exe).hexdigest():
        raise ValueError('Rebuild with suncat/build.py to verify this launcher against .NET Framework 4.8.')
    destination.parent.mkdir(parents=True, exist_ok=True)
    with ZipFile(destination, 'w') as output:
        for name, item in sorted(files.items()):
            data = data_exe if name == 'Suncat.exe' else item.read_bytes()
            if name.endswith(('.txt', '.cmd')):
                data = data.replace(b'\r\n', b'\n').replace(b'\n', b'\r\n')
            entry = ZipInfo(name, (2026, 1, 1, 0, 0, 0))
            entry.external_attr = (0o755 if name.endswith(('.exe', '.command', '.sh', '.py')) else 0o644) << 16
            output.writestr(entry, data, compress_type=ZIP_DEFLATED, compresslevel=9)
    with ZipFile(destination) as archive:
        if archive.testzip() or sorted(archive.namelist()) != sorted(files):
            raise RuntimeError('Invalid delivery archive')
    print(sha256(destination.read_bytes()).hexdigest(), destination.name)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path, nargs='?', default=ROOT / 'cmake-build-suncat' / 'Suncat-Windows.zip')
    args = parser.parse_args()
    bundle(args.output, {
        'Suncat.exe': ROOT / 'cmake-build-suncat' / 'Suncat.exe',
        'Suncat-Check.cmd': HERE / 'windows' / 'Suncat-Check.cmd',
        'Start here.txt': HERE / 'windows' / 'Start-here.txt',
        'LICENSE.txt': ROOT / 'LICENSE',
        'NOTICE.txt': ROOT / 'NOTICE',
    })
