#!/usr/bin/env python3
"""@file
@brief Measure a known Tailscale peer's path and RTT without printing addresses or changing routes.
"""
import argparse
from dataclasses import dataclass
import ipaddress
import math
from pathlib import Path
import re
import statistics
import subprocess
import sys
import tempfile

from suncat_wake import find_peer, load_peers, tailnet_ips, tailscale

WARM_UP = 3
PONG = re.compile(r'^pong from .+ via (\S+) in ([0-9]{1,5}(?:\.[0-9]{1,6})?)(ms|s|µs|us|ns)$')
SCALE = {'s': 1000., 'ms': 1., 'µs': .001, 'us': .001, 'ns': .000001}


@dataclass(frozen=True)
class Result:
    """@brief Only the path class and elapsed time leave the line parser."""
    path: str
    ms: float


def endpoint(value):
    """@brief Direct Tailscale paths use IP:port or [IPv6]:port. Never echo the IP."""
    host, colon, port = value.rpartition(':')
    if not colon or not re.fullmatch('[0-9]{1,5}', port) or not 0 < int(port) < 65536:
        return False
    try:
        if host.startswith('[') and host.endswith(']'):
            return ipaddress.ip_address(host[1:-1]).version == 6
        return ipaddress.ip_address(host).version == 4
    except ValueError:
        return False


def parse(output):
    """@brief Parse the default Tailscale disco pings. Do not mistake a relay or unknown route for direct."""
    result = []
    for line in output.splitlines():
        if len(line) > 800:
            continue
        if line.startswith('ping ') and line.endswith(' timed out'):
            result.append(None)
            continue
        match = PONG.fullmatch(line.strip())
        if not match:
            continue
        via, amount, unit = match.groups()
        kind = ('DERP' if via.startswith('DERP(') else 'peer relay' if via.startswith('peer-relay(')
                else 'direct' if endpoint(via) else 'unknown')
        ms = float(amount) * SCALE[unit]
        if 0 <= ms <= 10000:
            result.append(Result(kind, ms))
    return result


def summary(pings, count):
    """@brief Report steady-state samples, with the initial connection negotiation excluded."""
    if len(pings) != count + WARM_UP:
        raise ValueError('Incomplete ping series. Check the peer, your Tailscale version and the connection.')
    data = pings[WARM_UP:]
    replies = [p for p in data if p is not None]
    if len(replies) < 3:
        raise ValueError('Too few replies. Check that the PC is awake and running Tailscale.')
    times = sorted(p.ms for p in replies)
    mid = statistics.median(times)
    p95 = times[math.ceil(.95 * len(times)) - 1]
    counts = {k: sum(p.path == k for p in replies) for k in ('direct', 'DERP', 'peer relay', 'unknown')}
    path = next((key for key, n in counts.items() if n == len(replies)), 'mixed')
    return '\n'.join([
        'Suncat route v1',
        f'Route: {path}',
        f'Probes: {count}',
        f'Replies: {len(replies)}',
        f'Direct: {counts["direct"]}',
        f'DERP: {counts["DERP"]}',
        f'Peer relay: {counts["peer relay"]}',
        f'Unknown: {counts["unknown"]}',
        f'Median RTT: {mid:.2f} ms',
        f'P95 RTT: {p95:.2f} ms',
        f'P95 minus median: {p95-mid:.2f} ms',
    ]) + '\n'


def measure(name, count):
    """@brief Ask the local Tailscale CLI for a single selected peer, with a hard time and request bound."""
    if not 5 <= count <= 60:
        raise ValueError('Choose 5 to 60 probes.')
    peer = find_peer(load_peers(), name)
    if peer.get('Online') is False:
        raise ValueError('That computer appears offline. Wake the gaming PC and try again.')
    address = next((str(ip) for ip in tailnet_ips(peer) if ip.version == 4), None)
    if not address:
        raise ValueError('Use a peer with a Tailscale IPv4 address.')
    total = count + WARM_UP
    check = subprocess.run([tailscale(), 'ping', '--until-direct=false', '--c', str(total),
                            '--timeout=2s', address], timeout=4 * total + 5,
                           capture_output=True, encoding='utf-8', errors='replace')
    if check.returncode:
        raise ValueError('Ping failed. Check Tailscale, peer availability and access settings.')
    return summary(parse(check.stdout), count)


def save(report):
    """@brief Create a new file containing anonymous measurements only. Never overwrite a prior report."""
    folder = Path.home() / 'Suncat'
    folder.mkdir(mode=0o700, exist_ok=True)
    if folder.is_symlink() or not folder.is_dir():
        raise ValueError('Use a regular Suncat folder in your home directory.')
    with tempfile.NamedTemporaryFile(mode='w', encoding='ascii', prefix='route-', suffix='.txt',
                                     dir=folder, delete=False) as out:
        out.write(report)
        return Path(out.name).name


def main(argv=None):
    """@brief Run a foreground route check. Tailscale status, names and IPs stay local."""
    parser = argparse.ArgumentParser(description='Measure one Tailnet path to your gaming PC.')
    parser.add_argument('peer', nargs='?', help='Gaming PC name or Tailscale IPv4')
    parser.add_argument('--count', type=int, default=20, help='Steady probes, 5–60. Default 20 plus three warm-ups.')
    parser.add_argument('--save', action='store_true', help='Save only path type and timing in Home/Suncat')
    args = parser.parse_args(argv)
    try:
        name = args.peer or input('Gaming PC Tailscale name or IPv4: ').strip()
        if not name:
            raise ValueError('Choose your gaming PC.')
        print('Measuring the path. This usually takes about one second per probe…', file=sys.stderr)
        data = measure(name, args.count)
        print(data, end='')
        print('Tailscale round-trip probes only. Test video delivery and controller feel separately.', file=sys.stderr)
        if 'Route: direct\n' not in data:
            print('The path was not consistently direct. Check the Tailscale connection on both devices.', file=sys.stderr)
        if args.save:
            print('Saved under Home/Suncat/' + save(data), file=sys.stderr)
        return 0
    except (ValueError, OSError, EOFError, subprocess.TimeoutExpired) as exc:
        if isinstance(exc, subprocess.TimeoutExpired):
            print('Route check timed out. Verify the connection and try again.', file=sys.stderr)
        elif isinstance(exc, ValueError) and not isinstance(exc, UnicodeError):
            print(str(exc), file=sys.stderr)
        else:
            print('Check Tailscale, the gaming PC and local file access.', file=sys.stderr)
        return 1


if __name__ == '__main__':
    sys.exit(main())
