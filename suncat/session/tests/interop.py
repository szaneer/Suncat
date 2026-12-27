#!/usr/bin/env python3
"""@file
@brief Test managed-to-native marshalling on Linux x86-64 in an isolated, disposable copy of the test assembly.
"""
from pathlib import Path
import platform
import shutil
import subprocess
import tempfile


def main():
    """@brief No DLL mapping is placed beside a shipping executable. No Windows desktop is used."""
    if (platform.system(), platform.machine()) != ('Linux', 'x86_64'):
        raise SystemExit('The native fixture is for Linux x86-64 only.')
    here = Path(__file__).resolve().parent
    out = here.parents[2] / 'cmake-build-suncat'
    exe = 'Suncat-Session.Tests.exe'
    with tempfile.TemporaryDirectory(dir=out, prefix='cmake-build-interop-') as scratch:
        directory = Path(scratch)
        shutil.copyfile(out / exe, directory / exe)
        mock = directory / 'native_fixture.so'
        subprocess.run(['cc', '-std=c11', '-Wall', '-Wextra', '-Werror', '-O2', '-fPIC', '-shared',
                        str(here / 'native_fixture.c'), '-o', str(mock)], check=True)
        maps = ''.join(f'<dllmap dll="{name}.dll" target="native_fixture.so"/>\n'
                       for name in ['cfgmgr32', 'setupapi', 'user32', 'wtsapi32', 'kernel32', 'xinput1_4'])
        (directory / (exe + '.config')).write_text('<configuration>\n' + maps + '</configuration>\n', encoding='ascii')
        subprocess.run(['mono', exe, '--interop'], cwd=directory, check=True)


if __name__ == '__main__':
    main()
