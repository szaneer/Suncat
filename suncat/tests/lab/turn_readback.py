"""@file
@brief Check visible right-stick camera correction only in the disposable SDL fixture.
"""
from pathlib import Path
import os
import subprocess
import time

import numpy as np
from PIL import ImageGrab


def snapshot():
    """@brief Use only static test bars, excluding the animated part of the stream."""
    pixels = np.asarray(ImageGrab.grab(xdisplay=':72'))
    assert pixels.shape == (800, 1280, 3)
    return pixels[224:316, 260:1010:2].astype(np.float32)


def difference(reference):
    """@brief Mean absolute pixel difference on the fixed signal."""
    return float(np.abs(snapshot() - reference).mean())


def main():
    """@brief Verify movement under the momentary key and recovery after its release."""
    assert os.getenv('DISPLAY') == ':72'
    assert {p.name for p in Path('/sys/class/net').iterdir()} == {'lo'}
    assert 'Test gamepad ready: 1' in Path('stream.log').read_text(errors='ignore')
    subprocess.run(['xdotool', 'search', '--onlyvisible', '--class', 'Moonlight', 'windowfocus'], check=True)
    time.sleep(.4)
    reference = snapshot()
    assert reference.std() > 45
    initial = [difference(reference) for _ in range(6)]
    active = []
    try:
        subprocess.run(['xdotool', 'keydown', 'F8'], check=True)
        until = time.monotonic() + 7
        while time.monotonic() < until:
            active.append(difference(reference))
            time.sleep(.1)
    finally:
        subprocess.run(['xdotool', 'keyup', 'F8'], check=True)
    time.sleep(1.25)
    end = [difference(reference) for _ in range(6)]
    print('Mean absolute pixel change before, during, after F8', *(round(float(np.mean(a)), 3) for a in (initial, active, end)))
    assert max(initial + end) < 2 and np.mean(active) > 4 and max(active) > 9


if __name__ == '__main__':
    main()
