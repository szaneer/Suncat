# Suncat for Windows

[**Download Suncat 0.2.2 for Windows x64**](https://raw.githubusercontent.com/szaneer/Suncat/suncat-releases/windows-x64/0.2.2/Suncat.exe) · [ZIP with local diagnostics](https://raw.githubusercontent.com/szaneer/Suncat/suncat-releases/windows-x64/0.2.2/Suncat-Windows.zip) · [Checksums](SHA256SUMS) · [Updates and repair](windows/Updates.md)

**On 0.2.0 or 0.2.1?** Open **Updates & repair** or the version button. Choose **Check now**, then **Update to 0.2.2**. Finish playing, stop the host, exit Suncat and reopen the same launcher. Verify **Suncat 0.2.2** in the title bar. If a previously opened browser tab works, leave it open until you have verified the built-in dashboard.

**Remote Desktop, headless 120 Hz, HDR or gamepads** — The optional [Suncat Session 1.1.0 preview](session/README.md) connects a compatible virtual monitor on demand, checks the current signal, offers a reviewed handoff to the PC console and includes motion and controller tests. The kit includes the original 0.2.2 launcher. A transfer can leave the gaming PC unlocked and visible locally. Read the recovery instructions before trying it.

**Stuck on “You’re signed out”?** Version 0.2.2 keeps the built-in dashboard open while WebView2 prompts for your Suncat account. If you dismiss the prompt, choose **Sign in again**. The update also includes [source display and gamepad diagnostics](screens/source-display.png) without changing the Windows display or installing drivers. The screenshot uses sample data.

**Already using 0.1.x?** Finish playing, stop the host and exit the old launcher. Keep your existing installation and open the new copy as your regular Windows user. Check for **Suncat 0.2.2** in the title bar. It keeps your login, pairings and settings. The Windows EXE is a preview without an Authenticode publisher signature. Keep Windows security enabled. For remote upgrades, keep a working way back into the PC.

**Start here with the regular [Moonlight Qt](https://github.com/moonlight-stream/moonlight-qt/releases/tag/v6.2.0) client.** The Windows preview adds a portable launcher, dashboard, Steam Deck shortcuts and optional network rules to a pinned build of [Sunshine](https://github.com/SunshineStream/Sunshine/releases/tag/v2026.914.233613). The audio, video, input and connection protocols are Sunshine's. You can keep Apollo installed.

[Watch the 69-second setup](screens/onboarding.mp4) · [Watch WireGuard setup](screens/wireguard.mp4) · [Network guide](windows/Networking.md) · [Check a download](#verify-the-preview)

**Using a Mac?** Use the PC’s own private address followed by **:48189** in Moonlight. For developers, the separate [Suncat for Mac preview](https://github.com/szaneer/Suncat/tree/suncat-mac/suncat/macos) has a [source package](https://github.com/szaneer/Suncat/tree/suncat-releases/macos-source/0.1.0) and [42-second walkthrough](https://raw.githubusercontent.com/szaneer/Suncat/suncat-mac/suncat/screens/mac-preview.mp4). It needs an Apple silicon build and uses its own pairing. The recording shows the shared Qt interface on an isolated Linux desktop.

These earlier recordings show the launcher and dashboard with simulated installs, accounts and devices. The Windows authorization prompts are omitted. The [offline setup guide](#offline-setup-guide) adds a separate virtual display preview and can pause at each step.

## First stream

1. Sign in to Windows 11 x64 as a normal user. Leave **Headless mode** off for your first test. Start with one active screen, an up-to-date GPU driver, a working playback device and an existing virtual gamepad driver if you want to use the Deck controls. Keep a local way to recover before trying the remote setup.
2. [Verify your download](#verify-the-preview). If you have the ZIP, extract it. If you have just `Suncat.exe`, it works on its own. Open `Suncat.exe` as a normal user. The preview is unsigned. Do not disable Windows protections. [Build it locally](#build-from-source) if needed.
3. Select **Allow home streaming** on trusted, private Ethernet. For travel, open [**Network options**](windows/Networking.md) to install or open Tailscale or WireGuard. Finish sign-in or tunnel activation in the official app. Refresh and choose **your Mac or Deck’s Tailscale IPv4 or your WireGuard peer**. These options are independent. Review the publisher and Windows approval prompts for VPN setup and Suncat firewall rules. Decline broad firewall exceptions.
4. Choose **Install and start**. The launcher downloads the official 36 MiB portable archive or uses a matching `Sunshine-Windows-AMD64-lite.zip` beside it. It verifies the archive's size and [pinned SHA-256](windows/Package.cs) before extraction.
5. Choose **Open dashboard** on the gaming PC. Suncat checks the host process and the local certificate inside a private Microsoft Edge WebView2 window. Create a unique login and wait for the host to start. If you already created an account, sign in with that login. No certificate installation or browser exception is needed. A bookmark to the local HTTPS site can still show the self-signed certificate warning.
6. In Moonlight, manually add the **PC's** address with `:48189` appended. At home, copy the LAN address shown in Suncat. Away, use the PC's Tailscale or WireGuard tunnel address. Approve only your own request in **Pair device**, then select **Desktop**. Check audio, controls and the stream statistics. Pair before you leave.

### Finding the right PC

**Moonlight shows a code while Suncat is waiting.** Cancel the old attempt. Use Add PC and the gaming PC’s own Tailscale IPv4 with `:48189` when away. At home use its LAN IPv4 with the same port. Select the new Suncat tile. A saved Apollo tile or the default Sunshine port can point elsewhere. The dashboard lists a detected Tailscale address even if Suncat didn’t create the firewall rule. An address hint alone cannot confirm access. The dashboard port `48190` is for administration from the gaming PC only.

**Pairing notifications.** Leave the signed-in Overview or Devices page open or minimized. A Windows notification opens the matching request for review. The displayed name comes from the client. Verify the request and enter Moonlight's current four-digit code on the host. The code is required for the standard protocol. Changing requests clears the input. Closing the dashboard ends this private session. Right-click the Suncat icon in the notification area for pairing, dashboard and update actions. Windows may hide the icon under the arrow.

**Account created, offline or using Remote Desktop.** Check the launcher first. **Dashboard only** runs the local site without a streaming display, firewall changes or remote clients. Sign in there to manage your settings, then stop that dashboard and start the host when ready to stream. [Headless setup](#headless-mode) requires access to the Windows console session.

**Updates.** Suncat checks signed metadata when opened unless you disable the switch under **Updates & repair**. Only **Update** fetches a new executable. Finish playing and exit before reopening the same launcher. [How verification, fallback and repair work](windows/Updates.md).

### Pick a starting point

| Display | Stream | Video at home | Video away |
| --- | --- | ---: | ---: |
| Steam Deck LCD | 1280 × 800, 60 fps, SDR | 15 Mbps | 10 Mbps |
| TV with HDR | 3840 × 2160, 60 fps, HDR10 | 65 Mbps | 40 Mbps |
| Fast display | 1920 × 1080, 120 fps, SDR | 35 Mbps | 20 Mbps |

Choose **HEVC** with hardware decoding first. Leave headroom for audio, error correction, transport overhead and other traffic. Select a shortcut on the dashboard to adjust these numbers. The optional download is a Bash script for the Moonlight Flatpak. Transfer it privately to the Deck, mark it executable in Desktop Mode, add it to Steam as a non-Steam game, set the shortcut resolution to Native and test in Game Mode. The script contains a host address. Never post it publicly.

The built-in LCD is 60 Hz SDR. If the [virtual display](session/README.md#switch-between-the-lcd-deck-and-a-tv) is missing 1280 × 800, add that 16∶10 mode at 60 Hz in Virtual Driver Control before starting the host. On external displays, check the entire dock, cable, HDMI or DisplayPort, SteamOS output mode, HDR support and TV Game Mode. Verify 1080p120 and 4K60 separately before testing 4K120. The Deck, game, encoder, decoder and display must all sustain the target. Selecting a shortcut does not change the timing of a physical Windows display. A high-bandwidth 4K stream can feel slower than 800p on a congested connection.

### Play away

[Download Suncat Connect](https://raw.githubusercontent.com/szaneer/Suncat/suncat-releases/connect/0.2.1/Suncat-Connect.zip) · [Helper guide](wake/Readme.txt) · [Checksums](SHA256SUMS)

Check the gaming PC without sending a wake packet. From the extracted folder, run `perl Wake.command --status` on a Mac or `python3 suncat_wake.py --status gaming-pc` with the actual Tailscale computer name on SteamOS. If the PC replies but Suncat does not, check the host and authorized device in Windows. If neither answers, sleep and a broken connection are both possible. Use `--check` with the [wake instructions](wake/Readme.txt) to check first and wake if needed. These tools run on demand.

- Use a direct peer-to-peer Tailscale path when possible. Do not forward router ports. You do not need to route internet traffic through the apartment or home exit node. At home, the ordinary LAN address avoids the tunnel. Merely running Tailscale will generally have little effect when playing locally.
- Keep the gaming PC signed in with Suncat running before it sleeps. Wake-on-LAN cannot launch apps or sign you in after a reboot. Do not enable automatic login. A locked desktop, UAC secure desktop or a driver that resets during resume can require local intervention. Test sleep, wake, unlock and a full stream using a second network before relying on it.
- Wake requests sent from another network need an awake peer on the PC's LAN. Your existing exit node can serve as that peer if it supports Tailscale wake requests, stays awake and is on the same broadcast network. See the [Mac and SteamOS wake instructions](wake/Readme.txt).
- In the installed host, open **Network options → Tailscale**, choose your online device and use **Test route**. This quick check uses five samples after path negotiation. Direct and relayed traffic can have substantially different latency.
- Run `python3 suncat_route.py --save` on the client from the [wake folder](wake) at idle and again during a stream. Compare the path, median RTT, 95th percentile and missed probes. Look for [relays](https://tailscale.com/kb/1257/connection-types) and loaded latency. A prompt wake acknowledgement is not evidence that the stream is ready.
- Enable the optional session report on a downloaded shortcut, play for at least a minute, then quit the stream. The script filters numerical Moonlight metrics into `~/Suncat/session-*.txt`. Read it under **Diagnostics** on the PC. This step requires transferring that file. No remote dashboard is needed. The browser does not upload reports.

### Measure and experiment

**Check the signal in 0.2.1 or later.** After starting a stream, open **Diagnostics → Check the source display**. Compare the captured desktop, refresh rate and encoder color with the Deck, Mac or TV mode you want. This view ignores startup probes and keeps the last stream separate from a new one. Switching targets is read-only. An active 32 Hz desktop can explain receiving about 32 frames per second at a 60 fps request. A 4K stream can be scaled from a smaller desktop. HEVC Main10 can carry SDR. Check the encoder for HDR and confirm HDR on the TV itself.

Keep Remote Desktop available if it's your only way back in. It can replace the console display with a slower SDR desktop and consume bandwidth alongside Moonlight. A listed monitor or installed driver cannot tell you which screen is actually being captured. Test the console with a local sign-in or another verified way to reconnect. Check the Windows display mode, Windows HDR and the game's output, then compare a moving scene with Moonlight statistics.

**Check the controller.** A Steam virtual controller on the Deck is only the client half. Use **Diagnostics → Check controller input** to review host-side failures, then open Windows Game Controllers with `joy.cpl` during a stream and verify button responses. A compatible driver file can still be inactive. Sunshine supports [Virtual HID](https://github.com/LizardByte/libvirtualhid/releases/latest) with a machine license and the retired [ViGEmBus](https://github.com/nefarius/ViGEmBus) fallback for Xbox 360 and DualShock 4. The original launcher leaves driver installation to you. [Suncat Session](session/README.md) can open the interactive vendor setup and check for two separate A presses.

Open the [Latency Lab](experiments/README.md) for a phone-based button-to-screen test, camera simulations and learned upscaling. The measurement tab works with regular Moonlight. For an actual streaming experiment, [install the separate Lab client](experiments/README.md#try-a-real-stream-on-the-deck) on the Deck, pair it independently and open **Suncat Lab** in an SDR shortcut. Try one effect at a time. Check the performance report and use the ordinary client for HDR.

## Headless mode

Use the main Windows desktop on the PC. Windows Remote Desktop (RDP) can create a separate session that hides the PC’s local display hardware. If RDP or Apollo is your only way in, keep that connection open. Use **Dashboard only** to sign in without capturing the current display. Wait until you have a reliable way back in before switching displays or stopping a stream.

**Virtual Display Driver or no compatible driver installed.** Use [Suncat Session](session/README.md#use-a-temporary-display). Its **Display setup** opens the vendor installer after review. With one active physical main display and one extended virtual monitor, use **Use on demand** and then **Start with temporary screen**. Stop the virtual host in Session to return the screen to standby. If the virtual monitor is your only display, leave it active. [Watch the 64-second UI preview](screens/virtual-display.mp4) · [Captions](screens/virtual-display.vtt)

**Existing SudoVDA 0.2 driver.** When ready, stop the Suncat host, finish any Apollo stream, then turn on **Headless mode** in the original launcher and choose **Start Suncat**. The launcher does not change driver installations. It waits for Windows to register the requested panel. It checks the panel’s hardware identity or its unique active Windows display path against a fresh Sunshine report, even if Windows leaves the panel name blank. It retries one early or incomplete report. A failed match stops headless startup.

**Retry headless setup** keeps the virtual display selected. **Use current screen** only changes the selection. Choose **Start Suncat** separately if you intend to stream that desktop. Never send a complete log, a device identifier or a pairing code for troubleshooting.

| Code | What to check |
| --- | --- |
| H01 | Windows restricted display access or only exposed a remote adapter. Try from the unlocked PC’s main desktop. |
| H02 | Windows has not registered the requested target. Check Display settings and retry. |
| H03 | The panel shares a source. If safe to do so, choose Extend in Display settings. |
| H04 | Sunshine did not return a readable display list. Try starting with Headless mode off. |
| H05 | The list did not identify the requested panel. Try from the main desktop and verify that the panel appears in Display settings during startup. |
| H06 | Conflicting or duplicate identities prevented selection. Check display changes before retrying. |
| H07 | A custom headless profile needs attention. Stop the host, back up `headless.conf`, and move it out of the config folder if you want to regenerate it. |

The headless profile asks Sunshine to make this panel primary during a session, match the client mode where supported, then restore display settings after disconnect. Keep the tray process alive for the virtual display lease. Stop the host to release the panel. Driver version, offered modes and Windows HDR support matter. A physical display or an appropriate EDID emulator remains an option if the driver is unavailable. Check streaming without the monitor **while you can still reconnect it**.

## Trust and recovery

- This is a per-user installation under `%LOCALAPPDATA%\Suncat`. Your Windows account and existing drivers are part of the trust boundary. Don't run the launcher or streaming host as administrator. The signed-in session needs access to the games you launch.
- A paired device can see your desktop and control the PC. Use a private tailnet with restrictive access controls. Pause or revoke a lost device immediately and remove its firewall rule. Never publish credentials, addresses, PINs, config folders, screenshots of real pairings or full logs.
- New profiles require encryption on both LAN and WAN, disable UPnP and restrict the management UI to the PC. **Advanced** opens Sunshine's own tools, including application commands. Treat changes there as privileged. Avoid changing security settings, ports and paths.
- The optional firewall rules target this copy of Sunshine, TCP 48184/48189/48210 and UDP 48198/48199/48200 on selected interfaces. They exclude the management port 48190. Existing rules and third-party firewalls can change effective access.
- To remove Suncat's rules, turn off home streaming and both VPN options and apply. Manage installed VPNs separately. Stop the host and close the launcher. Back up any needed config and pairings privately before removing the portable folder. There is no Suncat background service.
- This preview uses the pinned upstream binary. Review [upstream security advisories](https://github.com/SunshineStream/Sunshine/security/advisories) and recheck version, archive, executable and library digests together before updating. An asset digest checks file identity. It does not prove that the software is free of defects.

## Verify the preview

The [checksums](SHA256SUMS) identify specific preview files. Preview 0.2.2 targets Microsoft's .NET Framework 4.8 APIs. The [matching 0.2.2 source record](https://github.com/szaneer/Suncat/blob/suncat-releases/windows-x64/0.2.2/SOURCE.txt) links to source that includes the [compatibility check](tests/README.md#windows-compatibility). The Lab source bundle includes its own copy of the pinned module sources and build instructions. File checksums are useful for identifying downloads. They do not replace code signing or guarantee that a build is safe. The Windows preview has a signed update record and no Authenticode publisher signature. The Lab Flatpak is unsigned.

The standalone `Suncat-0.2.2.exe` is identical to `Suncat.exe` inside the ZIP. In PowerShell, open the download folder and run the command for your file. Adjust the filename to match the download.

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\Suncat-0.2.2.exe
```

For the complete Windows ZIP, use

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\Suncat-Windows-0.2.2.zip
```

Compare every character with the corresponding line in the [repository copy](https://github.com/szaneer/Suncat/blob/suncat/suncat/SHA256SUMS). Letter case is immaterial. On Linux use `sha256sum Suncat-Lab.flatpak`. If a value differs or a security warning blocks the app, stop and check the source.

## Offline setup guide

[Download the offline guide](https://raw.githubusercontent.com/szaneer/Suncat/suncat-releases/guides/1.1.0/Suncat-Setup-Guide-1.1.0.zip) · [Check the SHA-256](SHA256SUMS)

Extract the ZIP and open `Suncat-Setup-Guide.html` in a browser with H.264 support. Choose **Full setup**, **WireGuard** or **Virtual display**. Turn on **Pause after each step** to follow along. Use the chapter list or select a line in the transcript to replay that moment. The guide only plays the preview. It cannot configure your PC or join a network.

![Suncat setup player with chapter controls and optional pauses](screens/guide.png)

To build it locally, install the Node dependencies below, then run `python3 suncat/walkthrough/build.py`. The single HTML file in `cmake-build-suncat` includes all three MP4s and their transcripts. Append `#virtual-display` to the local file URL to open the display steps directly. See [the source](walkthrough) and [playback tests](tests/guide_ui.py).

## Build from source

Use the `suncat` branch, Node 24 with npm, Python 3.11+ and Playwright for Python with Chromium. On Windows use the standard .NET Framework 4.x x64 compiler. On Linux use Mono with mcs. Both builds use the same [pinned Microsoft .NET Framework 4.8 reference assemblies](framework.py). The build downloads these, Mono.Cecil and the WebView2 SDK from NuGet once and verifies them on every build. Only two managed WebView2 adapters, the x64 loader and license are redistributed from the SDK. Compiling the launcher does not build the native Sunshine server. The regular Sunshine build is separate and requires the upstream submodules.

```sh
git clone --branch suncat https://github.com/szaneer/Suncat.git
cd Suncat
npm ci --ignore-scripts
npm run suncat:test
npm run suncat:build
python3 -m pip install playwright==1.62.0 cryptography
python3 -m playwright install chromium
python3 suncat/build.py
python3 suncat/pack.py
```

Run Python in a virtual environment. If `chromium` is on PATH, the build uses it. Otherwise it uses Playwright's browser. The output is `cmake-build-suncat/Suncat-Windows.zip`. On Windows follow the [MSYS2 UCRT64 instructions](../AGENTS.md) in this checkout. See [desktop build scripts](build.py), [dashboard source](../src_assets/common/assets/web/suncat) and [portable setup instructions](windows/Start-here.txt).

## Verification and contributions

The [test guide](tests/README.md) covers a real Linux Sunshine server, Moonlight Qt, software encoding and decoding, a browser exercising the dashboard, and a Mono check of the Windows installer against the original archive. Linux tests establish interoperability in a controlled environment. They cannot establish Windows startup, gamepad emulation, GPU throughput, actual HDR output, sleep recovery or end-to-end network performance. Validate each on hardware before leaving the PC unattended.

Suncat is an independent GPLv3 fork. See [LICENSE](../LICENSE), [NOTICE](../NOTICE) and installed third-party license files. The original [Sunshine release](https://github.com/SunshineStream/Sunshine/tree/63d35f702ee9e362e43263742981836ec0710384) is the baseline. The work on this branch includes substantial AI assistance. For an upstream contribution, isolate one change on the current upstream default branch, adapt it to that version, review it fully, add regression coverage and follow the current [contribution policy](https://docs.lizardbyte.dev/latest/developers/contributing.html#ai-usage) and [agent instructions](https://github.com/SunshineStream/Sunshine/blob/master/AGENTS.md). Do not copy private logs into a report.
