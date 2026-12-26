#!/usr/bin/env python3
"""@file
@brief Build Suncat.app for Apple silicon from pinned Moonlight Qt sources in a fresh directory.
"""
import argparse
import hashlib
from io import BytesIO
import os
from pathlib import Path
import platform
import plistlib
import re
import shutil
import stat
import subprocess
import sys
import tempfile
from urllib.parse import urlparse
from urllib.request import HTTPRedirectHandler, build_opener
from zipfile import ZipFile

HERE = Path(__file__).resolve().parent
QT_REV = 'de2467e433821664cdd2224aad8c89a625be1ad9'
COMMON = 'moonlight-common-c/moonlight-common-c'
MODULES = (
    ('', 'moonlight-stream/moonlight-qt', QT_REV),
    ('app/SDL_GameControllerDB', 'gabomdq/SDL_GameControllerDB', '8d9fefd7b810f2541f78cc7a8ccbd185bc84c7a5'),
    (COMMON, 'moonlight-stream/moonlight-common-c', 'f900dd4767759c7b9d0e93bcea666b55c69ea62f'),
    (COMMON + '/enet', 'cgutman/enet', 'aca87840b57f045a1f7f9299e4b1b9b8e2a5e2f1'),
    (COMMON + '/nanors', 'sleepybishop/nanors', 'b1e3c22ca0cdc0bb83e3cd6ed1a2fc77869ed99a'),
    ('qmdnsengine/qmdnsengine', 'cgutman/qmdnsengine', '920c097ffa742e2968290f15d4dde6693aec02e5'),
)
ASSET = 'https://github.com/moonlight-stream/moonlight-qt-deps/releases/download/v19/macOS-universal.zip'
SIZE = 28982451
DIGEST = '39fab7c95f5d513a6eb3bb19c66f1ae66bbf41dfe4118f82fabe3b46cc502d17'
BUNDLE = 'io.github.szaneer.Suncat'
CACHE = Path.home() / 'Library' / 'Caches' / BUNDLE
EXTRA = (
    'backend/suncatkeychain.cpp', 'backend/suncatkeychain.h',
    'backend/suncatwake.cpp', 'backend/suncatwake.h', 'gui/SuncatWakeSheet.qml',
    'gui/Endpoint.js', 'gui/SuncatButton.qml', 'gui/SuncatComputer.qml', 'gui/SuncatConnect.qml',
    'gui/SuncatHome.qml', 'gui/SuncatPair.qml', 'gui/SuncatQuality.qml',
    'res/banner.png', 'res/mark.png', 'suncat.icns',
)


def run(cwd, *args, capture=False, env=None):
    """@brief Invoke only explicit argument vectors and treat a tool failure as a build failure."""
    result = subprocess.run([str(x) for x in args], cwd=cwd, env=env, check=True,
                            stdout=subprocess.PIPE if capture else None)
    return result.stdout


def unpack(blob, destination, allowed=None):
    """@brief Extract only regular files into a new tree, rejecting links, overwrites and path aliases."""
    with ZipFile(BytesIO(blob)) as archive:
        total = 0
        for item in archive.infolist():
            parts = item.filename.rstrip('/').split('/')
            kind = stat.S_IFMT(item.external_attr >> 16)
            total += item.file_size
            if (total > 250 * 1024 * 1024 or kind not in (0, stat.S_IFDIR, stat.S_IFREG)
                    or any(p in ('', '.', '..') or p.lower() == '.git' or '\\' in p or ':' in p for p in parts)
                    or (allowed is not None and parts[0] not in allowed)):
                raise ValueError('Invalid source archive entry.')
            if item.is_dir():
                continue
            target = destination.joinpath(*parts)
            target.parent.mkdir(parents=True, exist_ok=True)
            if target.parent.resolve() != target.parent.absolute():
                raise ValueError('A link was found in the staging tree.')
            with archive.open(item) as source, target.open('xb') as output:
                shutil.copyfileobj(source, output)
            if item.external_attr >> 16 & 0o111 or target.suffix == '.dylib':
                target.chmod(0o755)


class ReleaseRedirect(HTTPRedirectHandler):
    """@brief Follow only GitHub's release-asset CDN over HTTPS."""

    def redirect_request(self, req, fp, code, msg, headers, newurl):
        """@brief Validate the CDN authority without forwarding any credentials."""
        url = urlparse(newurl)
        if url.scheme != 'https' or url.netloc != 'release-assets.githubusercontent.com':
            raise ValueError('Unexpected dependency download redirect.')
        return super().redirect_request(req, fp, code, msg, headers, newurl)


def dependencies(destination, archive=None):
    """@brief Validate the exact v19 universal archive before reading any headers or libraries."""
    if archive is None:
        with build_opener(ReleaseRedirect()).open(ASSET, timeout=90) as response:
            data = response.read(SIZE + 1)
    else:
        with archive.open('rb') as source:
            data = source.read(SIZE + 1)
    if len(data) != SIZE or hashlib.sha256(data).hexdigest() != DIGEST:
        raise ValueError('The macOS dependency archive did not match the pinned release.')
    unpack(data, destination, {'lib', 'include'})


def sources(work, checkout=None):
    """@brief Export committed Git objects only. Ignore working tree modifications and never change a local checkout."""
    src = work / 'source'
    src.mkdir()
    for relative, repository, commit in MODULES:
        print('Verifying', repository, commit[:12], flush=True)
        if checkout is None:
            local = work / ('git-' + repository.split('/')[1])
            run(work, 'git', 'init', '--bare', '-q', local)
            run(local, 'git', '-c', 'protocol.allow=never', '-c', 'protocol.https.allow=always',
                'fetch', '--quiet', '--no-tags', '--depth=1', 'https://github.com/' + repository + '.git', commit)
        else:
            local = checkout / relative
        actual = run(local, 'git', '--no-replace-objects', 'rev-parse', '--verify', commit + '^{commit}',
                     capture=True).decode().strip()
        if actual != commit:
            raise ValueError('Unexpected Moonlight source revision.')
        blob = run(local, 'git', '--no-replace-objects', 'archive', '--format=zip', commit, capture=True)
        unpack(blob, src / relative)
    environment = dict(os.environ, GIT_CEILING_DIRECTORIES=str(work))
    for option in ('--check', '--stat'):
        run(src, 'git', 'apply', '--no-index', option, '--whitespace=error', HERE / 'client.patch',
            capture=True, env=environment)
    run(src, 'git', 'apply', '--no-index', '--whitespace=error', HERE / 'client.patch', env=environment)
    for filename in EXTRA:
        target = src / 'app' / filename
        if target.exists():
            raise ValueError('Overlay would overwrite an unexpected source file.')
        shutil.copyfile(HERE / 'client' / filename, target)
    info = plistlib.loads((src / 'app/Info.plist').read_bytes())
    if info['CFBundleIdentifier'] != BUNDLE or info['CFBundleExecutable'] != 'Suncat':
        raise ValueError('Unexpected app identity.')
    return src


def qt_tools(explicit=None):
    """@brief Find a single Qt installation that supplies qmake, its QML runtime and macdeployqt."""
    candidates = [explicit] if explicit else [
        Path.home() / 'Qt/6.11.2/macos/bin/qmake',
        Path('/opt/homebrew/opt/qt/bin/qmake'),
        Path('/opt/homebrew/opt/qtbase/bin/qmake'),
        *[Path(shutil.which(x)) for x in ('qmake6', 'qmake') if shutil.which(x)],
    ]
    for qmake in candidates:
        if not qmake.is_file():
            continue
        version = run(HERE, qmake, '-query', 'QT_VERSION', capture=True).decode().strip()
        if not re.fullmatch(r'6\.(8|9|10|11)\.\d+', version):
            continue
        folder = Path(run(HERE, qmake, '-query', 'QT_INSTALL_BINS', capture=True).decode().strip())
        deploy = folder / 'macdeployqt'
        if deploy.is_file():
            return qmake, deploy
    raise RuntimeError('Install Qt for macOS 6.11.2 with Qt Quick, SVG and macdeployqt. Set --qmake for a custom location.')


def build(work, src, tools, jobs):
    """@brief Build the actual Apple silicon app and verify the local code signature before handing it back."""
    qmake, deploy = tools
    build_dir = work / 'cmake-build-qt'
    build_dir.mkdir()
    run(build_dir, qmake, src / 'moonlight-qt.pro', 'QMAKE_APPLE_DEVICE_ARCHS=arm64')
    run(build_dir, 'make', '-j' + str(jobs), 'release')
    app = build_dir / 'app/Suncat.app'
    executable = app / 'Contents/MacOS/Suncat'
    run(build_dir, '/usr/bin/lipo', executable, '-verify_arch', 'arm64')
    run(build_dir, deploy, app, '-qmldir=' + str(src / 'app/gui'), '-appstore-compliant')
    resources = app / 'Contents/Resources'
    shutil.copyfile(src / 'LICENSE', resources / 'Moonlight-LICENSE.txt')
    shutil.copyfile(HERE / 'README.md', resources / 'Suncat-README.md')
    info = plistlib.loads((app / 'Contents/Info.plist').read_bytes())
    if (info['CFBundleIdentifier'] != BUNDLE or info['CFBundleShortVersionString'] != '0.1.0'
            or not (resources / 'suncat.icns').is_file()):
        raise RuntimeError('Unexpected application metadata.')
    # Local development signature. Distribution requires Developer ID and notarization separately.
    run(build_dir, '/usr/bin/codesign', '--force', '--deep', '--sign', '-', app)
    run(build_dir, '/usr/bin/codesign', '--verify', '--strict', '--deep', app)
    return app


def main():
    """@brief Offer source-only verification on Linux and a local build on an Apple silicon Mac."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--work-parent', type=Path, help='Parent of a new private cmake-build directory')
    parser.add_argument('--source', type=Path, help='Local Moonlight checkout with all pinned submodules')
    parser.add_argument('--archive', type=Path, help='Local macOS-universal.zip from moonlight-qt-deps v19')
    parser.add_argument('--qmake', type=Path)
    parser.add_argument('--prepare-only', action='store_true', help='Verify inputs and generate source without compiling')
    parser.add_argument('--jobs', type=int, choices=range(1, 33), default=min(8, os.cpu_count() or 2))
    parser.add_argument('--reveal', action='store_true', help='Reveal the verified local build in Finder')
    args = parser.parse_args()
    mac = platform.system() == 'Darwin' and platform.machine() == 'arm64'
    if not args.prepare_only and not mac:
        raise SystemExit('The app build needs an Apple silicon Mac. Use --prepare-only for a source check.')
    if not args.prepare_only:
        run(HERE, 'xcrun', '--sdk', 'macosx', '--show-sdk-path')
        tools = qt_tools(args.qmake)
    parent = (args.work_parent or (CACHE if mac else HERE)).expanduser().resolve()
    if not args.prepare_only and re.search(r'[^a-zA-Z0-9_./-]', str(parent)):
        raise SystemExit('Choose a --work-parent with a simple path and no spaces for the upstream qmake scripts.')
    parent.mkdir(exist_ok=True, parents=True)
    work = Path(tempfile.mkdtemp(prefix='cmake-build-suncat-', dir=parent))
    print('Working directory', work, flush=True)
    src = sources(work, args.source)
    dependencies(src / 'libs/mac', args.archive)
    if args.prepare_only:
        print('Verified source and macOS dependencies', src)
        return
    app = build(work, src, tools, args.jobs)
    print('Built and verified', app)
    if args.reveal:
        run(work, '/usr/bin/open', '-R', app)


if __name__ == '__main__':
    try:
        main()
    except (OSError, RuntimeError, ValueError, subprocess.CalledProcessError) as error:
        sys.exit('Suncat build stopped. ' + str(error))
