# Suncat Session for Windows 11 x64

[**Download the 1.1.0 kit**](https://raw.githubusercontent.com/szaneer/Suncat/suncat-releases/session/1.1.0/Suncat-Session-Kit.zip) · [Checksums](../SHA256SUMS) · [Kit signature](https://raw.githubusercontent.com/szaneer/Suncat/suncat-releases/session/1.1.0/kit-manifest.txt) · [Source and verification](#verify-the-kit)

This preview pairs the original **Suncat 0.2.2** launcher with an optional **Suncat Session** window for virtual displays and controllers. It runs as a normal Windows user. Neither executable has a Windows publisher signature. Keep SmartScreen, Defender and Windows driver protections enabled. The kit uses a separate project signature and leaves the normal update channel alone.

**New in 1.1.0** — Put a virtual monitor on standby, have Suncat connect it when you start a virtual host, then release it when you stop. See [Use a temporary display](#use-a-temporary-display). Keep a compatible Windows display driver installed. The kit contains no drivers.

[**Watch the virtual display walkthrough**](../screens/virtual-display.mp4) · [English captions](../screens/virtual-display.vtt) · [Interactive offline guide](../README.md#offline-setup-guide)

The silent 64-second walkthrough uses the released WinForms controls with simulated devices. It skips the Windows and installer prompts. It shows 1080p120 in SDR and 4K60 HDR as separate checks.

**Before going remote**, pair the client, verify ordinary streaming and keep an independent way to sign back into Windows. Moving off Remote Desktop can leave the PC unlocked and visible locally. A virtual monitor cannot guarantee privacy. If the selected display disappears during play, the current Sunshine engine can select another screen. Stop the stream before changing monitors.

| On standby | While the virtual host runs |
| --- | --- |
| ![Standby with a Start with temporary screen button](../screens/session-standby.png) | ![Temporary screen with a Stop virtual host button](../screens/session-temporary.png) |

These screenshots use synthetic Windows state. The release was tested with .NET Framework metadata, Mono, simulated native devices and the original vendor downloads. A live Windows handoff, driver installation, HDR capture, game input and sustained frame delivery still need confirmation on real hardware.

## 1. Verify the launcher

- **Already running 0.2.0 or 0.2.1** — Choose **Updates & repair → Check now → Update to 0.2.2**. Wait for **Update ready**. Finish playing, stop the host, exit the launcher and reopen that same launcher. Check for **Suncat 0.2.2**. [Update and rollback details](../windows/Updates.md).
- **Using the kit directly** — Extract the ZIP. Open `Suncat-Session.exe`. Use **Show Suncat** to restore an existing launcher. When the host and launcher are closed, **Open Suncat 0.2.2** opens the included launcher after checking its exact SHA-256. An already staged newer release may take precedence. Session 1.1.0 requires the published 0.2.2 image.
- **Check the dashboard** — In Suncat, open the built-in dashboard and sign in privately. Use **Sign in again** if needed. When using Remote Desktop, **Dashboard only** lets you check the account without requiring a capture display. Verify the expected devices and network choices. Keep known-good access available while testing.
- **Prepare for a virtual host** — Stop streaming and any local-only dashboard from the launcher. End any Apollo stream. Leave Suncat open and choose **Refresh** in Session. It checks for the exact launcher in this Windows session and verifies the installed Sunshine host before starting. It reuses accounts, pairings and firewall choices. Make network changes in the launcher first.

## 2. Choose a display and gamepad

Use one display provider. The companion never installs a new root certificate, disables driver checks or changes the Windows login policy. Its setup buttons open the official, interactive programs after a review prompt. No third-party driver is included in the ZIP.

**If Windows App is your only way back in**, keep that session connected. You can update the launcher, check the dashboard and test input over the current stream without moving the desktop. Wait for an independent recovery path before changing displays, installing drivers that could require a restart or transferring the session. Wake-on-LAN can power on a PC but cannot sign in or restore a lost desktop.

| What Session shows | Next step |
| --- | --- |
| SudoVDA | Try the existing compatible 0.2 driver first. Session requests a temporary panel and holds its lease while running. [SudoVDA recommends Windows 11 24H2 or later](https://github.com/SudoMaker/SudoVDA/blob/a4b09fa2aa731a964d0cb5d139cb1e6240e4da12/README.md#notice) for full HDR support. |
| Virtual Display Driver | In Virtual Driver Control, enable one virtual screen. In Windows Display settings, choose **Extend**. Avoid duplicate or cloned displays. |
| No virtual driver detected | Review **Display setup**. In the vendor app, open **Dashboard → Download & install**. Review the driver approval separately. After setup, enable one screen, return to Session and refresh. |
| Gamepad already works | Keep the existing driver. Use a gamepad layout for Moonlight in Steam. |
| No ViGEmBus and no gamepad input | Review **Xbox setup** for the optional, retired ViGEmBus driver. If you use a licensed [Virtual HID driver](https://github.com/LizardByte/libvirtualhid/releases/latest), test it first. |
| ViGEmBus running | Leave your saved settings in place or select **Enable Xbox 360 input** to explicitly enable paired clients’ gamepads and choose Xbox 360 emulation for this host process. |

**Verify setup publishers.** Downloads use a fixed HTTPS origin, one allowed GitHub asset redirect, exact byte count and SHA-256, Windows Attachment Services and Windows Authenticode trust checks. The [pinned installer list](SetupFiles.cs) covers the installers below. Virtual Driver Control manages its own subsequent driver download, approvals and updates. Review those separately.

| Optional installer | Windows publisher | SHA-256 |
| --- | --- | --- |
| [Virtual Driver Control 2.0.1 x64](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/tag/26.12.3) | SignPath Foundation | `875b905fdc1b4b589f99bf96cdfa31cb3b813e7755738645326cee80e275f1cc` |
| [ViGEmBus 1.22.0](https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0) | Nefarius Software Solutions e.U. | `89220a7865076b342892f98865f3499fb7c4cfd673159e89d352c360fd014c6a` |

ViGEmBus is no longer maintained. Consider the risk of adding a retired kernel driver. Use an existing supported solution when available. A running bus by itself does not prove that gamepad input reaches a game. If Windows blocks an installation, retain those protections and use a supported alternative.

### Use a temporary display

On a PC with Virtual Display Driver, first try this with physical access and a working local monitor.

1. In Virtual Driver Control, enable **one** virtual screen. Choose **Extend** in Windows and keep the physical monitor as the main display. Move any work off the virtual screen.
2. Stop any stream and host. On the signed-in PC console, open Session, select **Virtual Display Driver** if prompted and choose **Refresh**. With a single wired or built-in primary and an independent virtual secondary, choose [**Use on demand**](../screens/session-demand.png). Confirm to disconnect only the virtual screen from this desktop. Windows may move open windows.
3. At **Virtual screen on standby**, choose **Start with temporary screen**. Session checks the physical primary, Windows monitor path and driver identity, asks Windows to validate the extension, then verifies the result and matches it to a fresh Sunshine display ID. It starts a host only after the match. Connect with Moonlight.
4. End the game and stream. Choose **Stop virtual host** in Session. A screen that Session connected returns to standby if the primary and layout still match. **Extend now** restores an ordinary extended desktop without starting a host.

This option uses [Windows display configuration](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-setdisplayconfig). Session requests a temporary layout for this sign-in without a driver restart or a saved topology. Sunshine can still change and restore Windows display settings during a stream. Check the layout after a restart. Standby disconnects the screen from the Windows desktop and leaves the driver installed. The temporary screen stays active across a brief Moonlight disconnect until you stop the host. There is one screen for that host. Separate clients do not get separate Windows desktops.

If the button is missing, check the **main display**, **Extend** and **one virtual monitor** settings. Session skips standby on a clone, additional active monitors, an ambiguous or missing path, a locked desktop or Remote Desktop. If the PC normally has no physical primary, keep the installed virtual screen active or use an existing compatible SudoVDA installation. Session never puts the only monitor on standby. If setup or recovery fails, use Windows **Settings → System → Display** to confirm the primary and extend or disconnect the virtual monitor manually before retrying.

### Switch between the LCD Deck and a TV

Check the actual Windows modes on the **virtual** monitor before switching between handheld and TV play. The sample `vdd_settings.xml` in [Virtual Display Driver 26.12.3 for x64](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/tag/26.12.3) lists 1920 × 1080, 2560 × 1440 and 3840 × 2160. Its [global rates](https://github.com/VirtualDrivers/Virtual-Display-Driver/blob/baae153a41ab5f2fae47a29268456116ecc12599/Virtual%20Display%20Driver%20(HDR)/MttVDD/Driver.cpp#L2784-L2795) include 60 and 120 Hz. A local installation can offer different modes.

| Client screen | Host and Moonlight target | Verify |
| --- | --- | --- |
| Steam Deck LCD | 1280 × 800 at 60 Hz, SDR | If missing, add this 16∶10 mode in Virtual Driver Control. The sample list omits it. Keep the TV modes. |
| External 120 Hz display | 1920 × 1080 at 120 Hz, SDR | Confirm the Deck output is also 120 Hz. Test 2560 × 1440 next. |
| External HDR TV | 3840 × 2160 at 60 Hz, HEVC HDR | Check the Windows HDR state and streamed signal separately from the TV output. |

End any stream and stop the host before changing driver settings. Allow for a display reset. If the PC has multiple GPUs, check the vendor app’s **GPU** panel and confirm Suncat Diagnostics reports the intended hardware encoder during a stream. Keep **Optimize game settings** enabled in Moonlight. Your account and device pairing can stay the same when you change modes.

### Check a controller independently of the display

1. Open Moonlight through Steam with a **Gamepad** layout. Connect to **Desktop** and open **Test controller** in Session. Press and release **A** twice without touching any controller on the host. If it works, confirm buttons and both sticks in a game before changing any drivers.
2. If only keyboard input works, check the gamepad setting and the latest stream in Suncat Diagnostics. A driver package can remain after Windows has removed its device. A different vendor’s virtual gamepad service also cannot establish compatibility. The [pinned Windows host](https://github.com/SunshineStream/Sunshine/blob/63d35f702ee9e362e43263742981836ec0710384/src/platform/windows/input.cpp#L666-L680) uses LizardByte Virtual HID or ViGEmBus for client gamepads.
3. If you already have a licensed Virtual HID installation, leave **Enable Xbox 360 input** unchecked. That switch selects ViGEmBus. [Virtual HID 2026.914.1218.10](https://github.com/LizardByte/libvirtualhid/releases/tag/v2026.914.1218.10) is the minimum supported version. This separate option requires a paid machine license. Session does not download it, purchase a license or activate it.
4. For games with keyboard and mouse support, Steam Input’s **Keyboard (WASD) and Mouse** template can provide temporary controls. Use the gamepad layout again for native tests. A keyboard mapping does not provide analog movement or gamepad feedback.

## 3. Start on the gaming PC

**At the console**, sign in locally, choose **Refresh** and then **Start on virtual display** or **Start with temporary screen**. Stay signed in. A locked PC or a sign-in screen can prevent capture.

**From Remote Desktop**, review [**Move this session to the PC**](../screens/session-handoff.png). Continue only if the PC is physically secure, no other person is using it and you can reconnect independently. The confirmation defaults to **No**. Windows may ask you for elevation. The tool requests a transfer of its own active session to an empty console through the [Windows session command](https://learn.microsoft.com/windows-server/administration/windows-commands/tscon). It cannot select another user, supply a password or unlock the PC. The request can be refused by Windows or by local policy. Simply closing the RDP window can leave a disconnected session without a usable display.

After the transfer, Session waits for a stable, active console. If the Virtual Display Driver screen is on standby, the reviewed handoff can extend it on the console. It matches the virtual screen against a fresh local Sunshine report and requests that screen as primary. A missing or ambiguous match stops startup. The display overrides apply to this host process. Session asks Sunshine to restore settings three seconds after disconnect. The original configuration files remain in place. It adds no service, login task, firewall rule or automatic startup.

Start the existing paired **Suncat → Desktop** connection in Moonlight. If video does not appear after startup, reconnect with Windows App, check Session, then stop the host if necessary. Reconnecting Remote Desktop can take over the display again. A code 503 after the app list loads can mean capture is unavailable. Check the active desktop, encoder and display before changing network rules or pairing again.

## 4. Prove each part of the stream

Enable hardware decoding and **Optimize game settings** in Moonlight. Sunshine needs that option to match the requested resolution automatically. For HDR, start with HEVC Main 10, an HDR-enabled external display, a compatible dock and the client's HDR option. The Steam Deck LCD's built-in panel is 60 Hz SDR.

| Test | What to look for |
| --- | --- |
| 120 fps | Start at 1080p120 in SDR. Try 1440p120 after it is stable. Confirm a 119.88 or 120 Hz source and 120 Hz output. Run **Check motion**. Compare Moonlight’s incoming and rendered fps while the marker moves. Repeat with a moving game for at least a minute and check dropped frames. |
| 4K60 HDR | Confirm 3840 × 2160 and 59.94 or 60 Hz, active Windows HDR, an HDR encoder report in Suncat Diagnostics and the display’s HDR indicator during the stream. A 10-bit SDR signal is possible. |
| Combined modes | Test 120 Hz HDR only where the client and TV expose that combination. 4K120 needs independent validation of the whole display path, decoder and network. |
| Controller | During a stream, open **Test controller** in Session. Leave it focused and press and release **A** twice on the Deck. Leave local controllers untouched. Verify a stick and buttons in the game or `joy.cpl`. |

The motion test is an SDR animation. Its redraw count measures local drawing calls, which can differ from captured and presented frames. The rate list shows modes Windows advertises. Older Windows color APIs report **Advanced color** when they cannot distinguish HDR from wide color. The controller test reads only the A-button bit from four XInput slots for up to 25 seconds. It requires two presses on one slot, resets on disconnect and ends on focus loss. It cannot distinguish a physical Xbox controller from a virtual one. It writes no input log.

## Stop or recover

Quit the game, end the stream in Moonlight and choose **Stop virtual host** in Session. Closing the window while it holds the host minimizes it. Session stops only the process it launched. If Sunshine restarted itself, stop it from Suncat instead. If the original launcher still shows **Start Suncat** after Session started a host, exit that idle launcher and reopen it to detect the running host. Keep Session open throughout.

A temporary SudoVDA panel is released on stop. A Virtual Display Driver screen that Session connected returns to standby after the original primary is restored. Session leaves an already-active monitor alone. If a screen was unplugged, a secondary became primary, Windows locked, or the companion crashed, check the layout manually. The driver stays installed and can be managed in its vendor app. Keep a working local display or other recovery path when changing drivers. Restore the correct primary display, resolution and HDR in Windows if a driver or crash prevented restoration. Return to normal streaming with the original launcher when needed.

## Verify the kit

Check the [published SHA-256 values](../SHA256SUMS) with `Get-FileHash .\Suncat-Session-Kit.zip -Algorithm SHA256`. For signature verification, use a trusted source checkout and download [kit-manifest.txt](https://raw.githubusercontent.com/szaneer/Suncat/suncat-releases/session/1.1.0/kit-manifest.txt) separately. With Python 3.11+ and `cryptography`, run the following from the repository root.

```sh
python3 suncat/session/kit.py verify Suncat-Session-Kit.zip kit-manifest.txt
```

For a copy of the earlier 1.0.0 kit and its original manifest, use `verify --version 1.0.0`. The verifier defaults to 1.1.0 and never takes the expected version from a download.

The signature covers the product `suncat-session-kit-x64-v1`, version, exact ZIP length, ZIP hash, companion hash and source revision. It uses the [existing project public key](../windows/update-key.txt) and a separate message format. The updater will reject a Session kit as a launcher. The signature does not establish Windows publisher trust.

## Build and test

Follow the [launcher's build guide](../README.md#build-from-source) first. Session builds against the same pinned .NET Framework 4.8 reference assemblies. Its production build excludes test fixtures and contains no service, network listener or external command interface.

```sh
python3 suncat/session/build.py --test
python3 -m unittest discover -s suncat/session/tests -p 'test_*.py'
```

On an isolated Linux x86-64 test system with Mono, Xvfb and a C11 compiler, run the following. The optional package directory must contain the original `Suncat-0.2.2.exe` and both named vendor installers from [SetupFiles.cs](SetupFiles.cs). Only hashes and sizes are read. Omit `--packages` to skip this check.

```sh
python3 suncat/session/build.py --forms --packages /path/to/verified-files
python3 suncat/session/tests/interop.py
python3 suncat/session/kit.py build cmake-build-suncat/Suncat-Session-Kit.zip
```

The last step requires the exact metadata-checked launcher release. The isolated interop fixture tests native argument layouts, offsets, mode enumeration, monitor identity and controller sampling against synthetic data. It also checks the following cases.

- Standby and extension are simulated against a separate HDMI primary. The fixture checks the exact supplied display paths and timing data, validation before apply, nonpersistent flags, rejected changes, a lock during activation, a changed route and cleanup.
- A 4K, 32 Hz Remote Desktop signal cannot qualify as a virtual monitor. A disconnected desktop can deny access to the Windows display list.
- The handoff checks reject a locked desktop, an occupied console, missing permissions, truncated replies and a background window. The fixture checks that native query buffers and desktop handles are released.
- A 120 Hz display with a 10-bit signal and an HDR preference can still be in SDR. Active 59.94 Hz and 119.88 Hz HDR signals are distinct from the older advanced color indication.
- A missing gamepad bus and a disconnected controller are separate observations. A controller that reconnects has to register two new presses.

The fixture makes no Windows changes and never calls the transfer program. Test real driver installation, sign-in, capture, disconnect, recovery and game input on a Windows 11 test PC before depending on remote use.
