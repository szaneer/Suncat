#!/usr/bin/env python3
"""@file
@brief Measure software input → host → streamed pixel in an isolated two-display X11 test.

Run only in the network-isolated test container. Both X servers and the test use
the same monotonic clock. The probe is a real Moonlight input event and a real
pixel returned by Sunshine. No controller, game simulation, scanout or physical
screen is timed. X11 requests and polling contribute to the result.
"""
import argparse
import ctypes as c
import math
import os
from pathlib import Path
import random
import re
import statistics
import subprocess
import time


def isolated():
    """@brief Reject a real desktop or any routable test environment."""
    devices = {line.split(':')[0].strip() for line in Path('/proc/net/dev').read_text().splitlines()[2:]}
    if os.environ.get('DISPLAY') != ':72' or devices != {'lo'}:
        raise RuntimeError('Run on display :72 of the isolated test rig only.')
    names = subprocess.check_output(['xwininfo', '-display', ':71', '-root', '-tree'], text=True)
    if '"Suncat signal"' not in names:
        raise RuntimeError('The private video test pattern is missing.')


def declare():
    """@brief Bind the small Xlib subset used by the probe with native argument sizes."""
    x = c.CDLL('libX11.so.6')
    test = c.CDLL('libXtst.so.6')
    ptr, xid, integer, uint = c.c_void_p, c.c_ulong, c.c_int, c.c_uint
    def bind(library, function, result, *params):
        """@brief Supply ctypes with exact argument and result types."""
        entry = getattr(library, function)
        entry.argtypes = list(params)
        entry.restype = result
    bind(x, 'XOpenDisplay', ptr, c.c_char_p)
    bind(x, 'XCloseDisplay', integer, ptr)
    bind(x, 'XDefaultRootWindow', xid, ptr)
    bind(x, 'XDisplayWidth', integer, ptr, integer)
    bind(x, 'XDisplayHeight', integer, ptr, integer)
    bind(x, 'XCreateSimpleWindow', xid, ptr, xid, integer, integer, uint, uint, uint, xid, xid)
    bind(x, 'XMapRaised', integer, ptr, xid)
    bind(x, 'XSetWindowBackground', integer, ptr, xid, xid)
    bind(x, 'XClearWindow', integer, ptr, xid)
    bind(x, 'XQueryPointer', integer, ptr, xid, c.POINTER(xid), c.POINTER(xid),
         c.POINTER(integer), c.POINTER(integer), c.POINTER(integer), c.POINTER(integer), c.POINTER(uint))
    bind(x, 'XGetImage', ptr, ptr, xid, integer, integer, uint, uint, xid, integer)
    bind(x, 'XGetPixel', xid, ptr, integer, integer)
    bind(x, 'XDestroyImage', integer, ptr)
    bind(x, 'XSync', integer, ptr, integer)
    bind(x, 'XFlush', integer, ptr)
    bind(test, 'XTestFakeRelativeMotionEvent', integer, ptr, integer, integer, xid)
    return x, test


def visible_target(width, height):
    """@brief Focus the client window and locate the patch inside its letterboxed video."""
    names = subprocess.check_output(['xwininfo', '-root', '-tree'], text=True)
    line = next(line for line in names.splitlines() if ' - Moonlight"' in line)
    handle, w, h, x, y = re.search(r'(0x\w+) .+?(\d+)x(\d+)\+(\d+)\+(\d+)', line).groups()
    subprocess.run(['xdotool', 'windowfocus', handle], check=True)
    w, h, x, y = map(int, (w, h, x, y))
    ratio = min(w / width, h / height)
    return round(x + w/2 - ratio*width/4), round(y + h/2 - ratio*height/4)


def run(count):
    """@brief Report median and nearest-rank P95 on the same completed samples for both legs."""
    isolated()
    x, test = declare()
    host = x.XOpenDisplay(b':71')
    client = x.XOpenDisplay(b':72')
    if not host or not client:
        raise RuntimeError('The two lab displays are required.')
    try:
        root = x.XDefaultRootWindow(host)
        screen = x.XDefaultRootWindow(client)
        width, height = x.XDisplayWidth(host, 0), x.XDisplayHeight(host, 0)
        tx, ty = visible_target(width, height)
        size = min(width, height) // 6
        levels = (0x101010, 0xEFEFEF)
        window = x.XCreateSimpleWindow(host, root, width//4 - size//2, height//4 - size//2,
                                       size, size, 0, 0, levels[0])
        x.XMapRaised(host, window)
        x.XSync(host, False)
        def read_x():
            """@brief Read the first return-input coordinate on the host display."""
            parent, child, mask = c.c_ulong(), c.c_ulong(), c.c_uint()
            rx, ry, wx, wy = c.c_int(), c.c_int(), c.c_int(), c.c_int()
            if not x.XQueryPointer(host, root, c.byref(parent), c.byref(child), c.byref(rx), c.byref(ry),
                                   c.byref(wx), c.byref(wy), c.byref(mask)):
                raise RuntimeError('Host pointer left the test display')
            return rx.value

        def check_pixel(expected):
            """@brief Read the green channel from the center of the patch on the client display."""
            image = x.XGetImage(client, screen, tx, ty, 1, 1, c.c_ulong(-1), 2)
            if not image:
                raise RuntimeError('Cannot capture the client display')
            try:
                channel = (x.XGetPixel(image, 0, 0) >> 8) & 255
            finally:
                x.XDestroyImage(image)
            return channel > 198 if expected else channel < 52

        def wait_pixel(expected):
            """@brief Allow a bounded timeout, never silently omit a failed transition."""
            end = time.monotonic() + 2.5
            while not check_pixel(expected):
                if time.monotonic() > end:
                    raise RuntimeError('No matching transition on the streamed display')
                time.sleep(.0005)
            return time.monotonic_ns()

        rng = random.Random(51)
        time.sleep(.45)
        wait_pixel(0)
        samples = []
        warmup = 4
        for i in range(count + warmup):
            # Vary the phase against 60/120 Hz frame boundaries without changing the input signal.
            time.sleep(.045 + rng.random()*.11)
            if not check_pixel(i % 2):
                raise RuntimeError('Patch changed before input')
            before = read_x()
            direction = 1 if before <= width//2 else -1
            t0 = time.monotonic_ns()
            if not test.XTestFakeRelativeMotionEvent(client, direction * 45, 0, 0):
                raise RuntimeError('Local XTest command failed')
            x.XFlush(client)
            while (read_x() - before) * direction < 1:
                if time.monotonic_ns() - t0 > 2_000_000_000:
                    raise RuntimeError('No corresponding input on the host display')
                time.sleep(.0005)
            t1 = time.monotonic_ns()
            expected = (i+1) % 2
            x.XSetWindowBackground(host, window, levels[expected])
            x.XClearWindow(host, window)
            x.XFlush(host)
            t2 = wait_pixel(expected)
            if i >= warmup:
                samples.append(((t1-t0)/1e6, (t2-t1)/1e6, (t2-t0)/1e6))
        print(f'Software response, {len(samples)} transitions after {warmup} warmups, no timeout')
        for name, values in zip(('Input to host', 'Host to client', 'Full loop'), zip(*samples)):
            p95 = sorted(values)[math.ceil(len(values)*.95)-1]
            print(f'{name} median {statistics.median(values):.2f} ms, P95 {p95:.2f} ms')
    finally:
        x.XCloseDisplay(host)
        x.XCloseDisplay(client)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--count', default=48, type=int)
    args = parser.parse_args()
    if not 20 <= args.count <= 1000:
        parser.error('Expected a sample count between 20 and 1000')
    run(args.count)
