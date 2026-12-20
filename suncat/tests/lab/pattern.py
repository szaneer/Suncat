"""@file
@brief A lightweight moving X11 test target for the private Sunshine/Moonlight test.
"""
import ctypes as c
import os
import time

x = c.CDLL('libX11.so.6')
handle = c.c_void_p
x.XOpenDisplay.restype = handle
display = handle(x.XOpenDisplay(os.environ['DISPLAY'].encode()))
if not display:
    raise RuntimeError("X11 connection failed")
x.XDefaultRootWindow.restype = c.c_ulong
root = x.XDefaultRootWindow(display)
w = x.XDisplayWidth(display, 0)
h = x.XDisplayHeight(display, 0)
window = x.XCreateSimpleWindow(display, root, 0, 0, w, h, 0, 0, 0)
x.XCreateGC.restype = handle
gc = handle(x.XCreateGC(display, window, 0, None))
x.XStoreName(display, window, b'Suncat signal')
x.XMapRaised(display, window)


def block(color, left, top, width, height):
    """@brief Draw a solid region in the host-side disposable display."""
    x.XSetForeground(display, gc, c.c_ulong(color))
    x.XFillRectangle(display, window, gc, left, top, width, height)


def bars():
    """@brief Show easily distinguishable colors and gradations on each side."""
    block(0x0A181F, 0, 0, w, h)
    palette = [0xF8DF72, 0x61EBBF, 0x7EB6FF, 0xD3A5FF, 0xFF8EA3, 0xF7FCFF, 0x16334E]
    for i, color in enumerate(palette):
        block(color, 10 + i*w//7, h//10, w//7-20, h*4//10)
    for i in range(32):
        block(0x010101 * (255-8*i), i*w//32, 8*h//10, w//32+1, h//10)


def move():
    """@brief Sweep a bright marker with independent 120 Hz target updates."""
    bars()
    origin = time.monotonic()
    frame = 0
    while True:
        block(0x0A181F, 0, h*53//100, w, h//5)
        block(0x395968, 0, h*63//100, w, 4)
        now = time.monotonic() - origin
        left = int(abs(((now * .72) % 2) - 1) * (w - 68))
        block(0x6AF1D0, left, h*55//100, 68, h*16//100)
        block(0xFFFFFF, left+30, h*55//100, 8, h*16//100)
        x.XFlush(display)
        frame = max(frame + 1, int(now*120) + 1)
        time.sleep(max(0, origin + frame/120 - time.monotonic()))


if __name__ == '__main__':
    move()
