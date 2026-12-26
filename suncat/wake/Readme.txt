Suncat | Wake and check your connection

Extract this folder. Keep the files together. Everything runs in the foreground.
No router port forwarding, public listener, exit node selection or auth key is needed.

Check before waking
  On a Mac with Tailscale, change to this folder in Terminal and run
  perl Wake.command --status

  Enter the gaming PC's Tailscale name. This only checks the selected PC.
  A streaming host reply means you can try Moonlight with the PC address and
  :48189. The check cannot authenticate a pairing or verify video capture.
  A Tailscale reply alone means the PC is reachable. In Windows, make sure
  Suncat is running in streaming mode and the client is allowed. Check the
  firewall without disabling it. A missing reply could mean sleep or an
  interrupted connection. Reconnect Tailscale first if other devices are down.

At home from your Mac
  In Terminal, type perl and a space, drag Wake.command into the window,
  then press Return. Enter the gaming PC's Ethernet MAC address locally.
  Press Return at the next question for home Wi-Fi. Check Moonlight afterward.

Away from home
  Keep another computer awake on the same broadcast network as the gaming PC.
  Connect it and the sending Mac or Deck to Tailscale under your own account.
  Use a different, untagged Tailscale peer at home that supports wake requests.
  The peer can also be your exit node. You do not need to route traffic through it.
  Use perl Wake.command --check to check first and wake if there is no reply.
  Enter the gaming PC's Tailscale name first. If prompted, enter its Ethernet
  MAC and the name of the separate home computer that will send the packet.
  Running Wake.command without options skips the initial status check.
  A sent packet does not prove the PC woke. Verify a stream before traveling.

  On Linux, SteamOS or a Mac with Python 3.9+, open a terminal in this folder.
  Use --status for a read-only check. The optional --check checks the PC
  before waking it and waits up to a minute for its streaming service.
  Replace the examples and keep your real addresses private.

  python3 suncat_wake.py --status gaming-pc
  python3 suncat_wake.py --lan
  python3 suncat_wake.py --via home-mac --check gaming-pc

  Python asks privately for the Ethernet MAC when a packet is needed. You can
  pass --mac as an option, but shell history may record it. For a standard
  Sunshine or Apollo host on the default port, add --port 47989.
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
