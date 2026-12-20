# @file
# @brief Build the disposable X11, PulseAudio, Sunshine and Moonlight integration fixture.
# Build with suncat/tests/lab as context. Always run with --network none.
FROM debian:trixie-slim AS base
RUN apt-get update && DEBIAN_FRONTEND=noninteractive apt-get install --no-install-recommends --no-remove -y \
    xvfb xauth xdotool x11-apps x11-utils dbus-x11 pulseaudio pulseaudio-utils libminiupnpc18 \
    libgl1 libegl1 libgl1-mesa-dri libxcb-cursor0 libxkbcommon-x11-0 libxrandr2 libxcomposite1 \
    libxi6 libxtst6 libxdamage1 libxfixes3 libxrender1 libxcb-xfixes0 libxss1 libxv1 libxcursor1 libxkbcommon0 \
    libdrm2 libgbm1 libevdev2 libnuma1 libopus0 libpulse0 libva2 libva-drm2 libwayland-client0 libcurl4t64 \
    libcap2 libssl3t64 libqt6core6t64 libqt6gui6 libqt6widgets6 libqt6svg6 libpipewire-0.3-0t64 libvulkan1 \
    libasound2t64 libnotify4 libgtk-3-0t64 libjack-jackd2-0 libfontconfig1 fonts-dejavu-core \
    python3 python3-requests python3-pil python3-numpy curl ca-certificates ffmpeg tini

FROM scratch AS downloads
ADD --checksum=sha256:a86f858cbae57f60ecebd445402ee0295c1c057b857bd45d44c2ea2d255cbbfb \
    https://github.com/SunshineStream/Sunshine/releases/download/v2026.914.233613/sunshine_2026.914.233613-1%2Bdebiantrixie_amd64.deb /tmp/host.deb
ADD --chmod=755 --checksum=sha256:787b0dcbd42ae90620e76fb8d77d7c441ba6473a91c2d7fc3a0fc2466f992437 \
    https://github.com/moonlight-stream/moonlight-qt/releases/download/v6.2.0/Moonlight-6.2.0-x86_64.AppImage /home/tester/moonlight

FROM base AS media
RUN --mount=type=bind,from=downloads,source=/,target=/downloads \
    --mount=type=bind,source=.,target=/fixture \
    DEBIAN_FRONTEND=noninteractive apt-get install --no-install-recommends --no-remove -y libgpg-error0 && \
    useradd --create-home --uid 1000 tester && \
    dpkg-deb -x /downloads/tmp/host.deb / && \
    cd /home/tester && \
    install -m 755 /downloads/home/tester/moonlight ./moonlight && \
    install -m 644 -o tester -g tester /fixture/*.py /fixture/*.sh /fixture/*.hpp . && \
    runuser -u tester -- ./moonlight --appimage-extract > /dev/null && \
    runuser -u tester -- xvfb-run -a ./squashfs-root/AppRun --version 2>&1 | grep -F 'Moonlight 6.2.0'
USER tester
WORKDIR /home/tester
ENTRYPOINT ["/usr/bin/tini", "--"]
CMD ["bash", "bootstrap.sh"]

FROM media AS development
USER root
RUN apt-get update && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-remove --no-install-recommends \
    build-essential pkg-config git cmake ninja-build libegl1-mesa-dev libgl1-mesa-dev libopus-dev \
    libsdl2-dev libsdl2-ttf-dev libssl-dev libavcodec-dev libavformat-dev libswscale-dev libva-dev libvdpau-dev \
    libxkbcommon-dev wayland-protocols libdrm-dev qt6-base-dev qt6-declarative-dev libqt6svg6-dev qt6-wayland \
    qml6-module-qtquick-controls qml6-module-qtquick-templates qml6-module-qtquick-layouts qml6-module-qtqml-workerscript \
    qml6-module-qtquick-window qml6-module-qtquick qml6-module-qtquick-dialogs libplacebo-dev libvulkan-dev \
    mesa-vulkan-drivers vulkan-tools glslang-tools libqt6multimedia6 libqt6network6 qt6-tools-dev-tools \
    python3-opencv
USER tester
ENV XDG_RUNTIME_DIR=/home/tester/run
