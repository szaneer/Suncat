#!/usr/bin/env bash
# @file
# @brief Start the two displays, sound devices and loopback-only Sunshine in the test container.
set -euo pipefail
cd /home/tester
umask 077
[[ "$(id -u)" == "1000" && ! -e .config/sunshine && ! -e env ]] || { echo "Use a fresh test container." >&2; exit 2; }
[[ "$(ls /sys/class/net)" == "lo" ]] || { echo "Run only with --network none." >&2; exit 2; }
export XDG_RUNTIME_DIR=$PWD/run
mkdir -p "$XDG_RUNTIME_DIR"
chmod 700 "$XDG_RUNTIME_DIR"
export DBUS_SESSION_BUS_ADDRESS="unix:path=$PWD/run/dbus"
export DISPLAY=:71 LANG=C.UTF-8
dbus-daemon --session --address="$DBUS_SESSION_BUS_ADDRESS" --fork --nopidfile
Xvfb :71 -nolisten tcp -screen 0 "${HOST_SCREEN:-1280x800}x24" >xvfb71.log 2>&1 &
Xvfb :72 -nolisten tcp -screen 0 "${SCREEN:-1280x800}x24" >xvfb72.log 2>&1 &
pulseaudio -D --exit-idle-time=-1 --log-target=file:$PWD/pulse.log
pactl load-module module-null-sink sink_name=hostrate rate=48000 channels=2 >/dev/null
pactl load-module module-null-sink sink_name=deck rate=48000 channels=2 >/dev/null
pactl set-default-sink hostrate
cat > env <<ENV
export XDG_RUNTIME_DIR=$PWD/run
export DBUS_SESSION_BUS_ADDRESS=unix:path=$PWD/run/dbus
export DISPLAY=:72 PULSE_SINK=deck LANG=C.UTF-8
export LIBGL_ALWAYS_SOFTWARE=1 LP_NUM_THREADS=2 QT_QUICK_BACKEND=software
ENV
mkdir -p .config/sunshine
cat > .config/sunshine/sunshine.conf <<'CONF'
port = 48189
bind_address = 127.0.0.1
origin_web_ui_allowed = pc
upnp = disabled
sunshine_name = Suncat Lab
capture = x11
encoder = software
lan_encryption_mode = 2
wan_encryption_mode = 2
audio_sink = hostrate
system_tray = disabled
sw_preset = ultrafast
hevc_mode = 2
CONF
for i in {1..40}; do xdpyinfo >/dev/null 2>&1 && break; sleep .1; done
python3 pattern.py >pattern.log 2>&1 &
echo $! >pattern.pid
python3 tone.py >tone.log 2>&1 &
echo $! >tone.pid
echo $$ >host.pid
exec sunshine >host.log 2>&1
