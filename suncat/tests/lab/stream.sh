#!/bin/bash
# @file
# @brief Run an unmodified Moonlight Qt client using loopback and software decoding in a test container.
set -eu
source ./env
export QT_QUICK_BACKEND=software LP_NUM_THREADS=1 SDL_RENDER_DRIVER=software
format="${1:-1280x800}"
fps="${2:-60}"
rate="${3:-15000}"
echo $$ > client.pid
exec ./squashfs-root/AppRun stream 127.0.0.1:48189 Desktop --resolution "$format" --fps "$fps" \
 --bitrate "$rate" --display-mode fullscreen --video-decoder software --video-codec H.264 \
 --audio-on-host --game-optimization --no-hdr --no-yuv444 --quit-after --no-vsync --no-frame-pacing >stream.log 2>&1
