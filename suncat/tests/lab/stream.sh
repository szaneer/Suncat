#!/usr/bin/env bash
# @file
# @brief Run a Moonlight Qt client using loopback and software decoding in the disposable lab.
set -eu
source ./env
[[ "$(ls /sys/class/net)" == "lo" ]] || { echo "Use only with --network none." >&2; exit 2; }
export QT_QUICK_BACKEND=software
format="${1:-1280x800}"
fps="${2:-60}"
rate="${3:-15000}"
codec="${4:-H.264}"
if [[ "${TEST_VULKAN:-0}" == 1 ]]; then
    export PREFER_VULKAN=1 PLVK_ALLOW_SOFTWARE=1
else
    export SDL_RENDER_DRIVER=software LP_NUM_THREADS=1
fi
presentation=(--no-vsync --no-frame-pacing)
if [[ "${PACED:-0}" == 1 ]]; then presentation=(--vsync --frame-pacing); fi
echo $$ >client.pid
exec "${CLIENT:-./squashfs-root/AppRun}" stream 127.0.0.1:48189 Desktop --resolution "$format" --fps "$fps" \
 --bitrate "$rate" --display-mode fullscreen --video-decoder software --video-codec "$codec" \
 --audio-on-host --game-optimization --no-hdr --no-yuv444 --quit-after "${presentation[@]}" >stream.log 2>&1
