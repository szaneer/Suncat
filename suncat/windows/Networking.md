# Private streaming

Use your LAN for a local stream. For travel, **Tailscale** is the easiest first choice when both devices can join the same account. **WireGuard** is available when you already have a tunnel and separate profiles. You can enable both. Moonlight uses the PC address you enter for that connection.

[Watch setup with Tailscale](../screens/onboarding.mp4) · [Watch WireGuard setup](../screens/wireguard.mp4)

The clips use the real form and web components, a **simulated** Windows backend, and sample devices. They skip Windows prompts, VPN sign-in, tunnel configuration and the browser’s certificate warning. See [the test fixture](../tests/Onboarding.cs).

<img src="../screens/network.png" alt="Sample Network options with a Steam Deck explicitly selected on Tailscale" width="475">

## Start in Suncat

1. Open **Network options** on the gaming PC. Home streaming is an independent choice for a trusted, private Ethernet subnet. Leave any network you don’t want off.
2. Choose **Tailscale** or **WireGuard**. Suncat detects the standard desktop install. If needed, choose **Install** to download the official Windows x64 MSI. Check the publisher and complete Windows Installer. If you already have a custom installation, open it directly and refresh.
3. Complete the relevant steps below. Review the exact device and address. **Use these settings** stages your choices for **Install and start**. With an installed host, **Apply changes** requests Windows approval immediately.
4. Open the local dashboard and select **Pair device**. In Moonlight on the Deck, choose **Add PC**. Enter the **gaming PC’s** address for your chosen connection, including `:48189`. Enter the displayed PIN in Suncat only if you initiated the request. Confirm the request’s origin before granting desktop access.
5. If you configured a network while the dashboard was open, reload it for updated address hints. Check the current PC address in Network options if a tunnel reconnects or changes IP. Reapply changes when an address changes. Refreshing alone never adds a rule.

### Tailscale

- [Set up the Windows app](https://tailscale.com/kb/1022/install-windows) from Suncat. Sign in through the Tailscale system tray menu and your identity provider. Set up [Tailscale on Steam Deck](https://tailscale.com/blog/steam-deck) separately. Use the same personal account for the simplest picker.
- Choose **Refresh** and turn on **Allow one Tailscale device**. Choose your own Deck and check its exact Tailscale IPv4. You can also enter it manually. No device is preapproved. The firewall permission for the Deck uses its address. The PC address shown above it is the one to add in Moonlight.
- The list filters to untagged, same-account devices from the local CLI. Shared, expired and unrelated devices are omitted. A device name is only a hint. The IP, your tailnet’s access policy and the separate Moonlight pairing all matter.
- With Suncat installed, choose a listed online device and click **Test route**. Suncat rechecks the selection and runs eight ordinary Tailscale pings. It drops three initial probes for path negotiation, then shows the route, median and peak round trips, and replies out of five. A direct route avoids the extra relay hop. A mixed result means the path changed. A few pings cannot measure stream throughput or input-to-display delay. For a longer comparison, use the [Deck route helper](../wake/Readme.txt).
- Keep [Tailscale access controls](https://tailscale.com/kb/1018/acls) narrow. An exit node routes other Internet traffic. It is unnecessary for a connection between these two peers. See [connection types](https://tailscale.com/kb/1257/connection-types) and [remote wake](../wake/Readme.txt).

### WireGuard

- Each device needs its own working [WireGuard](https://www.wireguard.com/quickstart/) profile. A router, server or other peer must already provide reachable tunnel endpoints and appropriate routes. Avoid opening inbound game or dashboard ports. Tailscale is a simpler option without an existing tunnel.
- Open WireGuard from Suncat. Import each profile on its own device and activate both ends. Keep private keys with the VPN. Never send a profile to Suncat, an issue tracker, or another person.
- Choose **Refresh**, turn on **Allow one WireGuard device**, select the PC tunnel and enter the Deck’s private IPv4 **inside the tunnel**. Suncat supports one active official Windows WireGuard interface with distinct RFC 1918 addresses. It requires the actual interface alias and local address. A public endpoint, CIDR or a key cannot be used here.
- Suncat rechecks the active interface and its IPv4 before replacing its rules. The WireGuard rules require that interface, local IP and remote IP together. Activating, logging out, switching profiles and deleting the VPN remain actions in WireGuard.
- When both VPNs are installed, avoid profiles that intercept each other’s routes. Check the address in **Deck shortcuts** before exporting.

## What can change on the PC

The launcher and host run in the signed-in account. The software never needs your VPN password, auth key or private key. Vendor installers and the WireGuard manager may ask for elevation. These applications install and maintain their own Windows services and drivers independently of Suncat. Canceling a network selection does not uninstall software.

Suncat offers pinned x64 packages for [Tailscale 1.106.6](https://github.com/microsoft/winget-pkgs/blob/master/manifests/t/Tailscale/Tailscale/1.106.6/Tailscale.Tailscale.installer.yaml) and [WireGuard 1.1.1](https://github.com/microsoft/winget-pkgs/blob/master/manifests/w/WireGuard/WireGuard/1.1.1/WireGuard.WireGuard.installer.yaml). See [the installer sources and hashes](VpnInstaller.cs). HTTPS endpoints, file lengths and SHA-256 are checked. Windows must also validate the Authenticode signature with revocation checking. Suncat uses the system Installer interactively. Keep the apps updated through their vendors. If verification fails, check network access and choose the latest official [Tailscale](https://tailscale.com/download/windows) or [WireGuard](https://www.wireguard.com/install/) download directly. Never turn off validation.

Device discovery uses local Windows adapters and the signed Tailscale CLI under Program Files. The CLI’s temporary status output stays in memory. Suncat never stores the full list. After the firewall operation succeeds, `%LOCALAPPDATA%\Suncat\network.txt` stores just the home switch, approved tailnet IPv4, and optional WireGuard alias and two addresses. The authenticated dashboard may include approved PC address hints. Shortcuts include the PC’s address, so transfer them privately.

Only optional Suncat firewall changes run as administrator. [Review the generated rule set](Firewall.cs). Windows rules refer to this host executable and its streaming ports, TCP 48184/48189/48210 and UDP 48198/48199/48200. Port 48190 is for local dashboard use. Do not add a broad Sunshine exception. Existing firewall rules outside Suncat are untouched and can change effective access. Restrict your VPN independently.

To remove Suncat’s rules, turn off the home switch and both VPN switches and apply. This also works with disconnected adapters. If a selected interface is missing during a change, Suncat stops before removing the existing rules. A failure while adding new rules causes cleanup of Suncat’s partial set. Review Windows Defender Firewall and reapply the intended choices. Remove lost or retired devices from Moonlight pairing and the VPN separately.
