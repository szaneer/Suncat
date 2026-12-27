# Suncat verification

Run commands from the repository root in a development checkout. Use separate, disposable test identities and displays. Never copy real PC settings, PINs, passwords, logs or controller data into a test. None of these commands should target an existing gaming host.

## Optional Windows companion

The [Suncat Session tests](../session/README.md#build-and-test) cover console eligibility, display identity, advertised and current modes, controller sampling, vendor download validation, x64 native argument layouts and kit verification. The separate installer and migration suites below still test the original 0.2.2 launcher. A live Windows console, driver and streaming test remains necessary.

## Changes in 0.2.2

WebView2 reports an unsuccessful navigation during an HTTP Basic challenge, before it presents the credential dialog. See Microsoft's [WebErrorStatus](https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2weberrorstatus) and [BasicAuthenticationRequested](https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2.basicauthenticationrequested) documentation.

The launcher tests exercise the intermediate 401 and SDK status, repeated challenges, interrupted loads, blocked origins and schemes, retry and successful sign-in. The native form fixture checks focus, layout and the retry button with a substitute browser. Neither test runs the Windows WebView2 Runtime.

On Windows, use a disposable local account on the test host and open the dashboard from a fresh launcher process. Check that a native prompt appears and the dashboard stays open. Cancel it, choose **Sign in again** and sign in. The retry bar should disappear, Overview should load and closing and reopening the private window should work. Also try opening the pairing view from the tray. A different certificate, a foreign process listening on the same port or an external redirect must still be blocked. Never capture the login or a pairing code in test artifacts.

## Changes in 0.2.1

The dashboard tests use synthetic active and ended Windows sessions. They distinguish 10-bit SDR from HDR, compare 32 Hz and fractional refresh rates with desired modes, exclude encoder probes and track individual gamepad errors. Switching comparison targets must not send a configuration write. Check the small-screen layouts and the separate gamepad installation and connection messages.

### Checking the signed 0.2.2 update

Use each previous updater as a compatibility fixture and pass the new record and executable separately. Run inside the isolated Linux test container. The test verifies both releases, loads only the exact pinned 0.2.0 or 0.2.1 assembly and invokes its updater in a fresh temporary folder. It substitutes a local review and launch recorder. Neither executable's application entry point runs. Windows Attachment Services and SmartScreen still need a Windows test.

    mono Suncat.Tests.exe --upgrade-from-original 0.2.0/Suncat.exe 0.2.2/manifest.txt 0.2.2/Suncat.exe
    mono Suncat.Tests.exe --upgrade-from-original 0.2.1/Suncat.exe 0.2.2/manifest.txt 0.2.2/Suncat.exe

For the [two screens in the upgrade guide](../windows/Updates.md#after-the-first-upgrade), run the same commands with `xvfb-run -a mono` and replace `--upgrade-from-original` with `--upgrade-preview`. Use an isolated container with its own Xvfb. This opens the pinned older launcher's actual Windows Forms update panel under Mono. It checks the offered version, disabled repair while running, disabled duplicate download and restart guidance around the same offline staging test. The resulting PNG files contain only test UI. Windows Attachment Services, network transfer, launch and WebView2 are outside that fixture.

### Moving an existing 0.1.2 profile

[WindowsMigration.cs](WindowsMigration.cs) is a standalone regression check for this upgrade. Use the original launchers matching [SHA256SUMS](../SHA256SUMS) and the official Sunshine 2026.914.233613 lite ZIP. Inside an unprivileged Linux Mono container started with `--network none`, run the following from a disposable build directory.

```sh
mcs -warnaserror -out:CheckMigration.exe WindowsMigration.cs
mono CheckMigration.exe Suncat-0.1.2.exe Suncat-0.2.0.exe Suncat-0.2.1.exe Suncat-0.2.2.exe Sunshine-Windows-AMD64-lite.zip
```

The test hashes each launcher before loading its package code. It installs the pinned host archive into a new temporary directory, adds a synthetic account with three device records and exercises upgrades, repeat launches and rollback. It compares all credential and configuration files, host binary, application list and saved network options. It checks that the expected dashboard returns and setup stays complete. It never starts Sunshine or opens a real Windows profile. Windows protection, WebView2, prompts, network rules, display capture and live reconnection need separate tests on Windows.

## Changes in 0.2.0

Tests cover the signed manifest and disabled update check, failed downloads, Windows policy rejection, tampered records and images, upgrade while busy, startup rollback, loss of a public certificate, exact local origin checks, two Tailscale peers and restoration of distributed files while preserving private settings. The Python signer tests use ephemeral keys. See the [release guide](../windows/Updates.md). Run the [loopback TLS test](dashboard_tls.py) in the same isolated container as the test executable, with Python 3 and OpenSSL installed.

```sh
python3 suncat/tests/dashboard_tls.py cmake-build-suncat/Suncat.Tests.exe
```

The browser fixture exercises notification review, expiry, switching requests, account handoff and the local-only dashboard. Test WebView2 on Windows 11 separately. Verify first signup, canceling and retrying a login, re-opening a minimized dashboard, notification selection with two simultaneous requests and sign-out on close. Verify that a mismatched certificate, a different process or an expired certificate prevents opening the page. Leave SmartScreen and Windows certificate validation enabled. Check installation, defer while streaming, repair after stopping, and a fresh launch after a failed trial on a disposable Windows profile.

## Dashboard and wake helpers

Use Node 24, a Python 3.11+ virtual environment, Chromium, Perl and Bash on Linux.

```sh
npm ci --ignore-scripts
npm run suncat:test
npm run suncat:build
python3 -m pip install playwright==1.62.0 cryptography
python3 -m playwright install chromium
SUNCAT_A11Y=1 python3 suncat/tests/ui.py
python3 suncat/walkthrough/build.py
python3 suncat/tests/guide_ui.py
python3 -m unittest discover -s suncat/tests -p 'test_*.py'
```

The playback test requires Chromium with H.264 support. It supplies the single guide document from memory with networking blocked, seeks using both chapter lists and transcripts, and plays through each automatic pause and both final frames.

The dashboard browser uses [sample Windows data](ui.py) and a local-only test transport. It checks onboarding, managed and unmanaged configuration, routes, pairing, devices, library, launcher downloads, session reports and layouts. The extra accessibility pass runs automated axe rules on selected views. This only covers a subset of accessibility requirements. The client packaging tests check the pinned manifest digest, isolated identity, resource selection, rejected revisions and patch rollback. The wake tests use synthetic peer data and mocked network calls. They cannot prove that a particular Ethernet adapter will wake.

## Launcher and network permissions

### Windows compatibility

Run `python3 suncat/build.py` before packaging. Both Microsoft csc and Mono mcs use `-noconfig`, `-nostdlib+` and explicit Microsoft reference assemblies for .NET Framework 4.8. The [build dependency list](../framework.py) includes the expected size and SHA-256 of each NuGet package. For offline compilation, populate `cmake-build-suncat/packages/` with the original files.

- [Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3](https://www.nuget.org/packages/Microsoft.NETFramework.ReferenceAssemblies.net48/1.0.3) supplies the eight reference assemblies.
- [Microsoft.Web.WebView2 1.0.3967.48](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.3967.48) supplies two managed adapters and a native loader. Windows provides the browser runtime.
- [Mono.Cecil 0.11.6](https://www.nuget.org/packages/Mono.Cecil/0.11.6) reads executable metadata during the build.

[FrameworkCheck](FrameworkCheck.cs) inspects the compiled launcher, checking assembly identities, types and member references against the Windows files. It also checks the optional installer test executable. This catches calls that would pass runtime tests on Mono alone. In 0.1.0 those included `TrimEnd(char)`, parameterless `TrimStart()` and `TrimEnd()`, and `Split(char, StringSplitOptions)`. None of these are available in .NET Framework 4.8. To inspect an older file without launching it on Linux, run `mono cmake-build-suncat/FrameworkCheck.exe path/to/old/Suncat.exe` after the build. Expect a nonzero exit code for 0.1.0.

The build records the checked EXE's SHA-256 in `cmake-build-suncat/Suncat.exe.net48.sha256`. Packaging checks those bytes again. This prevents accidentally packaging a stale executable. The local digest is not a signature. Neither the validator nor either NuGet package is distributed with the app.

To separate web rendering from an isolated compiler, run `python3 suncat/build.py --resources-only` on the rendering machine. Copy the `resources/` and `packages/` subdirectories of `cmake-build-suncat/` to the same location in an identical checkout. Run `python3 suncat/build.py --reuse-resources` there, optionally with `--test-archive`. Use the ordinary build whenever the dashboard or its dependencies change.

### Installation and networking

Use the [Windows build prerequisites](../README.md#build-from-source) or Mono with WinForms, Xvfb, libgdiplus and PowerShell on Linux. Obtain the unchanged [Sunshine Windows x64 lite archive](https://github.com/SunshineStream/Sunshine/releases/download/v2026.914.233613/Sunshine-Windows-AMD64-lite.zip). Its pinned SHA-256 is `233008e46f4c0e501a586cbfd6c4fd4a4c0d414a0b5fc7f13c070eb92ec3824b`. Use the original filename. Run the following after building the dashboard.

```sh
python3 suncat/build.py --test-archive /path/to/Sunshine-Windows-AMD64-lite.zip
pwsh -NoProfile -NonInteractive -File suncat/tests/WindowsChecks.ps1
xvfb-run -a -s '-screen 0 1600x1000x24' mono cmake-build-suncat/Suncat.Tests.exe --network-form
python3 suncat/pack.py
```

The installer tests use private temporary directories, check paths and integrity, simulate partial installs, exercise input validation and test the startup profiles. The PowerShell checks parse the read-only diagnostic and mock every network and firewall command in the generated fixture. The native form fixture runs on a disposable Linux display only. It drives the same controls against a fake provider. The packaged executable contains neither the fake provider nor the test entry point. See [Onboarding.cs](Onboarding.cs), [Checks.cs](Checks.cs) and [WindowsChecks.ps1](WindowsChecks.ps1).

With the two official [pinned MSI files](../windows/Networking.md#what-can-change-on-the-pc) available locally, verify their size and hash without starting Windows Installer.

```sh
mono cmake-build-suncat/Suncat.Tests.exe --msi /path/to/tailscale-setup-1.106.6-amd64.msi /path/to/wireguard-amd64-1.1.1.msi
```

These tests do not exercise WinVerifyTrust, prompts, VPN authentication, native adapters, real firewall rules or a real driver. Validate those on Windows with a local recovery path.

### Headless display regression

[PanelTests.cs](PanelTests.cs) runs with the installer suite. It supplies synthetic driver replies, Windows topology records and Sunshine display reports. Cases include two adapters with the same target number, mirrored sources, blank display labels, missing EDID, an inactive virtual panel, stale and partially written reports, conflicting identities, cancellation, one fresh enumeration and custom profile preservation. The form fixture checks that selecting the current screen only changes the selection.

The driver sends its OS adapter LUID and target ID in [VIRTUAL_DISPLAY_ADD_OUT](https://github.com/SudoMaker/SudoVDA/blob/a4b09fa2aa731a964d0cb5d139cb1e6240e4da12/Common/Include/sudovda-ioctl.h). SudoVDA uses the first 32 bits of the requested monitor GUID for the EDID serial. The pinned [Sunshine display library](https://github.com/LizardByte/libdisplaydevice/tree/6e9722f89103320c948dc1199066c9e17a69e88a) exposes parsed EDID in the device report. The launcher takes the matched Sunshine device ID for the capture profile. It never treats the driver's container GUID as Sunshine's ID.

To check the packet offsets and sizes in [DisplayLayout.cpp](DisplayLayout.cpp), compile it against the Windows x64 headers and the SudoVDA header linked above. For example, use an x64 MinGW cross compiler on Linux with the SudoVDA tree at `../SudoVDA`.

```sh
mkdir -p cmake-build-suncat
x86_64-w64-mingw32-g++ -std=c++17 -I../SudoVDA/Common/Include -c suncat/tests/DisplayLayout.cpp -o cmake-build-suncat/DisplayLayout.obj
```

The same file checks the Session companion against the Windows SDK. It covers the input and output records of the display configuration APIs, nonpersistent flags, active HDR reporting, hardware and bus detection, WTS fields and XInput button offsets. The Windows 11 color checks require current headers. To exercise those checks with the MinGW headers bundled in Zig 0.14.1, use the following command.

```sh
zig c++ -target x86_64-windows-gnu -std=c++17 -DNTDDI_VERSION=0x0A00000F -Wall -Wextra -Werror -I../SudoVDA/Common/Include -c suncat/tests/DisplayLayout.cpp -o cmake-build-suncat/DisplayLayout.win11.obj
```

This compile-only test needs no installed Windows driver. The separate [Session interop tests](../session/README.md#build-and-test) exercise the managed code with synthetic data.

On a Windows 11 test PC with a compatible SudoVDA driver, use the main console and keep a second way back in. Confirm setup with a regular screen, then try headless mode. Check the returned image with a harmless test window on the virtual screen. Verify that no other display is streamed, the original screen is restored on disconnect and the virtual monitor disappears when the host stops. Repeat after sleep. If the Windows session cannot see local displays, report just the error code in [Headless mode](../README.md#headless-mode).

## Actual Sunshine and Moonlight media test

The [test image](lab/Dockerfile) uses the pinned Debian x86-64 Sunshine release and Moonlight Qt 6.2.0 AppImage. Build with recent Docker and BuildKit. Downloads happen at build time. Use a fresh container with **no network**, port publishing, host mounts, device access or extra privileges. Docker can still copy the compiled dashboard to this container. The client and server communicate only through its own loopback.

```sh
docker build --target media -t suncat-media:local suncat/tests/lab
docker run --rm -d --network none --name suncat-lab \
  --env HOST_SCREEN=640x400 --env SCREEN=640x400 suncat-media:local
docker exec suncat-lab bash -lc 'for i in {1..100}; do test -s .config/sunshine/credentials/cacert.pem && { : </dev/tcp/127.0.0.1/48190; } 2>/dev/null && exit 0; sleep .2; done; exit 1'
FIRST_RUN=1 python3 suncat/tests/live.py
docker exec suncat-lab bash -lc 'source ./env && python3 pair.py'
docker exec --env RESPONSE=1 suncat-lab bash check.sh 640x400 60 6000 H.264
docker exec --env RESPONSE=1 suncat-lab bash check.sh 640x400 60 6000 HEVC
docker exec --env RESPONSE=1 suncat-lab bash check.sh 640x400 120 6000 H.264
docker exec --env RESPONSE=1 --env PACED=1 suncat-lab bash check.sh 640x400 60 6000 H.264
docker stop suncat-lab
```

The readiness probe waits for the disposable host to create a certificate and listen on loopback. Use this isolated rig only. Stop the test container when done, including after a failure. No open TCP port or inbound firewall exception is needed on your own machine.

[The browser test](live.py) checks the network mode before copying files, creates a temporary account, pairs a real client, alters and restores the game list, checks client-side visibility, confirms the client is refused while paused, restores access, revokes pairing, checks refusal again and verifies settings. A [loopback bridge](loopback_bridge.py) relays browser requests over Docker's standard streams. It verifies the TLS connection against the certificate in the test profile and checks the exact leaf before sending the synthetic login. Before pairing, it checks two unauthenticated requests followed by a signed-in request on both the dashboard and pairing URLs. Each path must return two HTTP 401 Basic challenges and then a 200 HTML response. This checks the server side of the login sequence. WebView2 event ordering and the native dialog still require Windows. [The next pairing](lab/pair.py) reuses the pinned loopback transport installed by the browser test. It waits for the Qt window and rechecks the same request before submitting the synthetic PIN. A changed, missing or ambiguous request stops the test. A separate client process checks access after pairing.

[The stream check](lab/check.sh) uses separate Xvfb displays and PulseAudio sinks. [Media validation](lab/validate.py) checks the decoded 1 kHz signal on the client sink, compares host and client images, checks motion and sends a pointer event back to the host. [Response measurement](lab/response.py) times a relative XTest event on the client, a change in the host pointer and a high-contrast patch returned by the streamed display. It uses one monotonic clock, varying inter-press intervals, four warmups, 64 measured transitions and nearest-rank P95. A timeout fails the trial. The X11 polls, host patch drawing and software renderer cost time. The test omits a real game, physical display, controller polling, scanout, WAN and VPN.

### Example measured software loop

These are individual runs with the installed Lab Flatpak, the stock Sunshine Linux host, encrypted video, both effects off, 640 × 400 on both displays, 6 Mbps and software encoding and decoding. The Flatpak ran on two isolated Xvfb displays in a fresh Linux network namespace. The Docker commands above exercise the same test with the stock AppImage. Pacing was off except for the marked run. The host and client shared a virtual machine with four CPU cores of quota.

| Codec | Requested fps | Rendered fps | Input to returned pixel, median | P95 |
| --- | ---: | ---: | ---: | ---: |
| H.264 | 60 | 58.88 | 32.09 ms | 59.37 ms |
| H.264 repeat | 60 | 56.86 | 26.28 ms | 124.03 ms |
| H.264 with pacing and V-sync | 60 | 59.20 | 28.85 ms | 60.32 ms |
| H.264 | 120 | 97.48 | 66.75 ms | 222.02 ms |
| H.264 repeat | 120 | 101.93 | 68.10 ms | 158.13 ms |
| HEVC | 60 | 56.58 | 114.50 ms | 200.05 ms |
| HEVC | 120 | 74.79 | 150.27 ms | 263.11 ms |

This software path was overloaded at 120 fps. The variation between repeats also rules out confident conclusions about small differences in settings. These runs establish a working return path and illustrate why real display and device measurements matter. Do not use the numbers to predict hardware decoding or an intercity connection.

## Controller, timing and reconstruction

For deterministic camera experiments and the [offline browser lab](../experiments/README.md), use a C++17 compiler and the earlier browser environment. Keep assertions enabled.

```sh
mkdir -p cmake-build-suncat
g++ -std=c++17 -Wall -Wextra -Werror -O2 suncat/experiments/turn_bench.cpp -o cmake-build-suncat/turn_bench
g++ -std=c++17 -Wall -Wextra -Werror -O3 -pthread suncat/experiments/response_bench.cpp -o cmake-build-suncat/response_bench
cmake-build-suncat/turn_bench basic
cmake-build-suncat/turn_bench gentle
cmake-build-suncat/turn_bench tuned
cmake-build-suncat/response_bench
python3 suncat/experiments/lab/build.py
python3 suncat/tests/lab_ui.py
```

The browser test blocks external loads, compares 33 camera cases to native C++, checks the slow-motion calculator and input handling, tests both color schemes, several screen sizes and a WebGL-free fallback. The synthetic camera model intentionally includes bad calibration. A turn can look worse. Use the real measurement target for a separate comparison.

To reproduce the model and fixture, use NumPy, SciPy and FFmpeg with libx264 and libx265. The reference run used NumPy 2.3.5 and SciPy 1.17.0. Changes to codecs, numerical libraries or hardware can affect the trained coefficients. Write the newly trained shader outside the source tree for comparison.

```sh
OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1 python3 suncat/experiments/train_upscale.py \
  --output cmake-build-suncat/trained.glsl --fixtures cmake-build-suncat/signals
cmp suncat/experiments/upscale.glsl cmake-build-suncat/trained.glsl
```

To check a renderer on a Vulkan-capable Linux test machine with libplacebo 7.349 or later, generate the headers for a [Flatpak build](../experiments/README.md#build-the-client) first. The renderer test uses the exact shader code and offscreen readback. It also checks stale inputs, trigger hold, GPU timing, automatic fallback and incompatible surfaces.

```sh
python3 suncat/experiments/flatpak.py cmake-build-test-plan
g++ -std=c++17 -Wall -Wextra -Werror -O2 -Icmake-build-test-plan \
  suncat/experiments/render_test.cpp $(pkg-config --cflags --libs libplacebo) -o cmake-build-suncat/render_test
SUNCAT_VIEW=1 SUNCAT_UPSCALE=1 cmake-build-suncat/render_test \
  cmake-build-suncat/signals/input.luma cmake-build-suncat/signals/output.luma
```

### Streamed right-stick check

This is a separate disposable client with a virtual SDL gamepad. It must never be distributed as the product. Prepare a fresh patched Moonlight checkout using [apply.py](../experiments/apply.py) and the instructions for native development. Stop any previous test container. The development image includes native compilation dependencies. It takes significantly more disk space than the media image.

```sh
docker build --target development -t suncat-development:local suncat/tests/lab
docker run --rm -d --network none --name suncat-lab \
  --env HOST_SCREEN=640x400 --env SCREEN=1280x800 suncat-development:local
docker exec suncat-lab bash -lc 'for i in {1..100}; do test -s .config/sunshine/credentials/cacert.pem && { : </dev/tcp/127.0.0.1/48190; } 2>/dev/null && exit 0; sleep .2; done; exit 1'
FIRST_RUN=1 python3 suncat/tests/live.py
docker exec suncat-lab bash -lc 'source ./env && python3 pair.py && mkdir qt'
tar -C cmake-build-moonlight-source --exclude=.git -cf - . | docker exec -i -w /home/tester/qt suncat-lab tar -xf -
docker exec suncat-lab bash -lc 'python3 attach_fixture.py && mkdir cmake-build-moon && cd cmake-build-moon && qmake6 ../qt/moonlight-qt.pro && make -j3 release'
docker exec --env TEST_PAD=1 --env TEST_VULKAN=1 --env CLIENT=./cmake-build-moon/app/moonlight \
  --env SUNCAT_VIEW=1 --env SUNCAT_AUTO_AGE=1 --env SUNCAT_TURN_DPS=96 --env SUNCAT_SMOOTH_MS=16 \
  --env SUNCAT_BUDGET_US=0 suncat-lab bash check.sh 640x400 60 6000 H.264
docker exec --env TEST_PAD=1 --env TEST_VULKAN=1 --env CLIENT=./cmake-build-moon/app/moonlight \
  --env SUNCAT_VIEW=1 --env SUNCAT_AGE_MS=76 --env SUNCAT_TURN_DPS=96 --env SUNCAT_SMOOTH_MS=16 \
  --env SUNCAT_BUDGET_US=0 suncat-lab bash check.sh 640x400 60 6000 HEVC
docker stop suncat-lab
```

The test disables the GPU time guard to make the movement visible to software Vulkan even when slow. Leave the guard enabled for play. [The readback](lab/turn_readback.py) requires stable color bars before and after the momentary key, and measurable motion while held. Automatic timing needs valid host processing and RTT observations. A host that omits the timing field will correctly produce zero automatic shifts and fail the positive-motion fixture. Use a fixed estimate for that case. The virtual controller verifies the client input path, without requiring a Windows gamepad emulation driver.

## Checks that still need hardware

- On Windows 11 x64, verify the package, dashboard login, restricted inbound rules and uninstall steps. Confirm a second device cannot administer the host.
- On private Ethernet, run a stock 800p60 stream. Verify the NVIDIA hardware encoder, hardware decoder, both audio channels, gamepad and reconnection after sleep.
- From a second network, verify the approved Tailscale or WireGuard address and actual stream. Check that the setup survives a changed address only after review. Test the wake helper using the awake LAN peer.
- Before disconnecting the real monitor, verify a compatible virtual display can be created, captured, restored and removed. Test HDR with the intended TV and dock. Try 1080p120 and 4K60 separately.
- Compare at least two runs per setting. Check the slow-motion target, stream report, route, game performance, thermals and audio over a full session. A positive fixture result does not prove remote play will work unattended.
