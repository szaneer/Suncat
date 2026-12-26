#!/usr/bin/env bash
# @file test-wake.sh
# @brief Build the offline Qt test without invoking a local CLI or sending packets.
set -euo pipefail
cd "$(dirname "$0")"
out="$(mktemp -d "$PWD/cmake-build-wake-XXXXXXXX")"
moc="$(pkg-config --variable=libexecdir Qt6Core)/moc"
"$moc" client/backend/suncatwake.h -o "$out/moc_suncatwake.cpp"
# All package flags are provided by the installed Qt development kit.
c++ -std=c++17 -Wall -Wextra -Werror -fPIC -Iclient/backend test-wake.cpp client/backend/suncatwake.cpp \
    "$out/moc_suncatwake.cpp" $(pkg-config --cflags --libs Qt6Core Qt6Network) -o "$out/test-wake"
"$out/test-wake"
