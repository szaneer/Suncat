#!/usr/bin/env python3
"""@file
@brief Render the app bundle's icon from the Suncat vector mark. No downloaded images or fonts.
"""
from base64 import b64decode
from pathlib import Path
import shutil
from struct import pack

from playwright.sync_api import sync_playwright

HERE = Path(__file__).resolve().parent
SOURCE = HERE.parents[1] / 'src_assets/common/assets/web/suncat/mark.svg'


def chunk(kind, data):
    """@brief An ICNS component includes its own tag and byte length."""
    return kind.encode('ascii') + pack('>I', len(data) + 8) + data


def create():
    """@brief Draw macOS icon representations at native sizes including double-density variants."""
    inside = SOURCE.read_text().split('>', 1)[1].split('</svg>')[0]
    svg = '''<svg xmlns="http://www.w3.org/2000/svg" width="1024" height="1024" viewBox="0 0 1024 1024">
    <defs>
      <linearGradient id="tone" x1="0" y1="0" x2=".3" y2="1">
        <stop stop-color="#26535b"/><stop offset="1" stop-color="#081822"/>
      </linearGradient>
    </defs>
    <rect x="100" y="100" width="824" height="824" rx="188" fill="url(#tone)" stroke="#346571" stroke-width="4"/>
    <g transform="translate(166.4 159) scale(14.4)">''' + inside + '</g></svg>'
    kinds = {'icp4': 16, 'icp5': 32, 'icp6': 64, 'ic07': 128, 'ic08': 256, 'ic09': 512,
             'ic10': 1024, 'ic11': 32, 'ic12': 64, 'ic13': 256, 'ic14': 512}
    icons = {}
    with sync_playwright() as playwright:
        with playwright.chromium.launch(executable_path=shutil.which('chromium')) as browser:
            page = browser.new_page()
            page.route('**/*', lambda route: route.abort())
            for size in sorted(set(kinds.values())):
                data = page.evaluate("""async ([source, n]) => {
                    const image = new Image(n, n)
                    image.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(source)
                    await image.decode()
                    const canvas = document.createElement('canvas')
                    canvas.width = canvas.height = n
                    canvas.getContext('2d').drawImage(image, 0, 0, n, n)
                    return canvas.toDataURL().split(',')[1]
                }""", [svg, size])
                icons[size] = b64decode(data, validate=True)
    (HERE / 'client/suncat.icns').write_bytes(chunk('icns', b''.join(chunk(kind, icons[size])
                                                                  for kind, size in kinds.items())))


if __name__ == '__main__':
    create()
