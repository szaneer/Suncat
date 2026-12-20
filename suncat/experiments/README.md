# Suncat Lab

Start with regular [Moonlight](https://flathub.org/apps/com.moonlight_stream.Moonlight) and the [Windows host](../README.md). Then use the **offline lab** to compare ideas or measure your actual setup. The separate **Suncat Lab Flatpak** lets you try two experimental effects in a real stream. Both are off by default.

The gaming PC remains responsible for every game action. A local estimate can move an image during a turn. The result of a shot, collision or button press still needs the round trip.

![Offline camera comparison showing a synthetic scene](../screens/lab.png)

## Get the latency down first

1. Verify the handheld at 1280 × 800, 60 fps, SDR. Use hardware decoding. At home use the LAN address. Away use the PC's private [Tailscale address](../windows/Networking.md) and check that the path is direct. Run the [route helper](../wake/Readme.txt) at idle and again during play.
2. Start around 10 Mbps away. Aim for sustained frame delivery and a stable loaded round trip. Reduce bitrate first if the connection queues or drops packets. Set a stable game frame cap, leave GPU headroom, keep the laptop or dock powered and enable Game Mode on an external TV.
3. Choose **Deck shortcuts → Latency and reports**. Compare the same game with and without **Test lower display latency**. It turns off Moonlight V-sync and frame pacing for that launch. Back it out if pacing or tearing gets worse. Use **Save performance report** to see how many frames actually arrived, decoded and rendered. Test a complete 60 Hz run before changing to 120 Hz on an external display.
4. Keep the picture settings and route stable for each comparison. Compare 1080p120 and 4K60 individually. Rendering at 120 fps allows an 8.33 ms frame interval only when the whole pipeline keeps up. A higher requested rate can increase latency on an overloaded system. A native 4K HDR stream uses the normal client.

A straight 3,000 km fiber path at about 200,000 km/s already takes roughly 30 ms round trip. Real paths are longer and add switching, Wi-Fi, queueing, simulation, capture, encode, decode and display time. The examples below model plausible delays. Only measurements on your devices establish the cost of a particular route.

## Measure with a phone

Open `Suncat-Latency-Lab.html` locally in a modern browser. [Build it](#build-the-offline-lab) if needed. The single file includes the images, font, simulation, shader and trained coefficients. No web server, uploads or camera permissions are needed.

![Live button target and slow-motion frame counter](../screens/measure.png)

- **Measure** works with the stock client. Open the file on the host, stream Desktop, focus the target and confirm that the Deck's A button lights the ring. If you see no gamepad, check pairing, gamepad emulation and the Windows driver. You can also test Space or a mouse. Use the same input for both comparisons.
- Record the controller and the screen together, preferably at 240 fps or faster. Space presses at least a second apart. In the recording, subtract the frame index of the button press from the frame index of the first lighted ring. Use the same physical point in the button travel each time. For example, 17 frames at 240 fps is about 71 ms.
- Enter the differences as space-separated or comma-separated integers. Select the **capture** frame rate. Compare the two medians after at least five presses per run. A rough 95th percentile appears at 20 samples. Collect more for a stable estimate. A one-frame difference at 240 fps is about 4.17 ms. Camera quantization, rolling shutter and the choice of press frame limit precision. Browser scheduling and driver latency are included. Your game can have different timing.
- **Camera** compares a modeled turn with a delayed reference. Select a camera response, load an optional `route-*.txt` file, play the sweep or use the right stick. The report provides the median round trip. Jitter and game delay remain synthetic. An intentionally inverted camera shows how a mismatch can make things worse. **Test a flash** returns the same simulated event to both views.
- **Upscaling** compares brightness reconstruction on an original generated scene. Drag the divider, switch between bilinear, bicubic and reference, then zoom to inspect edges.

## Try a real stream on the Deck

Suncat Lab is an independent build of [Moonlight Qt 6.2.0](https://github.com/moonlight-stream/moonlight-qt/tree/de2467e433821664cdd2224aad8c89a625be1ad9). It keeps Moonlight's interface and protocol. The Linux x86-64 bundle uses a distinct ID and separate pairing. It needs Flatpak 1.15.6 or newer, the KDE 6.11 runtime and a supported Vulkan renderer for either effect. The bundle is unsigned. Verify the checksum from a trusted copy of this build, or [build it from source](#build-the-client). Install as your normal user. Review the requested permissions.

```sh
flatpak --version
sha256sum Suncat-Lab.flatpak
flatpak install --user --bundle ./Suncat-Lab.flatpak
flatpak info --user --show-permissions io.github.szaneer.SuncatLab
flatpak run io.github.szaneer.SuncatLab
```

1. Add the same PC address and port as in ordinary Moonlight. On the PC approve only this pairing and give it a distinct name. Verify an ordinary stream from the new app first.
2. In Suncat's Windows dashboard choose a Deck shortcut, pick SDR, then open **Suncat Lab**. Choose **Gentle** and **Use stream timing** for an initial horizontal turn test. Enable the performance report. A shortcut with either effect selected launches the Lab Flatpak. Leaving both off launches the regular Moonlight Flatpak.
3. [Transfer the shortcut](../README.md#pick-a-starting-point) privately to the Deck. In Steam Input, bind a rear button to a momentary F8 key. Hold it while moving the right stick in an open area in a single-player game. Both triggers suppress the effect. Release F8 to restore the original view. Avoid precise aiming, camera cuts, menus, inverted horizontal controls and competitive play. Stop if the scene pulls, bends, swims or feels uncomfortable.
4. If automatic timing skips every frame, use the fixed estimate instead. Start with the loaded round trip plus about 16 ms. Lower it if the camera jumps ahead. Enable **Direct** only after testing Gentle. The shortcut requests horizontal turns only. A Steam Input profile for the separate app can differ from your normal one.
5. Try **Learned 2× upscaling** on its own. Choose a 1920 × 1080 SDR stream, 8-bit 4:2:0 and a native external 3840 × 2160 output. Set the Steam shortcut to native resolution. A compositor that puts a 1080p window inside a 4K desktop prevents the required 2× render inside the client. Use the session report to confirm luma passes. Compare at the same stream bitrate and check the time measurements again.

The Flatpak requests networking, shared IPC, audio, display, graphics, input, screen saver control and a Gamescope socket. It does not request the whole home directory or all devices. See [the generated recipe inputs](flatpak.py) and the [original Flathub manifest](https://github.com/flathub/com.moonlight_stream.Moonlight/blob/5da6d15a704403ac4f295b0aa06c2f7f2c85e905/com.moonlight_stream.Moonlight.json). Regular Moonlight behavior, including update checks and controller mapping downloads, can still use the network. The local experiment code never uploads video, stick histories or measurements.

To return to standard playback, quit the Lab stream and launch ordinary Moonlight. Revoke the Lab pairing separately on the PC. The command `flatpak uninstall --user io.github.szaneer.SuncatLab` removes this client. Its per-app data may remain until you remove it explicitly.

## What the client does

### Turn preview

[The controller bridge](controller.hpp) records already-forwarded right-stick samples on controller zero. It never changes the state sent to the game. In view mode F8 is reserved locally. A 256-entry history models a dead zone, sensitivity and first-order camera smoothing. It integrates the motion likely missing from the displayed frame, fades stale samples and clears held state on focus loss, disconnect and session changes. Avoid holding the key across menus. A perfectly steady stick with no new samples eventually fades out.

[Frame timing](timing.hpp) matches a presentation timestamp with the decoder's local first-packet time, host processing time and control-channel RTT. It adds elapsed receive-to-render time and a small game-time allowance. Clocks on different machines are never subtracted. An estimate can still be wrong when the paths are asymmetric, a game stalls or reported timings are inaccurate. Missing, stale or implausible measurements suppress that frame's preview.

[The Vulkan shader](late_view.glsl) adjusts existing viewing rays. It caps the angle at 2.4° by default and displacement at 2.5% of each dimension. It protects the central reticle region and outer border. It cannot see newly revealed scenery or distinguish every HUD element from the world. Third-person camera translation and object motion can break the rotation model. No future frame is required.

### Single-frame reconstruction

![Comparison of conventional and learned 2× reconstruction](../screens/upscale.png)

[The training script](train_upscale.py) fits a 144-weight, 12-unit ReLU network from eight neighboring brightness differences. A single low-resolution compute pass predicts four residuals per input pixel. The result is bounded by nearby samples. Chroma stays on the existing rendering path. The hook requires a compatible unflipped, unpadded luma plane with exact 2× output on both axes. Both experiments skip HDR. No game assets, model downloads or frame history are required.

[The GPU guard](budget.hpp) reads asynchronous timestamps for the named passes. The soft limit is 2 ms at 60 fps and about 1.67 ms at 120 fps. It drops the effects after sustained overruns, severe slowdowns or missing timestamps. The fallback lasts until renderer recreation. A shader failure also disables the hooks. The guard covers the measured passes only. Decode, compositing, pipeline compilation and frame presentation still cost time.

### Reading a report

| Field | Interpretation |
| --- | --- |
| Shifts | Frames with a requested nonzero camera correction |
| Timed, skipped | Accepted and rejected automatic estimates while the hooks were enabled |
| Upscaling | The experiment was requested |
| Luma | Number of actual reconstruction dispatches |
| Bypass | The GPU time guard reverted to the ordinary path |

Zero shifts can also mean missing controller input, F8 not held, a trigger pressed or incompatible rendering. An absent report may mean a different backend was used or the process never shut down cleanly. Transfer numerical reports privately. Avoid sharing raw logs.

### Optional settings for developers

The [dashboard](../../src_assets/common/assets/web/suncat/Target.vue) generates bounded flags. For manual experiments add `--env=NAME=value` before the Flatpak ID. A flag is enabled only by `1`. The standard client does not read the Suncat flags.

| Option | Default | Meaning |
| --- | --- | --- |
| `PREFER_VULKAN` | off | Ask Moonlight for its Vulkan renderer |
| `SUNCAT_VIEW`, `SUNCAT_UPSCALE` | off | Enable the hold key or request exact 2× reconstruction |
| `SUNCAT_AUTO_AGE` | off | Estimate time per frame if fixed age is absent |
| `SUNCAT_AGE_MS` | 65 | Fixed 20–140 ms estimate. Setting this takes precedence over automatic timing |
| `SUNCAT_GAME_MS` | 12 | Assumed game delay for automatic timing, 0–60 ms |
| `SUNCAT_TURN_DPS`, `SUNCAT_PITCH_DPS` | 140, 100 | Turn speed at full stick, 0–360°/s. The dashboard disables pitch and uses 96°/s for Gentle |
| `SUNCAT_SMOOTH_MS` | 0 | First-order response, 0–60 ms. Gentle uses 16 |
| `SUNCAT_DEADZONE_PCT`, `SUNCAT_CURVE_PCT` | 14, 145 | Dead zone 0–50% and exponent 0.60–3.00 expressed in hundredths |
| `SUNCAT_FOV`, `SUNCAT_CAP_TENTHS` | 90, 24 | Horizontal field of view 55–120° and maximum shift 0.1–3° in tenths |
| `SUNCAT_INVERT_Y` | off | Match an inverted vertical axis |
| `SUNCAT_BUDGET_US` | automatic | GPU limit in µs, up to 10,000. Zero disables protection for isolated testing only |

## Evidence and limits

The [test guide](../tests/README.md) describes how to reproduce the checks. The results below are development measurements on CPU-generated inputs. Neither the network between two homes nor a real game on a Deck was measured.

[The randomized model](response_bench.cpp) ran 384 independent 16-second sessions at 60 or 120 fps with 40–100 ms RTT, 5–34 ms of game delay and variable controls, camera motion and jitter. The metric is absolute horizontal angular error at 70% of the screen width. Each session contributes equally to the mean reduction. The last column counts only corrected frames whose error grew by more than 0.05°. Results span 498,085 frames per mode.

| Camera model | Mean error reduction | Corrected frames worse |
| --- | ---: | ---: |
| Direct, fixed 65 ms | 32.3% | 14.5% |
| Direct, RTT + 16 ms | 34.9% | 13.9% |
| Direct, estimated | 36.4% | 13.6% |
| Gentle, RTT + 16 ms | 37.3% | 5.3% |
| Gentle, estimated | 38.9% | 5.5% |

Even an improvement in the mean can feel bad during reversals. In a [separate deliberately inverted test](turn_bench.cpp) at 60 ms RTT and 60 fps, Direct raised mean error by about 50%. These figures describe a simulated view. They do not predict milliseconds saved, player accuracy or comfort.

The upscaler was trained on 48 synthetic charts. On 16 held-out charts at 384 × 224, downsampled by area to 192 × 112 before encoding, the results below are luma PSNR in dB. Higher is better. Compression, frame size and the synthetic content matter. Test text, foliage and moving edges in real games.

| Input | Bilinear | Bicubic | Learned |
| --- | ---: | ---: | ---: |
| Raw | 34.24 | 35.73 | 36.79 |
| H.264 QP 24 | 33.76 | 35.06 | 35.90 |
| HEVC QP 26 | 32.72 | 33.71 | 34.32 |
| HEVC QP 36 | 29.94 | 30.25 | 30.39 |

A software Vulkan readback matched the learned CPU reference to about 0.014 mean absolute 8-bit levels on the fixture. In the installed Flatpak, the software GPU took too long and automatically stopped the luma pass after seven dispatches. GPU frame cost and perceived quality remain unverified on Deck hardware.

## Build the offline lab

Use the pinned JavaScript dependencies from the host checkout, Python 3.11+ and a modern browser. From the repository root run

```sh
npm ci --ignore-scripts
python3 suncat/experiments/lab/build.py
```

Open `cmake-build-suncat/Suncat-Latency-Lab.html`. The generator embeds the shader's actual weights, a synthetic scene, the application script, the font and its license. The page restricts script and style sources by digest and disables network connections.

## Build the client

On an x86-64 Linux development machine with Flathub already configured, use Flatpak 1.15.6 or newer, flatpak-builder and the KDE 6.11 SDK. Allow space for the SDK, pinned dependencies, source and build cache. From the repository root run

```sh
flatpak install --user flathub org.kde.Platform//6.11 org.kde.Sdk//6.11
python3 suncat/experiments/flatpak.py cmake-build-suncat-plan
flatpak-builder --arch=x86_64 --user --sandbox --disable-rofiles-fuse --jobs=3 \
  --state-dir=cmake-build-state --repo=cmake-build-repo cmake-build-client \
  cmake-build-suncat-plan/io.github.szaneer.SuncatLab.json
flatpak build-bundle --runtime-repo=https://dl.flathub.org/repo/flathub.flatpakrepo \
  cmake-build-repo Suncat-Lab.flatpak io.github.szaneer.SuncatLab master
```

The source archive for a distributed Lab build includes the local recipe, pristine module sources, patch, generated headers and generators. Follow its `README.txt` for a build with those sources. Keep the toolchain and runtime versions in mind when comparing outputs.

For native development, start with a separate clean [Moonlight checkout](https://github.com/moonlight-stream/moonlight-qt/tree/de2467e433821664cdd2224aad8c89a625be1ad9) with submodules. The script checks the revision and refuses local changes. Build with libplacebo 7.349 or newer, FFmpeg 6.1 or newer and the upstream Linux dependencies. A native build can share normal Moonlight preferences. Use a disposable environment.

```sh
git clone --branch v6.2.0 --recursive https://github.com/moonlight-stream/moonlight-qt.git cmake-build-moonlight-source
python3 suncat/experiments/apply.py cmake-build-moonlight-source
mkdir cmake-build-moonlight
cd cmake-build-moonlight
qmake6 ../cmake-build-moonlight-source/moonlight-qt.pro
make -j3 release
```

### Research background

[NVIDIA Frame Warp](https://www.nvidia.com/en-us/geforce/news/reflex-2-even-lower-latency-gameplay-with-frame-warp/) describes updating a camera late with engine information. [Outatime](https://www.microsoft.com/en-us/research/publication/outatime-using-speculation-to-enable-low-latency-continuous-interaction-for-mobile-cloud-gaming/) explores speculative server rendering and its costs. Here the client has only the decoded image and its own input history. [RAISR](https://research.google/blog/enhance-raisr-sharp-images-with-machine-learning/) and [efficient subpixel reconstruction](https://arxiv.org/abs/1609.05158) illustrate other approaches to image reconstruction. All Suncat test charts and weights were generated locally.

Independent GPLv3 work with substantial AI assistance. See the [contribution notes](../README.md#verification-and-contributions). The experimental client is separate from the Sunshine host and has no upstream endorsement.
