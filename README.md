# Suncat 0.2.1 for Windows 11 x64

[Source and build guide](https://github.com/szaneer/Suncat/tree/c53775abc1a262c122267fa4fc0fe4cdb614b6ba/suncat) · [Downloads and SHA-256 checksums](windows-x64/0.2.1) · [Release signature format](https://github.com/szaneer/Suncat/blob/c53775abc1a262c122267fa4fc0fe4cdb614b6ba/suncat/windows/Updates.md)

The Windows launcher is a preview without an Authenticode publisher signature. Keep Windows protection enabled. The updater verifies the signed manifest and executable. A 0.1.x launcher requires a one-time manual upgrade. Finish your stream and exit the old launcher before opening the new copy. Keep your existing config folder.

Source for every build is linked in its SOURCE.txt. Suncat uses GPLv3. Microsoft WebView2 components are distributed under the accompanying license. Third-party notices are also embedded in the launcher.

## Suncat for Mac

[Download the 0.1.0 source and setup video](macos-source/0.1.0) · [Build guide](https://github.com/szaneer/Suncat/tree/suncat-mac/suncat/macos)

The Apple silicon developer preview builds from pinned Moonlight Qt sources. The package includes the changes and build scripts. No compiled Mac app is included.

## Suncat Connect

[Download the wake and route tools](connect/0.2.1) · [Read the guide](https://github.com/szaneer/Suncat/blob/suncat/suncat/wake/Readme.txt)

Run a foreground status check on a Mac or Steam Deck. You can also request Wake-on-LAN from home or through another computer on Tailscale. Nothing installs in Windows.
