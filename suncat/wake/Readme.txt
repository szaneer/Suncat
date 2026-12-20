Suncat | Wake and check your connection

Extract this folder. Keep the files together. Everything runs in the foreground.
No router port forwarding, public listener, exit node selection or auth key is needed.

At home from your Mac
  In Terminal, type perl and a space, drag Wake.command into the window,
  then press Return. Enter the gaming PC's Ethernet MAC address locally.
  Press Return at the next question for home Wi-Fi. Check Moonlight afterward.

Away from home
  Keep another computer awake on the same broadcast network as the gaming PC.
  Connect it and the sending Mac or Deck to Tailscale under your own account.
  Use a different, untagged Tailscale peer at home that supports wake requests.
  The peer can also be your exit node. You do not need to route traffic through it.
  Supply the awake computer's Tailscale name at the second Wake.command prompt.
  A sent packet does not prove the PC woke. Verify a stream before traveling.

  On Linux or SteamOS, in a terminal opened in this folder, use Python 3.9+.
  The optional --check looks for the gaming PC on Tailscale at port 48189.
  Replace the examples and keep your real addresses private.

  python3 suncat_wake.py --lan --mac 02:13:24:35:46:57
  python3 suncat_wake.py --via home-mac --mac 02:13:24:35:46:57 --check gaming-pc

  To check Apollo instead, add --port 47989. Shell history may record commands.
  Your PC needs Wake-on-LAN enabled, Ethernet powered during sleep, a signed-in
  Windows session and an already running streaming host. A reboot is different.
  A remote wake request uses the Tailscale peer API, which can vary by version.

Measure your route
  On the client, open a terminal here. Use Python 3.9+ and a connected Tailscale CLI.

  python3 suncat_route.py --save

  Enter the gaming PC's Tailscale name. The tool discards three initial probes
  and measures 20 more. It saves only counts, route type and round-trip times to
  a new route-*.txt file in Home/Suncat. Omit --save for terminal output only.
  Try it both idle and during a stream from the same network. A higher loaded
  RTT may indicate queues. Try a lower bitrate, wired network or both.
  This is a Tailscale path sample. It cannot measure available bandwidth or the
  time between a button press and a visible response in a game.

  Prefer a direct path. If the result is mixed, relay or unknown, test again
  after starting a stream and review https://tailscale.com/kb/1257/connection-types
  No IP address, MAC, machine name, credential or log needs to be shared.
