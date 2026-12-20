#!/usr/bin/env python3
"""@file
@brief Wake one gaming desktop on the LAN or through an existing Tailscale peer.
"""

import argparse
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


def normalize_mac(value):
    """@brief Return a canonical Ethernet address suitable for a magic packet."""
    if not re.fullmatch(r"(?:[a-fA-F0-9]{2}[:-]?){5}[a-fA-F0-9]{2}", value.strip()):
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


def load_peers():
    """@brief Use local Tailscale status without storing or printing the peer list."""
    result = subprocess.run([tailscale(), "status", "--json"], timeout=8, capture_output=True, check=False)
    if result.returncode:
        raise ValueError("Could not read Tailscale status. Check the app is connected.")
    status = json.loads(result.stdout)
    if not isinstance(status, dict) or status.get("BackendState") != "Running":
        raise ValueError("Connect this device to Tailscale first.")
    peers = status.get("Peer")
    if not isinstance(peers, dict) or not all(isinstance(p, dict) for p in peers.values()):
        raise ValueError("No Tailscale peers are available. Check your account and connection.")
    return list(peers.values())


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
    return [ip for ip in map(ipaddress.ip_address, peer.get("TailscaleIPs") or [])
            if any(ip in net for net in networks)]


def peer_address(peer):
    """@brief Resolve the optional Wake-on-LAN service using only the peer's advertised API."""
    if peer.get("Online") is False:
        raise ValueError("The apartment computer is offline. It must stay awake.")
    for url in peer.get("PeerAPIURL") or []:
        parsed = urllib.parse.urlsplit(url)
        if (parsed.scheme == "http" and parsed.hostname and not parsed.username
                and not parsed.password and parsed.port and parsed.path in ("", "/")
                and not parsed.query and not parsed.fragment):
            ip = ipaddress.ip_address(parsed.hostname)
            if ip in tailnet_ips(peer):
                return str(ip), parsed.port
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
        result = json.loads(response.read(16384))
        if not isinstance(result, dict) or not isinstance(result.get("SentTo"), list) or not result["SentTo"]:
            raise ValueError("The peer did not report any successful sends. Check its Ethernet or Wi-Fi connection.")
        if result.get("Errors"):
            print("Some adapters could not send. Only a host response confirms wake.", file=sys.stderr)
    finally:
        conn.close()


def is_ready(address, port):
    """@brief Check only the requested GameStream endpoint for a server response."""
    conn = http.client.HTTPConnection(address, port, timeout=1.5)
    try:
        conn.request("GET", "/serverinfo")
        response = conn.getresponse()
        data = response.read(32768)
        return response.status == 200 and b"<hostname>" in data and b"<appversion>" in data
    except (OSError, http.client.HTTPException):
        return False
    finally:
        conn.close()


def run(args):
    """@brief Send one request and optionally wait for a response from the specified gaming PC."""
    mac = normalize_mac(args.mac)
    peers = load_peers() if args.via or args.check else []
    target = None
    if args.check:
        pc = find_peer(peers, args.check)
        target = next((str(ip) for ip in tailnet_ips(pc) if ip.version == 4), None)
        if not target:
            raise ValueError("The gaming PC needs a Tailscale IPv4 address for this check.")
        if is_ready(target, args.port):
            return "Your host is already responding. Open Moonlight."
    if args.via:
        peer = find_peer(peers, args.via)
        if args.check and peer is pc:
            raise ValueError("The wake sender must be a different computer from the sleeping PC.")
        send_remote(peer, mac)
    else:
        send_local(mac)
    if not target:
        return "Wake packet sent. Check Moonlight to confirm the PC is awake."
    deadline = time.monotonic() + args.timeout
    while time.monotonic() < deadline:
        if is_ready(target, args.port):
            return "Your host is responding. Open Moonlight."
        time.sleep(2)
    raise ValueError("Wake sent, but the streaming host did not respond. Check sleep, sign-in, firewall and port.")


def main(argv=None):
    """@brief Parse local CLI options. No hostnames or Ethernet addresses are saved."""
    parser = argparse.ArgumentParser(description="Wake your gaming PC. No router changes required.")
    how = parser.add_mutually_exclusive_group(required=True)
    how.add_argument("--via", metavar="HOME_PEER", help="Tailscale name of the awake computer on your home LAN")
    how.add_argument("--lan", action="store_true", help="Send from this computer while at home")
    parser.add_argument("--mac", required=True, help="Physical Ethernet MAC of the gaming PC")
    parser.add_argument("--check", metavar="GAMING_PC", help="Also verify the gaming PC's Tailscale name")
    parser.add_argument("--port", type=int, default=48189, help="Host base port (Suncat 48189, Apollo 47989)")
    parser.add_argument("--timeout", type=int, default=60, help="How long to wait for the host, in seconds")
    args = parser.parse_args(argv)
    if args.port not in (47989, 48189) or not 1 <= args.timeout <= 180:
        parser.error("Choose 47989 or 48189, with a timeout of 1 to 180 seconds.")
    try:
        print(run(args))
        return 0
    except (ValueError, OSError, subprocess.TimeoutExpired, http.client.HTTPException) as exc:
        print(f"Suncat: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
