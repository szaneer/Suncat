"""@file
@brief Pin the Windows API surface for both native and cross-compiled builds.

The compiler and the metadata check use an identical set of Microsoft reference
assemblies. No reference assembly or development library ships in the preview.
"""
import hashlib
from io import BytesIO
from pathlib import Path
from urllib.request import urlopen
from zipfile import ZipFile

ASSEMBLIES = ('mscorlib', 'System', 'System.Core', 'System.Drawing', 'System.Windows.Forms',
              'System.Net.Http', 'System.Web.Extensions', 'System.IO.Compression')
NET48 = ('microsoft.netframework.referenceassemblies.net48', '1.0.3', 20997929,
         '8a7e348538e7eb91351696911689f49e3d4f63f8bab517432bbe159b8b1104a2')
CECIL = ('mono.cecil', '0.11.6', 707868,
         'd2a23832aaa948ba9a01acc42b5726e34c5f995958f1b30d45c0e7c70b3a72d5')


def dependency(cache: Path, pin: tuple) -> ZipFile:
    """@brief Read a size-limited NuGet package and verify its digest before any extraction."""
    name, version, length, checksum = pin
    target = cache / f'{name}.{version}.nupkg'
    cached = target.is_file()
    url = f'https://api.nuget.org/v3-flatcontainer/{name}/{version}/{target.name}'
    with (target.open('rb') if cached else urlopen(url, timeout=90)) as stream:
        data = stream.read(length + 1)
    if len(data) != length or hashlib.sha256(data).hexdigest() != checksum:
        raise ValueError(f'Incorrect size or SHA-256 for {target.name}. Check the package in {cache}.')
    if not cached:
        cache.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)
    return ZipFile(BytesIO(data))


def stage(output: Path):
    """@brief Stage only the named compiler inputs. Preserve cached packages for offline builds."""
    cache = output / 'packages'
    folder = output / 'net48'
    folder.mkdir(parents=True, exist_ok=True)
    with dependency(cache, NET48) as refs:
        for name in ASSEMBLIES:
            (folder / (name + '.dll')).write_bytes(refs.read(f'build/.NETFramework/v4.8/{name}.dll'))
    with dependency(cache, CECIL) as tools:
        (output / 'Mono.Cecil.dll').write_bytes(tools.read('lib/net40/Mono.Cecil.dll'))


def references():
    """@brief Exclude the compiler's implicit mscorlib, including Mono-only string overloads."""
    return ['-nostdlib+'] + [f'-r:net48/{name}.dll' for name in ASSEMBLIES]
