# Suncat for Mac · 0.1.0 developer preview

Suncat is a separate Apple silicon streaming client. It uses [Moonlight Qt 6.2.0](https://github.com/moonlight-stream/moonlight-qt/tree/de2467e433821664cdd2224aad8c89a625be1ad9) and Moonlight's streaming library, with a Suncat connection screen, pairing UI, library, quality controls and macOS login Keychain storage. Your existing Moonlight installation and its pairing remain available.

This is a source preview. The build scripts do not install development tools, change system security or replace any app. The application is locally signed for development. There is no Developer ID signature or Apple notarization. Keep Gatekeeper enabled. For everyday use while testing, keep the stable [Moonlight client](https://github.com/moonlight-stream/moonlight-qt/releases).

[Source ZIP](https://raw.githubusercontent.com/szaneer/Suncat/818e52105338e450ed0e9e13c3f305dde50276e4/macos-source/0.1.0/Suncat-Mac-0.1.0-source.zip) · [Checksums](https://github.com/szaneer/Suncat/blob/818e52105338e450ed0e9e13c3f305dde50276e4/macos-source/0.1.0/SHA256SUMS) · [Watch setup](https://raw.githubusercontent.com/szaneer/Suncat/suncat-mac/suncat/screens/mac-preview.mp4) · [Transcript](https://github.com/szaneer/Suncat/blob/suncat-mac/suncat/screens/mac-preview.vtt) · [Windows host](https://github.com/szaneer/Suncat/tree/suncat/suncat)

The video shows the actual Qt interface on an isolated Linux desktop. It connects to a local test host and hides the one-time code. Use the address on **Pair device** on your gaming PC. The loopback address in the test is only for the lab.

## Build on an Apple silicon Mac

Download the source ZIP above or use the `suncat/macos` folder from this branch. If you have the ZIP, use `shasum -a 256 Suncat-Mac-0.1.0-source.zip` and compare it with the checksum before extracting.

1. Use a native arm64 Terminal, a current macOS release supported by your Qt version, Apple's developer tools and macOS SDK, Python 3.9 or newer, and Git. Install Qt for macOS with Qt Quick, Quick Controls, SVG, qmake and macdeployqt. The preferred version is 6.11.2 in ~/Qt/6.11.2/macos. The project requires at least macOS 13 and the installed Qt release may need a newer OS.
2. From this folder, run `bash Build-Suncat.command`. For another Qt 6.8–6.11 installation, use `bash Build-Suncat.command --qmake /path/to/macos/bin/qmake`. This creates a fresh build under ~/Library/Caches/io.github.szaneer.Suncat. The upstream build expects a path without spaces. Use `--work-parent` to choose another private build directory.
3. Finder reveals Suncat.app after the arm64 and signature checks pass. Copy the app to your own Applications folder before clearing the cache. Only allow access to the local network and the Suncat pairing item for an app you built and trust. A new development build may trigger Keychain approval again. The client stops on a denied Keychain read.

Keep a working remote connection available while testing a new client. Suncat does not require a separate copy of Moonlight to play. The optional Pair-Suncat.command helper is only for people using their **existing** Moonlight.app.

## Connect

- Start the Windows host in streaming mode. In **Pair device**, find its own private IPv4 address. On Tailscale use the gaming PC's address, even when another device is the exit node.
- Enter the address in Suncat. It uses port **48189** by default. For standard Sunshine, append **:47989**. Dashboard links and public addresses are rejected in the form. **48190** is for local administration only.
- Choose **Pair device**. Confirm the request on Windows, verify the device and enter the four digits from this Mac. Select the PC to open the library. Every client has its own identity. Suncat does not import Moonlight credentials. Hide the code when sharing a screen. Hiding it leaves the request pending, and **Show pairing code** reopens it.
- To end the stream without closing a game, use **Control + Option + Shift + Q**. Check local input, audio, fast motion and reconnect before relying on an unattended PC.

The client stores a private identity in your login Keychain and a separate local preferences file for devices, pinned server certificates and quality settings. Automatic network discovery, public connectivity tests and background update checks are off by default. Discovery information alone is unauthenticated. Approve only an expected request on a trusted LAN or private tunnel. A changed certificate requires verifying the host and adding it again. Remove access from the host's Devices list when retiring a Mac. Keep addresses, logs and credentials private.

## Wake the PC

Choose **Wake PC** from the computers screen. Use the physical Ethernet adapter’s MAC address. Suncat forgets this entry when the sheet closes. Configure the PC for wake on magic packet and try it from home before relying on remote access.

- **At home** sends a magic packet on the local network. Guest Wi-Fi and isolated networks can block broadcasts.
- **Over Tailscale** checks the local Tailscale command for online computers you own. Choose an awake sender connected to the same home LAN as the sleeping PC. You can use a compatible exit node without routing traffic through it. Tagged or shared devices are excluded. A sender can be listed even if its Tailscale version or permissions prevent wake.
- Choose **Send wake packet**. The remote option rechecks the sender and uses its Tailscale peer API. Acknowledgement means the sender reported sending the packet. Wait for **Ready** before opening the library. A sleeping PC can wake with Suncat stopped, in which case you still need a way to sign in and start the host.

## Quality and timing

Use the resolution control in the toolbar. A preset sets an initial HEVC bitrate. You can adjust it before saving. Changes apply to the next stream.

| Starting point | Request | Video rate |
| --- | --- | ---: |
| Remote play | 1920 × 1080 at 60 fps | 18 Mbps |
| More detail | 2560 × 1440 at 60 fps | 24 Mbps |
| Large display | 3840 × 2160 at 60 fps | 32 Mbps |
| Fast motion | 1920 × 1080 at 120 fps | 28 Mbps |

Leave network headroom for error correction and sound. **Low latency** disables V-Sync and frame pacing. Turn it off if tearing is distracting. **Statistics** shows the negotiated session and performance. Set up the Windows source at the desired resolution and refresh rate before judging video quality. A 32 Hz Remote Desktop source can produce about 32 distinct frames per second even when the client requests 60. A 10-bit HEVC stream can carry SDR. For HDR check the Windows HDR display, the game's content, the stream's HDR color coding, the decoder and the Mac's active display. Confirm HDR and 120 Hz separately.

## Reproduce and review

`build_client.py` exports committed Git objects for six pinned revisions into a new directory, checks and applies client.patch, adds the files under client, and verifies the byte length and SHA-256 of the upstream [v19 macOS dependencies](https://github.com/moonlight-stream/moonlight-qt-deps/releases/tag/v19) before extraction. It never modifies a source checkout. No keys or credentials are required.

- Run `python3 build_client.py --prepare-only` for a source and dependency check on macOS or Linux. To reuse local inputs, pass `--source /path/to/recursive/moonlight-qt --archive /path/to/macOS-universal.zip`.
- Run `python3 test_build.py`, `node --test test-endpoint.cjs` and `bash test-pair.sh` for offline tests. On a Linux machine with a C++17 compiler, pkg-config, Qt 6 Core, Network and moc, run `bash test-wake.sh` to exercise sender selection, validation, packet formatting, bounded replies and offline failures without sending a packet.
- The Linux Qt build paired with a disposable Sunshine instance, opened the library, and passed encrypted HEVC and H.264 streaming tests with moving images, a test tone and mouse input. Software rendering in this lab cannot predict Mac performance. The Apple silicon bundle, Keychain, VideoToolbox, local-network access, Retina rendering, controller handling and HDR still need a Mac test.
- The icon and banner are included. To regenerate the icon from the Suncat artwork in a full checkout, see artwork.py.

## License and attribution

This modified client is distributed under the [GNU General Public License v3](LICENSE). See [Moonlight Qt's license](https://github.com/moonlight-stream/moonlight-qt/blob/de2467e433821664cdd2224aad8c89a625be1ad9/LICENSE) and the original notices and licenses in the source and dependency projects. Suncat is an independent fork. The modifications are published on [suncat-mac](https://github.com/szaneer/Suncat/tree/suncat-mac/suncat/macos). Before distributing a compiled bundle, review and provide the required corresponding sources, licenses and third-party notices for the exact libraries included.
