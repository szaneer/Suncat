#!/usr/bin/env python3
"""@file
@brief Reproducibly package Suncat's local web resources and build its .NET Framework launcher.

Run npm ci and npm run suncat:build first. The build uses Chromium to rasterize the
project's own SVGs for Windows. The dashboard uses Windows 11's WebView2 runtime.
"""
import argparse
import base64
import hashlib
import os
from pathlib import Path
import shutil
import struct
import subprocess
import sys
from urllib.parse import urlparse
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED

import framework

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
OUT = ROOT / 'cmake-build-suncat'
WEB = OUT / 'web'
RES = OUT / 'resources'
WINDOWS = HERE / 'windows'

NOTICE = """Suncat desktop host · GPL-3.0-only
Based on Sunshine v2026.914.233613 (63d35f702ee9e362e43263742981836ec0710384).
Suncat changes the dashboard and provides a separate Windows launcher and wake helpers.
The official Windows host is fetched from the upstream release and verified before use.
https://github.com/SunshineStream/Sunshine/releases/tag/v2026.914.233613
The optional display interface uses the published SudoVDA protocol.
https://github.com/SudoMaker/SudoVDA
The dashboard window uses the Microsoft WebView2 SDK. See WebView2.txt.
See the accompanying source distribution, NOTICE and license files.
"""


def package():
    """@brief Include the actual runtime libraries' licenses and no machine-specific data."""
    files = {str(p.relative_to(WEB).as_posix()): p.read_bytes() for p in WEB.rglob('*') if p.is_file()}
    pages = ['index', 'pin', 'clients', 'welcome', 'apps', 'config', 'featured', 'logout', 'password', 'troubleshooting']
    assert all(page + '.html' in files for page in pages)
    assert all(name.startswith('assets/suncat-') or name in [p + '.html' for p in pages] for name in files)
    files['notices/Suncat.txt'] = NOTICE.encode()
    files['notices/WebView2.txt'] = (OUT / 'webview/LICENSE.txt').read_bytes()
    for name in ['LICENSE', 'NOTICE']:
        files['notices/' + name + '.txt'] = (ROOT / name).read_bytes()
    for module in ['bootstrap', 'date-fns', 'marked', 'vue3-simple-icons', 'vue-i18n', '@intlify/shared',
                   '@intlify/core-base', '@intlify/message-compiler', 'vue', '@vue/reactivity', '@vue/runtime-core', '@vue/runtime-dom', '@vue/shared',
                   '@lucide/vue', '@fontsource-variable/geist', '@fontsource-variable/geist-mono']:
        files['notices/' + module.replace('/', '-') + '.txt'] = next((ROOT / 'node_modules' / module).glob('LICENSE*')).read_bytes()
    with ZipFile(RES / 'suncat.zip', 'w', compression=ZIP_DEFLATED) as archive:
        for name, contents in sorted(files.items()):
            item = ZipInfo(name, date_time=(2026, 1, 1, 0, 0, 0))
            item.external_attr = 0o644 << 16
            archive.writestr(item, contents, compress_type=ZIP_DEFLATED, compresslevel=9)


def artwork():
    """@brief Render the original vector scene and a multi-size native icon offline."""
    from playwright.sync_api import sync_playwright

    def serve(route):
        """@brief Provide only compiled static resources to the local render."""
        url = urlparse(route.request.url)
        if url.netloc != 'suncat.invalid' or '..' in url.path:
            return route.abort()
        if url.path == '/':
            return route.fulfill(content_type='text/html', body=(WEB / 'welcome.html').read_text())
        if url.path.startswith('/assets/'):
            return route.fulfill(path=WEB / url.path[1:])
        return route.abort()

    with sync_playwright() as p:
        with p.chromium.launch(executable_path=shutil.which('chromium')) as browser:
            page = browser.new_page(viewport={'width': 1080, 'height': 380}, reduced_motion='reduce')
            page.route('**/*', serve)
            page.goto('https://suncat.invalid/')
            scene = page.locator('.scene').evaluate('(svg) => svg.outerHTML')
            mark = (ROOT / 'src_assets/common/assets/web/suncat/mark.svg').read_text()
            # Render in a clean page so the dashboard's strict CSP stays intact.
            page.close()
            page = browser.new_page(viewport={'width': 1080, 'height': 380}, reduced_motion='reduce')
            page.route('**/*', lambda route: route.abort())
            page.set_content('<!doctype html><style>body{margin:0}svg{display:block;width:1080px;height:380px}</style>' + scene)
            assert page.locator('svg').bounding_box() == {'x': 0, 'y': 0, 'width': 1080, 'height': 380}
            page.screenshot(path=RES / 'banner.png')
            entries = []
            for size in [16, 24, 32, 48, 64, 128, 256]:
                # Windows icon DIB entries use bottom-up BGRA with an additional 1-bit mask.
                pixels = page.evaluate("""async ([source, n]) => {
                  const image = new Image(n, n)
                  image.src = 'data:image/svg+xml;charset=utf-8,'+encodeURIComponent(source)
                  await image.decode()
                  const canvas = document.createElement('canvas')
                  canvas.width = canvas.height = n
                  const context = canvas.getContext('2d')
                  context.drawImage(image,0,0,n,n)
                  if (n === 256) return canvas.toDataURL().split(',')[1]
                  const p = context.getImageData(0,0,n,n).data
                  let result = ''
                  for (let y = n-1; y >= 0; y--) for (let x = 0; x < n; x++) {
                    const k = (y*n+x)*4
                    result += String.fromCharCode(p[k+2], p[k+1], p[k], p[k+3])
                  }
                  return btoa(result)
                }""", [mark, size])
                raw = base64.b64decode(pixels)
                if size < 256:
                    header = struct.pack('<IIIHHIIIIII', 40, size, size * 2, 1, 32, 0, len(raw), 0, 0, 0, 0)
                    raw = header + raw + bytes((size + 31) // 32 * 4 * size)
                else:
                    (RES / 'mark.png').write_bytes(raw)
                entries.append((size % 256, raw))
            offset = 6 + len(entries) * 16
            with (RES / 'suncat.ico').open('wb') as output:
                output.write(struct.pack('<HHH', 0, 1, len(entries)))
                for n, data in entries:
                    output.write(struct.pack('<BBBBHHII', n, n, 0, 0, 1, 32, len(data), offset))
                    offset += len(data)
                for _, data in entries:
                    output.write(data)


def compiler_args(tests=False):
    """@brief Target .NET Framework 4.8 and the two pinned WebView2 managed adapters."""
    exe = 'Suncat.Tests.exe' if tests else 'Suncat.exe'
    args = ['-nologo', '-warnaserror+', '-langversion:5', '-platform:x64', '-optimize+',
            '-target:' + ('exe' if tests else 'winexe'), '-out:' + exe,
            '-win32icon:resources/suncat.ico']
    args.extend(framework.references())
    args.extend('-r:webview/' + name + '.dll' for name in framework.WEB_ASSEMBLIES)
    args.extend(['-resource:resources/webview.zip,webview.zip', '-resource:windows/update-key.txt,update-key.txt'])
    for filename in ['suncat.zip', 'banner.png', 'mark.png']:
        args.append('-resource:resources/' + filename + ',' + filename)
    args.extend('windows/' + p.name for p in sorted(WINDOWS.glob('*.cs')))
    if tests:
        args.extend(['-main:Suncat.Checks', 'tests/Checks.cs', 'tests/Onboarding.cs', 'tests/PanelTests.cs',
                     'tests/DesktopTests.cs', 'tests/Upgrade.cs'])
    return args


def prepare(reuse_resources=False):
    """@brief Stage a self-contained native build directory for the chosen compiler."""
    RES.mkdir(exist_ok=True, parents=True)
    framework.stage(OUT)
    with ZipFile(RES / 'webview.zip', 'w') as sdk:
        for path in framework.WEB_FILES:
            name = Path(path).name
            entry = ZipInfo(name, (2026, 1, 1, 0, 0, 0))
            sdk.writestr(entry, (OUT / 'webview' / name).read_bytes(), compress_type=ZIP_DEFLATED, compresslevel=9)
    if not reuse_resources:
        package()
        artwork()
    for folder in ['windows', 'tests']:
        (OUT / folder).mkdir(exist_ok=True)
        for file in (HERE / folder).glob('*.cs'):
            shutil.copy2(file, OUT / folder / file.name)
    shutil.copy2(WINDOWS / 'update-key.txt', OUT / 'windows/update-key.txt')
    for tests, filename in [(False, 'build.rsp'), (True, 'tests.rsp')]:
        (OUT / filename).write_text('\n'.join(compiler_args(tests)) + '\n', encoding='utf-8')
    check = ['-nologo', '-warnaserror+', '-langversion:5', '-out:FrameworkCheck.exe',
             *framework.references(), '-r:Mono.Cecil.dll', 'tests/FrameworkCheck.cs']
    (OUT / 'verify.rsp').write_text('\n'.join(check) + '\n', encoding='utf-8')


def compile_staged(compiler, archive=None):
    """@brief Require a metadata check of the launcher itself, even without the optional installer suite."""
    receipt = OUT / 'Suncat.exe.net48.sha256'
    receipt.unlink(missing_ok=True)
    prefix = [] if os.name == 'nt' else ['mono']
    programs = ['Suncat.exe']
    specs = ['verify.rsp', 'build.rsp']
    if archive:
        programs.append('Suncat.Tests.exe')
        specs.append('tests.rsp')
    for spec in specs:
        # csc requires -noconfig on the command line, outside the response file.
        subprocess.run([compiler, '-noconfig', '@' + spec], check=True, cwd=OUT)
    digest = hashlib.sha256((OUT / 'Suncat.exe').read_bytes()).hexdigest()
    subprocess.run(prefix + [str(OUT / 'FrameworkCheck.exe'), *programs], cwd=OUT, check=True)
    if archive:
        subprocess.run(prefix + [str(OUT / 'Suncat.Tests.exe'), str(archive.resolve())], cwd=OUT, check=True)
    receipt.write_text(digest + '\n', encoding='ascii')
    print('Suncat.exe SHA-256', digest)


def main():
    """@brief Build resources locally, optionally compiling on Windows or Mono."""
    parser = argparse.ArgumentParser()
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument('--resources-only', action='store_true')
    mode.add_argument('--reuse-resources', action='store_true', help='Use previously rendered resources for an isolated compiler.')
    parser.add_argument('--compiler', default=shutil.which('mcs') if os.name != 'nt' else
                        os.path.join(os.environ.get('WINDIR', r'C:\Windows'), 'Microsoft.NET',
                                     'Framework64', 'v4.0.30319', 'csc.exe'))
    parser.add_argument('--test-archive', type=Path, help='Run the portable installer suite using a verified upstream ZIP.')
    args = parser.parse_args()
    prepare(args.reuse_resources)
    print('Resources in', RES)
    if args.resources_only:
        return
    if not args.compiler:
        sys.exit('Install mcs or specify --compiler for a .NET Framework C# compiler.')
    compile_staged(args.compiler, args.test_archive)


if __name__ == '__main__':
    main()
