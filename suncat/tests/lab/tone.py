"""@file
@brief Generate a 1 kHz verification tone on the isolated virtual host sink.
"""
import math
import struct
import subprocess

signal = bytearray()
for i in range(4800):
    sample = int(7500 * math.sin(2 * math.pi * i * 1000 / 48000))
    signal.extend(struct.pack('<hh', sample, sample))
with subprocess.Popen(['pacat', '--playback', '--raw', '--device=hostrate', '--format=s16le',
                       '--channels=2', '--rate=48000', '--latency-msec=125'], stdin=subprocess.PIPE) as player:
    while player.poll() is None:
        player.stdin.write(signal)
