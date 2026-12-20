#!/usr/bin/env python3
"""@file
@brief Build a single offline HTML file from the GLSL and controller experiments.
"""
import argparse
from base64 import b64encode
from hashlib import sha256
import json
from pathlib import Path
import re

HERE = Path(__file__).resolve().parent
EXP = HERE.parent
ROOT = EXP.parents[1]


def encoded(raw):
    """@brief Return an ASCII base64 string suitable for CSP hashes or data URLs."""
    return b64encode(raw).decode('ascii')


def parameters(shader):
    """@brief Extract the actual shader coefficients instead of shipping a duplicate model."""
    def vector(raw):
        """@brief Read exactly four GLSL coefficients."""
        values = [float(value) for value in raw.split(',')]
        if len(values) != 4:
            raise ValueError('Invalid vec4')
        return values

    input_matrix = [[None]*12 for _ in range(8)]
    output_matrix = [None]*12
    for row, col, values in re.findall(r'h(\d) \+= d(\d) \* vec4\((.+?)\);', shader):
        start = int(row)*4
        input_matrix[int(col)][start:start+4] = vector(values)
    for row, part, values in re.findall(r'outY \+= h(\d)\.([xyzw]) \* vec4\((.+?)\);', shader):
        output_matrix[int(row)*4+'xyzw'.index(part)] = vector(values)
    if None in output_matrix or any(None in row for row in input_matrix):
        raise ValueError('Incomplete model in upscale.glsl')
    return {'input': input_matrix, 'output': output_matrix}


def build(output):
    """@brief Combine original environment, physical camera model, embedded assets and no remote code."""
    directory = ROOT/'node_modules/@fontsource-variable/geist'
    font = encoded((directory/'files/geist-latin-wght-normal.woff2').read_bytes())
    icon = encoded((ROOT/'src_assets/common/assets/web/suncat/mark.svg').read_bytes())
    notice = (directory/'LICENSE').read_text(encoding='utf-8').replace('--','—')
    model = parameters((EXP/'upscale.glsl').read_text())
    hook = (EXP/'late_view.glsl').read_text().split('vec4 hook()',1)[1]
    scene = (HERE/'scene.glsl').read_text().replace('@@HOOK@@','vec4 hook()'+hook)
    css = (HERE/'style.css').read_text(encoding='utf-8').replace('@@FONT@@',font)
    script = '"use strict";\nconst weights=' + json.dumps(model,allow_nan=False) + '\nconst fragmentShader=' + json.dumps(scene) + '\n'
    script += '\n'.join((HERE/name).read_text(encoding='utf-8') for name in
                        ('scenery.js','rays.js','motion.js','upscale.js','measure.js','main.js'))
    if '</script' in script.casefold():
        raise ValueError('Unexpected script closing tag')
    html = (HERE/'index.in.html').read_text(encoding='utf-8')
    for name, value in [('CSS',css), ('JS',script), ('ICON',icon), ('LICENSE',notice),
                        ('CSS_SHA',encoded(sha256(css.encode()).digest())), ('JS_SHA',encoded(sha256(script.encode()).digest()))]:
        html = html.replace('@@'+name+'@@',value)
    if '@@' in html:
        raise ValueError('Unresolved template variable')
    output.parent.mkdir(exist_ok=True, parents=True)
    output.write_bytes(html.encode('utf-8'))
    print('Built',output.name,'in',output.stat().st_size,'bytes')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('file',nargs='?',type=Path,default=ROOT/'cmake-build-suncat/Suncat-Latency-Lab.html')
    build(parser.parse_args().file)
