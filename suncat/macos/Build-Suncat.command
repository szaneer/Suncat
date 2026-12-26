#!/bin/bash
# @file Build-Suncat.command
# @brief Build Suncat locally using an existing Apple toolchain. No package or system changes.
set -euo pipefail
cd "$(dirname "$0")"
if [[ "$(uname -s)" != Darwin || "$(uname -m)" != arm64 ]]; then
  printf '%s\n' 'Use this build on an Apple silicon Mac in a native Terminal session.' >&2
  exit 1
fi
if ! /usr/bin/xcode-select -p >/dev/null 2>&1; then
  printf '%s\n' 'Suncat needs Apple developer tools and Qt for macOS. See README.md.' >&2
  exit 1
fi
python3 build_client.py --reveal "$@"
