# Suncat 0.2.2 for Windows 11 x64

[Source and build guide](https://github.com/szaneer/Suncat/tree/0ffd26fa8238b2996073f2591058f7e0513e0044/suncat) · [Downloads and SHA-256 checksums](windows-x64/0.2.2) · [Release signature format](https://github.com/szaneer/Suncat/blob/0ffd26fa8238b2996073f2591058f7e0513e0044/suncat/windows/Updates.md)

The Windows launcher is a preview without an Authenticode publisher signature. Keep Windows protection enabled. The updater verifies the signed manifest and executable. A 0.1.x launcher requires a one-time manual upgrade. Finish your stream and exit the old launcher before opening the new copy. Keep your existing config folder.

Source for every build is linked in its SOURCE.txt. Suncat uses GPLv3. Microsoft WebView2 components are distributed under the accompanying license. Third-party notices are also embedded in the launcher.

On 0.2.0 or 0.2.1, choose **Check now** and **Update to 0.2.2**. Finish playing, stop the host, exit and reopen your existing launcher. This version keeps the built-in dashboard open during sign-in. If you dismiss the login prompt, choose **Sign in again** in the dashboard.

## Optional Suncat Session for Windows

[Download the 1.1.0 kit](https://raw.githubusercontent.com/szaneer/Suncat/7eb2889b6effb50e01980bc86ac24c4ca4df217c/session/1.1.0/Suncat-Session-Kit.zip) · [Guide](https://github.com/szaneer/Suncat/blob/fc8f29a2a1c79c052f95c2e84e5bcd392a1e840d/suncat/session/README.md) · [Offline setup guide](https://raw.githubusercontent.com/szaneer/Suncat/suncat-releases/guides/1.1.0/Suncat-Setup-Guide-1.1.0.zip) · [Walkthrough](https://raw.githubusercontent.com/szaneer/Suncat/6c77a7ab8629276d44c3561c2bbe7ad2f26ee3b4/suncat/screens/virtual-display.mp4) · [Source](https://github.com/szaneer/Suncat/tree/0c0bc4418fc6a7df25c572db186323131667f308/suncat/session) · [Signature and checksums](session/1.1.0)

The kit contains the original 0.2.2 launcher and an optional tool for virtual displays, motion and controller testing. Session 1.1.0 can extend the desktop onto a supported virtual monitor while the virtual host runs and return it to standby on stop. Keep a physical main monitor for this option. If the virtual screen is your only display, leave it active. The project signature covers the ZIP. Neither Windows program has an Authenticode publisher signature. Driver installation is separate. Keep Windows security enabled.

Keep Windows App connected if it is your only way back in. Read the recovery guide before moving a session. This disconnects Remote Desktop and may leave the PC unlocked and visible locally. The Windows handoff, driver setup and live stream still need verification on real hardware.

## Suncat for Mac

[Download the 0.1.0 source and setup video](macos-source/0.1.0) · [Build guide](https://github.com/szaneer/Suncat/tree/suncat-mac/suncat/macos)

The Apple silicon developer preview builds from pinned Moonlight Qt sources. The package includes the changes and build scripts. No compiled Mac app is included.

## Suncat Connect

[Download the wake and route tools](connect/0.2.1) · [Read the guide](https://github.com/szaneer/Suncat/blob/suncat/suncat/wake/Readme.txt)

Run a foreground status check on a Mac or Steam Deck. You can also request Wake-on-LAN from home or through another computer on Tailscale. Nothing installs in Windows.
