"""@file
@brief Validate client video, 1 kHz audio, frame changes and mouse return in an isolated X11 lab.
"""
import os
import re
import subprocess as sp
import time
import numpy as np
from PIL import ImageChops, ImageGrab


def shell(*args, display=':72'):
    """@brief Read a test tool's response on the correct fixture display."""
    return sp.check_output(args, env={**os.environ, 'DISPLAY': display}).decode().strip()


def sound():
    """@brief Measure the captured tone on the distinct client output, never the host sink."""
    outputs = shell('pactl', 'list', 'sinks', 'short').splitlines()
    deck = next(line.split()[0] for line in outputs if line.split()[1] == 'deck')
    for entry in shell('pactl', 'list', 'sink-inputs', 'short').splitlines():
        if 'float32le' in entry and entry.split()[1] != deck:
            shell('pactl', 'move-sink-input', entry.split()[0], 'deck')
    time.sleep(1)
    player = sp.Popen(['parec', '-d', 'deck.monitor', '--rate=48000', '--channels=1',
                       '--format=s16le', '--raw'], stdout=sp.PIPE)
    try:
        samples = np.frombuffer(player.stdout.read(96000), dtype=np.int16).astype(float)
    finally:
        player.terminate()
        player.wait()
    peak = np.abs(np.fft.rfft(samples)).argmax()
    print('Audio', peak, 'Hz · RMS', round(np.std(samples)))
    assert abs(int(peak)-1000) <= 10 and np.std(samples) > 40


def location():
    """@brief Read the host cursor only on the lab display."""
    output = shell('xdotool', 'getmouselocation', display=':71')
    return tuple(map(int, re.search(r'x:(\d+) y:(\d+)', output).groups()))


def picture():
    """@brief Account for client window position and pillarboxing before comparing content."""
    host = ImageGrab.grab(xdisplay=':71')
    client = ImageGrab.grab(xdisplay=':72')
    line = next(x for x in shell('xwininfo', '-root', '-tree').splitlines() if ' - Moonlight"' in x)
    win, width, height, x, y = re.search(r'(0x\w+) .+?(\d+)x(\d+)\+(\d+)\+(\d+)', line).groups()
    width, height, x, y = map(int, (width, height, x, y))
    scale = min(width/host.width, height/host.height)
    w, h = round(scale*host.width), round(scale*host.height)
    left, top = x + (width-w)//2, y + (height-h)//2
    crop = client.crop((left, top, left+w, top+h))
    reference = np.asarray(host.resize((160, 100)), float)
    received = np.asarray(crop.resize((160, 100)), float)
    corr = np.corrcoef(reference.ravel(), received.ravel())[0, 1]
    print('Client content', (w, h), '· image correlation', round(corr, 3))
    assert corr > .88 and received.std() > 45
    time.sleep(.37)
    other = ImageGrab.grab(xdisplay=':72')
    delta = ImageChops.difference(client, other)
    changed = (np.asarray(delta).max(axis=2) > 70).sum()
    print('Pixels with visible motion', changed)
    assert changed > 100
    client.save('client.png')
    host.save('host.png')
    return win


def input_return(window):
    """@brief Require a directional cursor response within a bounded test timeout."""
    shell('xdotool', 'windowfocus', window)
    time.sleep(.35)
    start = location()
    dx, dy = (-110 if start[0] > 200 else 110), (-60 if start[1] > 150 else 60)
    shell('xdotool', 'mousemove_relative', '--', str(dx), str(dy))
    end = time.monotonic() + 5
    while time.monotonic() < end:
        result = location()
        if (result[0]-start[0])*dx > 0 and (result[1]-start[1])*dy > 0:
            print('Return input', start, 'to', result)
            return
        time.sleep(.12)
    raise AssertionError('No corresponding mouse movement on the host')


if __name__ == '__main__':
    sound()
    input_return(picture())
    print('Audio, video, motion and return input confirmed.')
