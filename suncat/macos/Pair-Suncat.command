#!/bin/bash
# @file Pair-Suncat.command
# @brief Check one private GameStream address, then open the Mac's existing Moonlight pairing UI.
# This helper never accepts, generates or logs a pairing code. Requires only stock macOS tools.
set -eu

# @brief Require an exact LAN or Tailscale IPv4 address and the dedicated Suncat discovery port.
validate_address() {
    local ip octet a b c d
    ip="${1%:48189}"
    [[ $ip =~ ^[0-9]+[.][0-9]+[.][0-9]+[.][0-9]+$ ]] || return 1
    IFS=. read -r a b c d <<< "$ip"
    for octet in "$a" "$b" "$c" "$d"; do
        [[ $octet =~ ^(0|[1-9][0-9]{0,2})$ ]] && ((octet <= 255)) || return 1
    done
    ((a == 10 || (a == 172 && b >= 16 && b <= 31) || (a == 192 && b == 168) ||
      (a == 100 && b >= 64 && b <= 127))) || return 1
    printf '%s:48189' "$ip"
}

# @brief Parse only the advertised GameStream ports. Discovery is a routing hint, never authentication.
suncat_ports() {
    [[ $1 == *'<ExternalPort>48189</ExternalPort>'* && $1 == *'<HttpsPort>48184</HttpsPort>'* ]]
}

# @brief A failed route or an unexpected server must never launch a different Moonlight tile.
pair_suncat() {
    local account host info answer
    account="/Applications/Moonlight.app"
    if [[ ! -x "$account/Contents/MacOS/Moonlight" ]]; then
        printf '%s\n' 'Install Moonlight for macOS in Applications first, then open this helper again.'
        return 1
    fi
    printf '%s\n' 'Suncat  /  Connect your Mac' '' \
        'On the PC, open Suncat → Pair device. Use the host address shown for this network.' \
        'Over Tailscale, choose the PC’s Tailscale address. Keep your codes private.' ''
    read -r -p 'Gaming PC address (with or without :48189)  ' answer || return 1
    if ! host=$(validate_address "$answer"); then
        printf '%s\n' 'Expected a private IPv4 with optional :48189. Leave out https:// and the dashboard port.'
        return 1
    fi
    if ! info=$(/usr/bin/curl -q --noproxy '*' --proto '=http' --connect-timeout 4 --max-time 7 \
            --max-filesize 65536 --fail --silent "http://$host/serverinfo"); then
        printf '%s\n' 'No reply from Suncat on 48189. Check that the host is running in streaming mode.' \
            'For Tailscale, allow this Mac in Suncat → Network options. The PC and Mac must both be connected.'
        return 1
    fi
    if ! suncat_ports "$info"; then
        printf '%s\n' 'That endpoint did not advertise Suncat’s expected ports. Confirm the address in the Windows launcher.'
        return 1
    fi
    if [[ $info == *'<hostname>Suncat</hostname>'* ]]; then
        printf '%s\n' 'A host named Suncat replied on 48189.'
    else
        printf '%s\n' 'The host has a custom name. Confirm you used the exact address shown on your PC.'
    fi
    printf '%s\n' 'Quit any other Moonlight windows first. Keep the Suncat pairing screen open on the PC.'
    read -r -p 'Open a fresh pairing request in Moonlight? [y/N]  ' answer || return 1
    [[ "$answer" == y || "$answer" == Y ]] || return 0
    /usr/bin/open -n "$account" --args pair "$host"
    printf '%s\n' 'Enter the new Moonlight code only in Suncat on the gaming PC.'
}

if [[ "$0" == "$BASH_SOURCE" ]]; then
    pair_suncat
fi
