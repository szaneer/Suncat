#!/bin/bash
# @file test-pair.sh
# @brief Check address and advertised-port validation without a network or a Mac.
set -eu
cd "$(dirname "$0")"
source ./Pair-Suncat.command
for address in 10.4.0.4 172.16.3.1 172.31.255.1 192.168.1.7 100.64.0.1 100.127.255.254; do
    [[ $(validate_address "$address") == "$address:48189" ]]
    [[ $(validate_address "$address:48189") == "$address:48189" ]]
done
for invalid in '' 127.0.0.1 0.0.0.0 localhost 10.00.1.2 10.2.3.256 172.32.1.1 172.15.0.1 192.169.1.1         10.0.0.1:47989 10.0.0.1:48190 100.63.0.3 100.128.0.9 '10.0.0.1?foo' '10.0.0.1/24'         '10.0.1.1:48189:48189' '10.1.1.1;echo' $'10.0.1.1\n' '10.0.0.1@invalid' 'https://192.168.0.1'; do
    if validate_address "$invalid" >/dev/null; then exit 1; fi
done
suncat_ports '<root><ExternalPort>48189</ExternalPort><HttpsPort>48184</HttpsPort></root>'
if suncat_ports '<root><ExternalPort>47989</ExternalPort><HttpsPort>47984</HttpsPort></root>'; then exit 1; fi
if suncat_ports '<root><ExternalPort>48189</ExternalPort><HttpsPort>47984</HttpsPort></root>'; then exit 1; fi
echo "Pairing helper tests passed."
