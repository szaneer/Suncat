#!/usr/bin/env python3
"""@file
@brief Bundle the published Suncat recordings and captions into a private, single-file setup guide.
"""
from base64 import b64encode
from hashlib import sha256
import json
from pathlib import Path
import re

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
MEDIA = HERE.parent / 'screens'
WEB = ROOT / 'src_assets/common/assets/web/suncat'
OUTPUT = ROOT / 'cmake-build-suncat/Suncat-Setup-Guide.html'

# Each chapter starts at the named WebVTT cue in the actual recording.
CHAPTERS = {
    'onboarding': [
        ('First launch', 'Prepare the PC',
         'Sign in on the Windows PC as a normal user. End any Apollo stream and leave the monitor on. '
         'Allow home streaming only on a private Ethernet network you trust. For home play, skip ahead to installing the host.'),
        ('Play away', 'Connect Tailscale',
         'Open Network options for remote play. Suncat can install the official Windows app. '
         'Check the publisher, then sign in from the Tailscale tray menu. Set up Tailscale separately on the Deck with the same account.'),
        ('Device access', 'Allow your Deck',
         'Return to Suncat and refresh. Select the Deck and check its Tailscale IPv4. '
         'This is the device allowed to connect. You will enter the PC address in Moonlight later.'),
        ('Start Suncat', 'Install the host',
         'Review your choices and select Install and start. Approve only the expected Windows prompts. '
         'Decline broad firewall exceptions and keep router port forwarding off.'),
        ('Local account', 'Create a local login',
         'Use the browser the launcher opens on this PC. Check the exact local address https://127.0.0.1:48190/ '
         'before creating a unique login. The local certificate is self-signed. Wait for the host to start, then sign in.'),
        ('Dashboard', 'Pair in Moonlight',
         'On the PC, select Pair device. On the Deck, add the PC’s LAN or VPN address with :48189 at the end. '
         'Only approve your own request. Enter the PIN you see on the Deck and try Desktop.'),
        ('Handheld', 'Set up a shortcut',
         'Start with HEVC, 1280 × 800, 60 fps and SDR on the LCD Deck. Use about 15 Mbps at home or 10 Mbps away. '
         'Transfer your optional shortcut privately, make it executable and add it to Steam.')
    ],
    'wireguard': [
        ('WireGuard', 'Choose WireGuard',
         'Use this option with an existing working tunnel. You need separate profiles for the PC and the Deck. '
         'For remote play without a configured VPN, start with Tailscale in Full setup.'),
        ('Install', 'Install the official app',
         'If needed, install WireGuard from Network options. Verify the Windows publisher is WireGuard LLC. '
         'An existing standard installation is left in place.'),
        ('Connect', 'Activate the tunnel',
         'Import and activate each device’s own profile in WireGuard. Keep private keys inside the VPN app. '
         'Suncat never needs your keys or a copy of your profile.'),
        ('Refresh', 'Select the PC tunnel',
         'Refresh the list. Choose the active tunnel on the PC and check its private address. '
         'This is the PC address you will enter in Moonlight with :48189 appended.'),
        ('Allow the Deck', 'Allow your Deck',
         'Enter the Deck’s private IPv4 inside the WireGuard tunnel. It must differ from the PC address. '
         'Check both addresses before accepting.'),
        ('Review', 'Confirm and continue',
         'Save these settings, then install and start the host. With an existing host, apply your changes. '
         'Continue with the local login and pairing steps in Full setup.')
    ],
}


def encode(raw):
    """@brief Encode local assets or CSP digests without line breaks."""
    return b64encode(raw).decode('ascii')


def timestamp(token):
    """@brief Convert an exact WebVTT position to seconds."""
    h, m, s = token.split(':')
    return int(h)*3600 + int(m)*60 + float(s)


def load(name):
    """@brief Reject overlapping captions, broken chapter references or unexpected local markup."""
    captions = (MEDIA / (name+'.vtt')).read_text(encoding='utf-8')
    if not captions.startswith('WEBVTT\n\n'):
        raise ValueError('Expected WebVTT data')
    entries = []
    starts = {}
    last = 0.
    for block in captions.strip().split('\n\n')[1:]:
        period, text = block.split('\n', 1)
        a, b = map(timestamp, period.split(' --> '))
        title, line = text.split('. ', 1)
        if a < last or b <= a or title in starts or '<' in text:
            raise ValueError('Check cues in '+name)
        entries.append([a, title, line])
        starts[title] = a
        last = b
    chapters = [[starts[cue], title, note] for cue, title, note in CHAPTERS[name]]
    times = [item[0] for item in chapters]
    if times != sorted(set(times)) or times[0] != 0:
        raise ValueError('Invalid chapter order')
    return {'steps': chapters, 'captions': entries, 'end': last}


def build():
    """@brief Emit HTML with no network, external files, trackers, cookies or installer actions."""
    html = (HERE / 'guide.in.html').read_text(encoding='utf-8')
    fonts = ROOT / 'node_modules/@fontsource-variable/geist'
    css = (HERE / 'style.css').read_text(encoding='utf-8').replace(
        '@@FONT@@', encode((fonts / 'files/geist-latin-wght-normal.woff2').read_bytes()))
    data = json.dumps([load(name) for name in CHAPTERS], ensure_ascii=False, allow_nan=False)
    js = '"use strict";\nconst films=' + data + '\n' + (HERE / 'player.js').read_text(encoding='utf-8')
    if '</script' in js.lower() or '</style' in css.lower():
        raise ValueError('Unexpected inline source delimiter')
    values = {
        'ICON': encode((WEB / 'mark.svg').read_bytes()),
        'CSS': css,
        'JS': js,
        'STYLE': encode(sha256(css.encode()).digest()),
        'SCRIPT': encode(sha256(js.encode()).digest()),
        'LICENSE': (fonts / 'LICENSE').read_text(encoding='utf-8').replace('--', '—'),
        **{name.upper(): encode((MEDIA / (name+'.mp4')).read_bytes()) for name in CHAPTERS}
    }
    html = re.sub(r'@@([A-Z]+)@@', lambda match: values[match[1]], html)
    if '@@' in html:
        raise ValueError('Missing replacement in template')
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    OUTPUT.write_bytes(html.encode('utf-8'))
    print('Built', OUTPUT.name, OUTPUT.stat().st_size, 'bytes')


if __name__ == '__main__':
    build()
