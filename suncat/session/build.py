#!/usr/bin/env python3
"""@file
@brief Build the optional Windows companion against the launcher's pinned .NET 4.8 references.

Run suncat/build.py --resources-only first to render the icon and stage the dependency cache.
The compiler and all fixture processes can run offline. They never start a driver installer.
"""
import argparse
from hashlib import sha256
import os
from pathlib import Path
import shutil
import subprocess
import sys

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
OUT = ROOT / 'cmake-build-suncat'
sys.path.insert(0, str(HERE.parent))
import framework  # noqa: E402

SHARED = ('Access', 'DisplayLease', 'DisplayTarget', 'HostConfig', 'HostSession', 'Package', 'PanelReport', 'ProgramSurface',
          'Release', 'RouteCheck', 'UpdateStore', 'VpnInstaller', 'VpnStatus')
APP = 'Suncat-Session.exe'
TESTS = 'Suncat-Session.Tests.exe'


def arguments(tests):
    """@brief All source paths are relative to the build directory and independent of the current shell."""
    args = ['-nologo', '-warnaserror+', '-langversion:5', '-platform:x64', '-optimize+', *framework.references(),
            '-win32icon:resources/suncat.ico', '-resource:resources/mark.png,mark.png',
            '-resource:../suncat/windows/update-key.txt,update-key.txt']
    args.extend('../suncat/windows/' + name + '.cs' for name in SHARED)
    args.extend('../suncat/session/' + file.name for file in sorted(HERE.glob('*.cs')))
    if tests:
        args.extend(['-target:exe', '-out:' + TESTS, '-main:Suncat.SessionChecks',
                     '../suncat/session/tests/SessionChecks.cs'])
    else:
        args.extend(['-target:winexe', '-out:' + APP, '-main:Suncat.Program'])
    return args


def main():
    """@brief Always check managed metadata. Run optional tests with synthetic displays and inputs."""
    parser = argparse.ArgumentParser()
    parser.add_argument('--compiler', default=shutil.which('mcs') if os.name != 'nt' else
                        os.path.join(os.environ.get('WINDIR', r'C:\Windows'), 'Microsoft.NET',
                                     'Framework64', 'v4.0.30319', 'csc.exe'))
    parser.add_argument('--test', action='store_true', help='Test without invoking native device functions.')
    parser.add_argument('--forms', action='store_true', help='Also exercise controls on a dedicated Linux Xvfb.')
    parser.add_argument('--packages', type=Path, help='Directory with Suncat-0.2.2.exe and both original vendor files.')
    opts = parser.parse_args()
    if not opts.compiler:
        parser.error('Install a .NET Framework C# compiler or specify --compiler.')
    if not all((OUT / 'resources' / file).is_file() for file in ('suncat.ico', 'mark.png')):
        parser.error('Run python3 suncat/build.py --resources-only first.')
    receipt = OUT / (APP + '.net48.sha256')
    receipt.unlink(missing_ok=True)
    framework.stage(OUT)
    verify = ['-nologo', '-warnaserror+', '-langversion:5', '-out:Session.FrameworkCheck.exe',
              *framework.references(), '-r:Mono.Cecil.dll', '../suncat/tests/FrameworkCheck.cs']
    specs = {'session-check.rsp': verify, 'session.rsp': arguments(False)}
    programs = [APP]
    if opts.test or opts.forms or opts.packages:
        programs.append(TESTS)
        specs['session-tests.rsp'] = arguments(True)
    for filename, args in specs.items():
        (OUT / filename).write_text('\n'.join(args) + '\n', encoding='utf-8')
        subprocess.run([opts.compiler, '-noconfig', '@' + filename], cwd=OUT, check=True)
    prefix = [] if os.name == 'nt' else ['mono']
    digest = sha256((OUT / APP).read_bytes()).hexdigest()
    subprocess.run([*prefix, 'Session.FrameworkCheck.exe', *programs], cwd=OUT, check=True)
    if TESTS in programs:
        cmd = [*prefix, TESTS]
        if opts.packages:
            cmd.extend(['--packages', str(opts.packages.resolve())])
        if opts.forms:
            if os.name == 'nt':
                parser.error('--forms is for an isolated Linux desktop.')
            cmd = ['xvfb-run', '-a', '-s', '-screen 0 1366x900x24', *cmd, '--forms']
        subprocess.run(cmd, cwd=OUT, check=True)
    if digest != sha256((OUT / APP).read_bytes()).hexdigest():
        raise ValueError('The build output changed during verification.')
    receipt.write_text(digest + '\n', encoding='ascii')
    print(APP, 'SHA-256', digest)


if __name__ == '__main__':
    main()
