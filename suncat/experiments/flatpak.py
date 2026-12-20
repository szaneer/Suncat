#!/usr/bin/env python3
"""@file
@brief Generate a standalone, pinned SteamOS build of Moonlight Qt with optional Suncat effects.
"""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import urllib.request

import apply

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
ORIGINAL = 'com.moonlight_stream.Moonlight'
APP = 'io.github.szaneer.SuncatLab'
REVISION = '5da6d15a704403ac4f295b0aa06c2f7f2c85e905'
URL = f'https://raw.githubusercontent.com/flathub/{ORIGINAL}/{REVISION}/{ORIGINAL}.json'
SHA256 = '79f785d0b234ed3c48cbe620f9dd02e8e4683405f127f6e64db15a4d46388b59'
LICENSES = {
    'libplacebo': ['LICENSE', '3rdparty/fast_float/LICENSE-MIT'],
    'SDL3': ['LICENSE.txt'],
    'SDL2-compat': ['LICENSE.txt'],
    'SDL2_ttf': ['LICENSE.txt', 'external/freetype/docs/FTL.TXT', 'external/harfbuzz/COPYING'],
    'dav1d': ['COPYING'],
    'ffmpeg': ['COPYING.LGPLv2.1', 'LICENSE.md'],
    'moonlight': ['LICENSE', 'app/SDL_GameControllerDB/LICENSE', 'qmdnsengine/qmdnsengine/LICENSE.txt',
                  'moonlight-common-c/moonlight-common-c/LICENSE.txt',
                  'moonlight-common-c/moonlight-common-c/enet/LICENSE',
                  'moonlight-common-c/moonlight-common-c/nanors/LICENSE'],
    'gamescope-wsi': ['LICENSE', 'subprojects/vkroots/LICENSE', 'subprojects/glm/copying.txt',
                      'subprojects/stb/LICENSE']
}
METAINFO = f"""<?xml version="1.0" encoding="UTF-8"?>
<component type="desktop-application">
  <id>{APP}</id>
  <metadata_license>CC0-1.0</metadata_license>
  <project_license>GPL-3.0-or-later</project_license>
  <name>Suncat Lab</name>
  <summary>Experiment with local camera motion and image reconstruction in streamed games</summary>
  <description>
    <p>An independent experimental build of Moonlight Qt 6.2.0 with optional Vulkan effects for SDR.
    Both effects are off by default. Pair this app separately from Moonlight.</p>
  </description>
  <launchable type="desktop-id">{APP}.desktop</launchable>
  <url type="homepage">https://github.com/szaneer/Suncat/tree/suncat/suncat/experiments</url>
  <categories><category>Game</category><category>Network</category></categories>
</component>
"""


def recipe(offline=None):
    """@brief Accept only the audited Flathub recipe, including when reading a local copy."""
    if offline is None:
        with urllib.request.urlopen(URL, timeout=30) as response:
            raw = response.read(65536)
    else:
        raw = offline.read_bytes()
    if hashlib.sha256(raw).hexdigest() != SHA256:
        raise ValueError('Unknown Flathub recipe. Check the pinned revision and checksum.')
    return json.loads(raw)


def generate(dest, data):
    """@brief Preserve the pinned dependencies. Keep the installed sandbox distinct from Moonlight."""
    modules = {m['name']: m for m in data['modules']}
    client = modules['moonlight']
    if data['app-id'] != ORIGINAL or client['sources'][0]['commit'] != apply.REVISION:
        raise ValueError('Expected Moonlight Qt 6.2.0')
    dest.mkdir(parents=True, exist_ok=False)
    apply.headers(dest)
    shutil.copyfile(apply.PATCH, dest / apply.PATCH.name)
    shutil.copyfile(ROOT / 'src_assets/common/assets/web/suncat/mark.svg', dest / 'suncat.svg')
    (dest / 'suncat.metainfo.xml').write_text(METAINFO, encoding='utf-8')
    data['app-id'] = APP
    data['build-options'] = {'strip': True}
    data['rename-desktop-file'] = ORIGINAL + '.desktop'
    data['finish-args'].remove('--device=all')
    data['finish-args'].extend(['--require-version=1.15.6', '--device=dri', '--device=input'])
    for module, files in LICENSES.items():
        modules[module]['post-install'] = [
            f'install -Dm644 "/run/build/{module}/{path}" "/app/share/licenses/{module}/{path}"'
            for path in files
        ]
    client['sources'].append({'type': 'patch', 'path': apply.PATCH.name, 'strip-components': 1})
    for path in sorted(dest.glob('*.hpp')):
        client['sources'].append({'type': 'file', 'path': path.name, 'dest': 'app/streaming/suncat'})
    client['sources'].extend([
        {'type': 'file', 'path': 'suncat.svg'},
        {'type': 'file', 'path': 'suncat.metainfo.xml'},
        {'type': 'shell', 'commands': [
            f"""sed -i 's/{ORIGINAL.replace(".", "[.]")}/{APP}/g' app/main.cpp""",
            f"""sed -i 's/^Name=Moonlight$/Name=Suncat Lab/' app/deploy/linux/{ORIGINAL}.desktop""",
            'cp suncat.svg app/res/moonlight.svg'
        ]}
    ])
    client['post-install'].extend([
        f'mv /app/share/metainfo/{ORIGINAL}.appdata.xml /app/share/metainfo/{APP}.metainfo.xml',
        f'install -m644 suncat.metainfo.xml /app/share/metainfo/{APP}.metainfo.xml'
    ])
    manifest = dest / (APP + '.json')
    manifest.write_text(json.dumps(data, indent=2) + '\n', encoding='utf-8')
    return manifest


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('destination', type=Path, help='New folder for the recipe and sources')
    parser.add_argument('--manifest', type=Path, help='Optional already-downloaded original manifest')
    args = parser.parse_args()
    print(generate(args.destination, recipe(args.manifest)))
