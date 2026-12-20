#!/usr/bin/env python3
"""@file
@brief Train and evaluate a tiny, single-frame 2x luma reconstructor on original mathematical test charts.

No game assets or external weights are used. Run with Python, NumPy, SciPy
and FFmpeg built with libx264 and libx265. The included shader is sufficient
for the client. None of the training dependencies are needed during playback.
"""
import argparse
from pathlib import Path
import subprocess
import sys

import numpy as np
from scipy.ndimage import gaussian_filter

SEED = 108061
ROOT = Path(__file__).resolve().parent
HIDDEN = 12
WIDTH, HEIGHT = 384, 224
FAMILIES = ('edges', 'lines', 'texture', 'perspective')
NEIGHBORS = [(dy, dx) for dy in (-1, 0, 1) for dx in (-1, 0, 1) if (dy, dx) != (0, 0)]
BILINEAR = np.array([[1, 0, 0, 0], [3, 3, 0, 0], [0, 1, 0, 0], [3, 0, 3, 0],
                     [0, 3, 0, 3], [0, 0, 1, 0], [0, 0, 3, 3], [0, 0, 0, 1]], np.float32) / 16


def chart(seed, family):
    """@brief Build a high-resolution scalar signal with edge geometry invisible to the optimizer."""
    random = np.random.default_rng(seed)
    uniform = random.uniform
    y, x = np.mgrid[:HEIGHT, :WIDTH]
    plane = np.full_like(x, uniform(.15, .82), np.float64)
    plane += .1 * np.sin(x / 54 + y / 71 + uniform(0, 6.28))
    if family == 'texture':
        for sigma, amount in [(9., .12), (3., .09), (1.2, .07), (.5, .035)]:
            noise = gaussian_filter(random.normal(size=x.shape), sigma)
            plane += amount * noise / noise.std()
    if family == 'perspective':
        z = np.maximum(5, y - 27)
        tiles = (np.floor((x - uniform(140, 230)) / z * 4) + np.floor(1250 / z)) % 2
        plane = np.where(y > 47, .22 + .34 * tiles + .001 * z, plane)
    for _ in range(54 if family == 'lines' else 22):
        dx = x - uniform(0, WIDTH)
        dy = y - uniform(0, HEIGHT)
        angle = uniform(-np.pi, np.pi)
        a = dx * np.cos(angle) + dy * np.sin(angle)
        b = dy * np.cos(angle) - dx * np.sin(angle)
        if family == 'lines':
            distance = np.maximum(abs(a) - uniform(.4, 3), abs(b) - uniform(6, 130))
        elif random.random() > .45:
            distance = np.hypot(a, b) - uniform(5, 92)
        else:
            distance = np.maximum(abs(a) - uniform(12, 62), abs(b) - uniform(4, 72))
        coverage = np.clip(.5 - distance / uniform(.5, 1.8), 0., 1.) * uniform(.65, 1.)
        plane += (uniform(.05, .96) - plane) * coverage
    plane = gaussian_filter(plane, uniform(.05, .75))
    return np.rint(np.clip(plane * 219 + 16, 16, 235)).astype(np.uint8)


def charts(first, count):
    """@brief Keep the training and evaluation seeds disjoint."""
    return np.stack([chart(first + i, FAMILIES[i % len(FAMILIES)]) for i in range(count)])


def reduce2x(signal):
    """@brief Area reduction before compression, without a temporal filter."""
    return np.rint(signal.reshape(-1, HEIGHT // 2, 2, WIDTH // 2, 2).mean(axis=(2, 4))).astype(np.uint8)


def coded(low, codec, qp):
    """@brief Round-trip real 8-bit video with neutral chroma and no B-frames."""
    if codec == 'raw':
        return low
    n, h, w = low.shape
    chroma = np.full((n, h // 2, w), 128, np.uint8)
    frames = np.concatenate([low, chroma], axis=1)
    ffmpeg = ['ffmpeg', '-hide_banner', '-v', 'error', '-nostdin', '-threads', '1', '-filter_threads', '1']
    enc = ['-f', 'rawvideo', '-s', f'{w}x{h}', '-pix_fmt', 'yuv420p', '-r', '60', '-i', 'pipe:0',
           '-c:v', 'libx264' if codec == 'h264' else 'libx265', '-preset', 'veryfast', '-tune', 'zerolatency',
           '-qp', str(qp), '-threads', '1', '-bf', '0']
    if codec == 'hevc':
        enc += ['-x265-params', 'log-level=error:pools=none:frame-threads=1']
    stream = subprocess.run(ffmpeg + enc + ['-f', codec, 'pipe:1'], input=frames.tobytes(),
                            stdout=subprocess.PIPE, check=True).stdout
    recon = subprocess.run(ffmpeg + ['-f', codec, '-i', 'pipe:0', '-f', 'rawvideo',
                            '-pix_fmt', 'yuv420p', 'pipe:1'], input=stream,
                           stdout=subprocess.PIPE, check=True).stdout
    return np.frombuffer(recon, np.uint8).reshape(frames.shape)[:, :h].copy()


def patches(low):
    """@brief Use eight brightness-invariant differences in reading order around one center."""
    center = low.astype(np.float32) / 255
    n, h, w = center.shape
    pad = np.pad(center, ((0, 0), (1, 1), (1, 1)), mode='edge')
    points = [pad[:, 1 + y:1 + y + h, 1 + x:1 + x + w] - center for y, x in NEIGHBORS]
    return np.stack(points, axis=-1).reshape(-1, 8), center.reshape(-1, 1)


def subpixels(high):
    """@brief Reorder each 2x2 high-resolution block to a four-channel target."""
    n, h, w = high.shape
    return high.reshape(n, h//2, 2, w//2, 2).transpose(0, 1, 3, 2, 4).reshape(-1, 4).astype(np.float32)/255


def expand(blocks, count):
    """@brief Shuffle output channels into their corresponding display coordinates."""
    return blocks.reshape(count, HEIGHT//2, WIDTH//2, 2, 2).transpose(0, 1, 3, 2, 4).reshape(count, HEIGHT, WIDTH)


def train():
    """@brief Fit one shared hidden layer and four subpixel residuals using mini-batch Adam."""
    random = np.random.default_rng(SEED)
    frames = charts(SEED, 48)
    low = reduce2x(frames)
    data = np.concatenate([coded(group, codec, qp) for group, (codec, qp) in
                           zip(np.split(low, 4), [('raw', 0), ('h264', 20), ('hevc', 22), ('hevc', 29)])])
    features, center = patches(data)
    expected = subpixels(frames) - center - features @ BILINEAR
    weights = [random.normal(0, .32, (8, HIDDEN)).astype(np.float32),
               random.normal(0, .04, (HIDDEN, 4)).astype(np.float32)]
    first = [np.zeros_like(a) for a in weights]
    second = [np.zeros_like(a) for a in weights]
    # No bias terms. Uniform input produces exactly its original value.
    for step in range(1, 4401):
        batch = random.integers(0, len(features), 1536)
        x, target = features[batch], expected[batch]
        mid = np.maximum(0., x @ weights[0])
        diff = mid @ weights[1] - target
        grads = [x.T @ ((diff @ weights[1].T) * (mid > 0)), mid.T @ diff]
        lr = .004 if step <= 3000 else .001 if step <= 4100 else .00025
        for i, g in enumerate(grads):
            first[i] = .9 * first[i] + .1 * g
            second[i] = .999 * second[i] + .001 * g * g
            weights[i] -= lr * (first[i] / (1 - .9 ** step)) / (np.sqrt(second[i] / (1 - .999 ** step)) + 1e-8)
    return weights


def predict(low, weights):
    """@brief Compare to bilinear and clip the learned estimate to the observed neighborhood."""
    x, center = patches(low)
    base = x @ BILINEAR
    residual = np.maximum(0., x @ weights[0]) @ weights[1]
    lo = np.minimum(x.min(axis=1, keepdims=True), 0)
    hi = np.maximum(x.max(axis=1, keepdims=True), 0)
    recon = center + np.clip(base + residual, lo, hi)
    if not np.all(np.isfinite(recon)):
        raise ValueError('Invalid reconstruction')
    return expand(center + base, len(low)), expand(recon, len(low))


def bicubic(low):
    """@brief Catmull-Rom at quarter-pixel offsets, clamped at the image boundary."""
    z = low.astype(np.float32) / 255
    for axis in (1, 2):
        source = np.moveaxis(z, axis, -1)
        padded = np.pad(source, ((0, 0), (0, 0), (2, 2)), mode='edge')
        a, b, c, d, e = [padded[..., i:i + source.shape[-1]] for i in range(5)]
        left = (-3 * a + 29 * b + 111 * c - 9 * d) / 128
        right = (-9 * b + 111 * c + 29 * d - 3 * e) / 128
        z = np.moveaxis(np.stack([left, right], axis=-1).reshape(*source.shape[:-1], -1), -1, axis)
    return z.clip(0, 1)


def psnr(reference, test):
    """@brief Compute luma PSNR in dB over all evaluation pixels. Higher is better."""
    return -10 * np.log10(np.square(test - reference).mean(dtype=np.float64))


def evaluate(weights, fixtures):
    """@brief Test held-out scenes, two codecs, several qualities and exact preservation of flat fields."""
    frames = charts(SEED + 10000, 16)
    ref = frames.astype(np.float32) / 255
    small = reduce2x(frames)
    flat = np.full_like(small[:1], 157)
    assert np.all(np.abs(predict(flat, weights)[1] - 157/255) < 1e-6)
    print('codec,qp,content,bilinear_db,bicubic_db,learned_db,gain_vs_bilinear_db,gain_vs_bicubic_db')
    for codec, qp in [('raw', 0), ('hevc', 18), ('hevc', 26), ('hevc', 36), ('h264', 24), ('h264', 34)]:
        low = coded(small, codec, qp)
        a, b = predict(low, weights)
        c = bicubic(low)
        if fixtures is not None and codec == 'hevc' and qp == 26:
            fixtures.mkdir(parents=True, exist_ok=True)
            low[0].tofile(fixtures / 'input.luma')
            np.rint(b[0] * 255).astype(np.uint8).tofile(fixtures / 'output.luma')
        for i, family in enumerate((*FAMILIES, 'all')):
            select = slice(None) if family == 'all' else slice(i, None, len(FAMILIES))
            base, cubic, learned = [psnr(ref[select], f[select]) for f in (a, c, b)]
            print(f'{codec},{qp},{family},{base:.3f},{cubic:.3f},{learned:.3f},{learned-base:.3f},{learned-cubic:.3f}')


def vec4(values):
    """@brief Serialize GLSL coefficients to nine significant digits for float32 reproducibility."""
    return 'vec4(' + ', '.join(f'{v:.9g}' for v in values) + ')'


def shader(weights):
    """@brief One compute invocation per decoded pixel, with four bounded outputs and nine texture reads."""
    code = [
        '//!HOOK LUMA', '//!BIND HOOKED', '//!WIDTH HOOKED.w 2 *', '//!HEIGHT HOOKED.h 2 *',
        '//!COMPONENTS 1', '//!COMPUTE 16 16 8 8', '//!DESC Suncat 2x luma',
        '', '// Generated by train_upscale.py. No temporal state, additional video frames or external weights.',
        'void hook() {', '    ivec2 p = ivec2(gl_GlobalInvocationID.xy);',
        '    if (any(greaterThanEqual(p, ivec2(HOOKED_size)))) return;',
        '    vec2 uv = (vec2(p) + .5) * HOOKED_pt;', '    float y = HOOKED_tex(uv).r;',
        '    float lo = 0.0, hi = 0.0;', '    vec4 outY = vec4(0.0);',
    ]
    for j in range(HIDDEN // 4):
        code.append(f'    vec4 h{j} = vec4(0.0);')
    for i, (dy, dx) in enumerate(NEIGHBORS):
        code += [
            f'    float d{i} = HOOKED_tex(uv + vec2({dx}, {dy}) * HOOKED_pt).r - y;',
            f'    lo = min(lo, d{i}); hi = max(hi, d{i});',
            f'    outY += d{i} * {vec4(BILINEAR[i])};',
        ]
        for j in range(HIDDEN // 4):
            code.append(f'    h{j} += d{i} * {vec4(weights[0][i, j*4:j*4+4])};')
    for j in range(HIDDEN // 4):
        code.append(f'    h{j} = max(h{j}, vec4(0.0));')
        for k, channel in enumerate('xyzw'):
            code.append(f'    outY += h{j}.{channel} * {vec4(weights[1][j*4+k])};')
    code.append('    outY = vec4(y) + clamp(outY, vec4(lo), vec4(hi));')
    for k, channel in enumerate('xyzw'):
        code.append(f'    imageStore(out_image, 2*p + ivec2({k%2}, {k//2}), vec4(outY.{channel}, 0., 0., 1.));')
    return '\n'.join(code) + '\n}\n'


if __name__ == '__main__':
    args = argparse.ArgumentParser(description=__doc__)
    args.add_argument('--output', type=Path, default=ROOT/'upscale.glsl')
    args.add_argument('--fixtures', type=Path)
    opts = args.parse_args()
    model = train()
    opts.output.write_text(shader(model), encoding='ascii')
    print('Saved learned filters to', opts.output.name, file=sys.stderr)
    evaluate(model, opts.fixtures)
