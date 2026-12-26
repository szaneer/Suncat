#!/usr/bin/env python3
"""@file
@brief Wake one gaming desktop on the LAN or through an existing Tailscale peer.
"""

import argparse
import getpass
import http.client
import ipaddress
import json
import re
import shutil
import socket
import subprocess
import sys
import time
import urllib.parse
from pathlib import Path
from xml.etree import ElementTree


def normalize_mac(value):
    """@brief Return a canonical Ethernet address suitable for a magic packet."""
    if not re.fullmatch(r"(?:[\da-f]{12}|[\da-f]{2}([:-])(?:[\da-f]{2}\1){4}[\da-f]{2})",
                        value.strip(), flags=re.ASCII | re.IGNORECASE):
        raise ValueError("Enter the six-byte address of your physical Ethernet adapter.")
    mac = bytes.fromhex(re.sub("[:-]", "", value.strip()))
    if not any(mac) or mac[0] & 1:
        raise ValueError("A unicast Ethernet address is required.")
    return mac.hex(":")


def send_local(mac):
    """@brief Send a standard magic packet on the local broadcast network."""
    packet = b"\xff" * 6 + bytes.fromhex(normalize_mac(mac).replace(":", "")) * 16
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as sock:
        sock.setsockopt(socket.SOL_SOCKET, socket.SO_BROADCAST, 1)
        sock.sendto(packet, ("255.255.255.255", 9))


def tailscale():
    """@brief Locate the installed CLI without downloading or starting a new network service."""
    exe = shutil.which("tailscale")
    if not exe:
        for path in ["/Applications/Tailscale.app/Contents/MacOS/Tailscale",
                     r"C:\Program Files\Tailscale\tailscale.exe"]:
            if Path(path).is_file():
                exe = path
                break
    if not exe:
        raise ValueError("Install Tailscale or add its command-line tool to PATH.")
    return exe


def load_peers(owned=False):
    """@brief Use local Tailscale status without storing or printing the peer list."""
    result = subprocess.run([tailscale(), "status", "--json"], timeout=8, capture_output=True, check=False)
    if result.returncode:
        raise ValueError("Could not read Tailscale status. Check the app is connected.")
    if len(result.stdout) > 4 * 1024 * 1024:
        raise ValueError("Tailscale returned an unusually large status report.")
    status = json.loads(result.stdout)
    if not isinstance(status, dict) or status.get("BackendState") != "Running":
        raise ValueError("Connect this device to Tailscale first.")
    peers = status.get("Peer")
    if not isinstance(peers, dict) or not all(isinstance(p, dict) for p in peers.values()):
        raise ValueError("No Tailscale peers are available. Check your account and connection.")
    for item in peers.values():
        if any(not isinstance(item.get(key) or "", str) for key in ("ID", "HostName", "DNSName")):
            raise ValueError("Unexpected Tailscale status fields.")
        for key in ("PeerAPIURL", "TailscaleIPs"):
            field = item.get(key) or []
            if not isinstance(field, list) or not all(isinstance(value, str) for value in field):
                raise ValueError("Unexpected Tailscale address list.")
    if not owned:
        return list(peers.values())
    this = status.get("Self")
    if not isinstance(this, dict) or not personal(this) or not this.get("ID"):
        raise ValueError("Use an untagged personal device for remote wake.")
    owner = this.get("UserID")
    if type(owner) is not int or owner < 1:
        raise ValueError("Could not confirm the signed-in Tailscale account.")
    own = set(tailnet_ips(this))
    if not own:
        raise ValueError("Connect Tailscale before choosing a wake sender.")
    return [peer for peer in peers.values()
            if personal(peer) and peer.get("ID") and peer["ID"] != this["ID"] and peer.get("UserID") == owner
            and not own.intersection(tailnet_ips(peer))]


def personal(node):
    """@brief Permit individual, unexpired, untagged devices only for the wake sender."""
    return not node.get("ShareeNode") and not node.get("Expired") and node.get("Tags") in (None, [])


def find_peer(peers, name):
    """@brief Match exactly one peer by Tailscale IP, computer name or MagicDNS."""
    name = name.strip().casefold().rstrip(".")
    matches = []
    for peer in peers:
        dns = (peer.get("DNSName") or "").casefold().rstrip(".")
        names = [dns, dns.partition(".")[0], (peer.get("HostName") or "").casefold()]
        names.extend(peer.get("TailscaleIPs") or [])
        if name and name in names:
            matches.append(peer)
    if len(matches) != 1:
        raise ValueError("Choose one known Tailscale peer. Use its Tailscale IPv4 if names overlap.")
    return matches[0]


def tailnet_ips(peer):
    """@brief Limit requests to the selected peer's own tailnet addresses."""
    networks = [ipaddress.ip_network("100.64.0.0/10"), ipaddress.ip_network("fd7a:115c:a1e0::/48")]
    raw = peer.get("TailscaleIPs") or []
    if not isinstance(raw, list) or any(not isinstance(s, str) or "%" in s for s in raw):
        return []
    try:
        return [ip for ip in map(ipaddress.ip_address, raw) if any(ip in net for net in networks)]
    except ValueError:
        return []


def peer_address(peer):
    """@brief Resolve the optional Wake-on-LAN service using only the peer's advertised API."""
    if peer.get("Online") is not True:
        raise ValueError("The apartment computer is offline. It must stay awake.")
    for url in peer.get("PeerAPIURL") or []:
        match = re.fullmatch(r"http://([0-9.]{7,15}|\[[0-9A-Fa-f:]{2,39}\]):([1-9][0-9]{0,4})/?", url)
        if not match or int(match[2]) > 65535:
            continue
        try:
            ip = ipaddress.ip_address(match[1].strip("[]"))
        except ValueError:
            continue
        if ip in tailnet_ips(peer) and (ip.version == 6) == match[1].startswith("["):
            return str(ip), int(match[2])
    raise ValueError("This computer does not advertise a Tailscale peer API. Update Tailscale on both devices.")


def send_remote(peer, mac):
    """@brief Ask an authorized Tailscale device to send one Ethernet wake packet."""
    host, port = peer_address(peer)
    # Direct to the selected Tailscale address. No credentials, redirects, or proxy.
    conn = http.client.HTTPConnection(host, port, timeout=8)
    try:
        conn.request("POST", "/v0/wol", urllib.parse.urlencode({"mac": normalize_mac(mac)}),
                     {"Content-Type": "application/x-www-form-urlencoded"})
        response = conn.getresponse()
        if response.status == 403:
            raise ValueError("Tailscale denied wake access. Use your own untagged peer with the same owner.")
        if response.status != 200:
            raise ValueError(f"Peer wake failed (HTTP {response.status}). Update Tailscale or use Moonlight on the LAN.")
        body = response.read(16385)
        if len(body) > 16384:
            raise ValueError("The wake sender returned an unusually large reply.")
        result = json.loads(body)
        sent = result.get("SentTo") if isinstance(result, dict) else None
        if not isinstance(sent, list) or not any(isinstance(name, str) and name.strip() for name in sent):
            raise ValueError("The peer did not report any successful sends. Check its Ethernet or Wi-Fi connection.")
        if result.get("Errors"):
            print("Some adapters could not send. Only a host response confirms wake.", file=sys.stderr)
    finally:
        conn.close()


def game_stream(data, port):
    """@brief Recognize a bounded GameStream discovery reply. This does not authorize or pair a client."""
    if port not in (47989, 48189) or len(data) > 32768 or b"<!" in data or b"\0" in data:
        return False
    try:
        root = ElementTree.fromstring(data.decode("utf-8-sig"))
    except (UnicodeError, ValueError, ElementTree.ParseError):
        return False
    if root.tag != "root" or root.get("status_code") != "200":
        return False
    for tag in ("hostname", "appversion", "uniqueid", "ExternalPort", "HttpsPort"):
        if len(root.findall(tag)) != 1 or not (root.findtext(tag) or "").strip():
            return False
    return root.findtext("ExternalPort") == str(port) and root.findtext("HttpsPort") == str(port - 5)


def is_ready(address, port):
    """@brief Check only the requested GameStream endpoint. Never open the dashboard or follow redirects."""
    conn = http.client.HTTPConnection(address, port, timeout=1.5)
    try:
        conn.request("GET", "/serverinfo")
        response = conn.getresponse()
        return response.status == 200 and game_stream(response.read(32769), port)
    except (OSError, http.client.HTTPException):
        return False
    finally:
        conn.close()


def responds(address):
    """@brief Ask Tailscale about this one PC. Cached Online state can remain true after sleep."""
    if ipaddress.ip_address(address) not in ipaddress.ip_network("100.64.0.0/10"):
        raise ValueError("Check a known Tailscale IPv4 peer.")
    try:
        reply = subprocess.run([tailscale(), "ping", "--until-direct=false", "--c", "1", "--timeout=2s", address],
                               timeout=5, capture_output=True, encoding="utf-8", errors="replace")
    except (OSError, subprocess.TimeoutExpired):
        return False
    # Only an actual answer for the selected address counts, even when the CLI exits successfully.
    return reply.returncode == 0 and any(line.startswith("pong from ") and
                                         ("(" + address + ") via " in line or
                                          line.startswith("pong from " + address + " via "))
                                         for line in reply.stdout.splitlines())


def check_pc(target, port, after_wake=False):
    """@brief Distinguish a reachable Tailscale computer from a reachable streaming host."""
    if is_ready(target, port):
        return True
    if responds(target):
        if is_ready(target, port):
            return True
        host = "Suncat" if port == 48189 else "the streaming host"
        action = "Wake was sent." if after_wake else "No wake packet was sent."
        raise ValueError(f"The PC answers Tailscale. {host.capitalize()} is unavailable on {port}. "
                         f"Open {host} on the PC, then check the selected device and firewall rules. {action}")
    return False


def wake_address(value):
    """@brief Prompt locally after checking readiness so no address is needed for an awake PC."""
    if value is None:
        if not sys.stdin.isatty():
            raise ValueError("Use an interactive terminal or supply --mac to send a wake request.")
        value = getpass.getpass("Gaming PC Ethernet MAC (hidden): ")
    return normalize_mac(value)


def run(args):
    """@brief Check the chosen PC, then send at most one explicitly requested wake packet."""
    status = getattr(args, "status", None)
    check = status or args.check
    peers = load_peers() if args.via or check else []
    target = None
    if check:
        pc = find_peer(peers, check)
        target = next((str(ip) for ip in tailnet_ips(pc) if ip.version == 4), None)
        if not target:
            raise ValueError("The gaming PC needs a Tailscale IPv4 address for this check.")
        if check_pc(target, args.port):
            return f"Your host is already responding. Open Moonlight with :{args.port}."
        if status:
            raise ValueError("No reply from the PC. It may be asleep, unreachable or disconnected from Tailscale.")
    if args.via:
        peer = find_peer(peers, args.via)
        if check and (peer is pc or target in {str(ip) for ip in tailnet_ips(peer)}):
            raise ValueError("The wake sender must be a different computer from the sleeping PC.")
        endpoint = peer_address(peer)
        mac = wake_address(args.mac)
        current = find_peer(load_peers(owned=True), args.via)
        if not peer.get("ID") or current.get("ID") != peer["ID"] or peer_address(current) != endpoint:
            raise ValueError("The selected wake sender changed. Check Tailscale and retry.")
        send_remote(current, mac)
    else:
        send_local(wake_address(args.mac))
    if not target:
        return "Wake packet sent. Check Moonlight to confirm the PC is awake."
    deadline = time.monotonic() + args.timeout
    while time.monotonic() < deadline:
        if is_ready(target, args.port):
            return "Your host is responding. Open Moonlight."
        time.sleep(2)
    if check_pc(target, args.port, after_wake=True):
        return "Your host is responding. Open Moonlight."
    raise ValueError("Wake sent, but the PC did not reply. Check sleep, sign-in and Tailscale.")


def main(argv=None):
    """@brief Parse local CLI options. No hostnames or Ethernet addresses are saved."""
    parser = argparse.ArgumentParser(description="Wake your gaming PC. No router changes required.")
    how = parser.add_mutually_exclusive_group(required=True)
    how.add_argument("--via", metavar="HOME_PEER", help="Tailscale name of the awake computer on your home LAN")
    how.add_argument("--lan", action="store_true", help="Send from this computer while at home")
    how.add_argument("--status", metavar="GAMING_PC", help="Check Tailscale and the streaming host without sending wake")
    parser.add_argument("--mac", help="Physical Ethernet MAC of the gaming PC. Omit for a private prompt")
    parser.add_argument("--check", metavar="GAMING_PC", help="Also verify the gaming PC's Tailscale name")
    parser.add_argument("--port", type=int, default=48189, help="Host base port (Suncat 48189, Apollo 47989)")
    parser.add_argument("--timeout", type=int, default=60, help="How long to wait for the host, in seconds")
    args = parser.parse_args(argv)
    if args.status is not None and (not args.status.strip() or args.check is not None or args.mac is not None):
        parser.error("--status needs only a gaming PC name and an optional --port.")
    if any(name is not None and not name.strip() for name in (args.via, args.check)):
        parser.error("Supply a Tailscale device name.")
    if args.port not in (47989, 48189) or not 1 <= args.timeout <= 180:
        parser.error("Choose 47989 or 48189, with a timeout of 1 to 180 seconds.")
    try:
        print(run(args))
        return 0
    except (OSError, EOFError, subprocess.TimeoutExpired, http.client.HTTPException, json.JSONDecodeError):
        print("Suncat could not complete the check. Verify Tailscale and the selected connection.", file=sys.stderr)
        return 1
    except ValueError as exc:
        print(f"Suncat: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
