# Updates and repair

## Moving from 0.1.x

Get the [0.2.2 package](https://github.com/szaneer/Suncat/tree/suncat-releases/windows-x64/0.2.2). These portable launchers do not have an Authenticode publisher signature. Check the [SHA-256 list](../SHA256SUMS) independently and keep SmartScreen, Defender and your firewall enabled. The update record has its own signature for Suncat's updater. That signature does not establish a Windows publisher identity.

Wait for everyone to finish playing. Have another way back in if you're remote. Stop Suncat from the current launcher, exit it and open the new copy as your usual Windows user. Reopening a second copy while the first is running brings the existing window forward. Check the version in the title. Keep the same folder under %LOCALAPPDATA%\Suncat. It holds the host, local credentials, settings and paired devices. The launcher does not modify Apollo.

Choose **Start Suncat** and **Open dashboard**. A WebView2 window checks that the installed Sunshine process owns both local ports and that the TLS certificate matches this installation's valid public certificate. Your browser may still warn if you visit the self-signed site directly. No certificate is added to Windows. If the in-app check fails, confirm the PC clock, stop competing hosts on Suncat's ports, check the Microsoft Edge WebView2 Runtime and use **Repair host** if files changed. Never install a certificate supplied by a remote client.

## After the first upgrade

Version 0.2.2 keeps the built-in dashboard open while Windows asks for your Suncat login. If you dismiss the prompt, choose **Sign in again** in the dashboard window. Your login stays in the private WebView2 session. The launcher never handles the password. Keep an existing working browser tab open until you have verified sign-in.

Versions 0.2.0 and 0.2.1 can stage this update directly. It includes the read-only display, signal and gamepad checks from 0.2.1. There is no change to the Sunshine version, Windows display driver, controller driver, access rules or account format.

| 1. Check for 0.2.2 and choose Update | 2. Finish playing before you restart |
| --- | --- |
| ![Version 0.2.0 with an offer to update to 0.2.2](../screens/update-offer.png) | ![Version 0.2.2 is ready for the next launch](../screens/update-ready.png) |

These examples use the released 0.2.0 launcher with the signed 0.2.2 package in a test profile. Windows may show its own security prompt. **Repair host** is a separate operation and is unnecessary for this update.

- **Check for updates when Suncat opens** checks a signed metadata record of up to 2 KiB at GitHub. Disable it for manual checks. GitHub receives normal HTTPS request information including your IP address and the Suncat version. There are no device identifiers, account details, game names or session data in the request. No check is scheduled when the launcher is closed.
- **Check now** retries the same read. An offline check leaves your installation usable.
- **Update** is the only action that fetches a newer launcher. Windows Attachment Services reviews the staged file. A valid signature, length and file hash are required before any launch. The package stays under the current user's updates folder. Nothing stops a game or releases a virtual display.
- Finish playing, stop the host, exit and reopen your existing launcher. Pending updates wait if host ports are busy. A new image must open its first launcher window before it is marked active. If it fails before that, reopen the original launcher for the previous working version. Startup recovery cannot detect later defects such as driver or capture failures.
- **Repair host** is a separate, explicit action available while stopped. It restores distributed files from the pinned official Sunshine archive and replaces Suncat's dashboard assets. Keep a backup of any custom files. Existing configuration and credentials are retained. A repair cannot reinstall a display or controller driver, fix a firewall policy or recover deleted credentials.

## Release verification for maintainers

The Windows launcher trusts one RSA-3072 public key with exponent 65537. The SHA-256 of the raw, big-endian [public modulus](update-key.txt) is `c39d7a51463e328ae6b6d0e1f2f421405ee84828e88fdd71fea2a6fcded60a0a`. Use a separate key and your own fixed channel for another distribution. Keep the signing key private, outside any checkout, on a protected release machine with an independent backup. Losing it requires a new manual distribution with a new public key.

The [stable record](https://raw.githubusercontent.com/szaneer/Suncat/suncat-releases/windows-x64/stable.txt) and each version's manifest contain six ASCII lines ending in LF. The final line is the base64 RSA PKCS#1 v1.5 SHA-256 signature over lines 1–5 including each LF. Those lines contain the domain suncat-windows-x64-v1, canonical major.minor.patch, decimal byte count, lowercase SHA-256 of Suncat.exe and lowercase 40-digit source commit. The fixed channel and version determine the download URL. Records cannot supply a command, arguments, filename, redirect or alternate host. The ZIP is a manual download with a separate checksum.

1. Review and test a clean build, commit the exact source, push the suncat branch and verify the checkout and tested file hash. Rebuild and verify in a trusted environment. Review bundled libraries and licenses. The build receipt checks .NET compatibility and file identity. It cannot authenticate an untrusted build machine.
2. In a private POSIX signing environment with Python 3.11+ and cryptography, run `python3 suncat/release.py --key "$PRIVATE_KEY_PATH" --sha256 "$TESTED_SHA256" --output "$NEW_DIRECTORY"`. The key and its parent must be owner-only. The tool produces a new directory outside the checkout and never performs a push.
3. Verify the exact output against the launcher with `mono cmake-build-suncat/Suncat.Tests.exe --signed "$NEW_DIRECTORY/windows-x64/stable.txt" "$NEW_DIRECTORY/windows-x64/$VERSION/Suncat.exe"`. Check the ZIP and all notices. The test executable is built by the archive test in the [test guide](../tests/README.md).
4. Review the diff in the separate suncat-releases branch. Add the new version directory, notices and metadata. Preserve earlier version directories and the binary-safe .gitattributes. Refuse a version number that already exists. Publish the pointer and version together, verify the public downloads again and preserve source availability for each historical build. Do not publish keys, local app data, logs or device addresses.
