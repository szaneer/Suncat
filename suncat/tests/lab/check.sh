#!/usr/bin/env bash
# @file
# @brief Verify a real stream on the disposable rig. Print only aggregate measurements.
set -euo pipefail
cd /home/tester
[[ "$(ls /sys/class/net)" == "lo" && -f /.dockerenv && -r env ]] || { echo "Use only the isolated test rig." >&2; exit 2; }
source ./env
[[ "$DISPLAY" = :72 && -s host.log ]] || { echo "Missing test displays." >&2; exit 2; }
if xwininfo -root -tree | grep -- ' - Moonlight"' >/dev/null; then
    echo "A stream is already open." >&2
    exit 2
fi
start=$(( $(stat -c %s host.log) + 1 ))
# @brief Gracefully leave the session, with a bounded wait and no raw log output.
close_test_stream() {
    if kill -0 "$child" 2>/dev/null; then
        xdotool search --onlyvisible --class Moonlight windowfocus key ctrl+alt+shift+q >/dev/null 2>&1 || true
        for _ in {1..70}; do
            kill -0 "$child" 2>/dev/null || break
            sleep .2
        done
        kill "$child" 2>/dev/null || true
    fi
    wait "$child" 2>/dev/null || true
}
bash stream.sh "$@" &
child=$!
trap close_test_stream EXIT
ready=false
for _ in {1..240}; do
    kill -0 "$child" 2>/dev/null || break
    if tail -c "+$start" host.log | grep -F 'Video encryption enabled' >/dev/null &&
        xwininfo -root -tree | grep -- ' - Moonlight"' >/dev/null; then
        ready=true
        break
    fi
    sleep .15
done
$ready || { echo "An encrypted stream did not open." >&2; exit 1; }
echo "Encrypted video connected"
sleep 4
if [[ "${TEST_PAD:-0}" == 1 ]]; then
    xdotool search --onlyvisible --class Moonlight windowmove 0 0 windowsize 1280 800
    sleep 2
    python3 turn_readback.py
else
    timeout 30 python3 -u validate.py
    if [[ "${RESPONSE:-0}" == 1 ]]; then
        timeout 90 python3 -u response.py --count "${COUNT:-64}"
    fi
fi
close_test_stream
trap - EXIT
grep -E '^((Incoming frame rate from network|Decoding frame rate|Rendering frame rate|Frames dropped by your network connection|Average decoding time|Average rendering time).{0,90})$' stream.log
grep -oE 'Suncat effects: shifts [0-9]+, timed [0-9]+, skipped [0-9]+, upscaling [01], luma [0-9]+, bypass [01]' stream.log | tail -1 || true
