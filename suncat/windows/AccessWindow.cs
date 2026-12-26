/**
 * @file AccessWindow.cs
 * @brief Select the exact scope for optional Suncat Windows Firewall rules and open official VPN setup.
 */
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Suncat {
    /** @brief Persist only the operator's firewall selections on the gaming PC. */
    internal sealed class Access {
        internal bool Ethernet; ///< Allow the private, wired LAN.
        internal string Deck = "", Second = ""; ///< One or two explicitly selected Tailscale client addresses.
        internal string WireTunnel = "", WireLocal = "", WirePeer = ""; ///< One active WireGuard interface and peer.
        internal bool Wire { get { return VpnStatus.ValidWire(WireTunnel, WireLocal, WirePeer); } } ///< Complete tunnel.
        internal bool Any { get { return Ethernet || Deck.Length != 0 || Wire; } } ///< Request any inbound rules.

        /** @brief Read both the original two-line format and the optional WireGuard selection. */
        internal static Access Read(Package package) {
            var access = new Access();
            string file = Path.Combine(package.Root, "network.txt");
            if (File.Exists(file)) {
                Package.CheckPath(package.Root, file);
                if (new FileInfo(file).Length > 1024) return access;
                string[] lines = File.ReadAllLines(file);
                if (lines.Length >= 1) access.Ethernet = lines[0] == "LAN";
                if (lines.Length >= 2 && HostConfig.Address(lines[1], true)) access.Deck = lines[1];
                if (lines.Length >= 6 && access.Deck.Length > 0 && HostConfig.Address(lines[5], true) && lines[5] != access.Deck)
                    access.Second = lines[5];
                if (lines.Length >= 5 && VpnStatus.ValidWire(lines[2], lines[3], lines[4])) {
                    access.WireTunnel = lines[2]; access.WireLocal = lines[3]; access.WirePeer = lines[4];
                }
            }
            return access;
        }

        /** @brief Remember only the choices that Windows just applied, never the discovered device list. */
        internal void Write(Package package) {
            string file = Path.Combine(package.Root, "network.txt");
            Package.CheckPath(package.Root, file);
            string saved = (Ethernet ? "LAN" : "OFF") + "\r\n" + Deck;
            if (Wire || Second.Length > 0) saved += "\r\n" + WireTunnel + "\r\n" + WireLocal + "\r\n" + WirePeer;
            if (Second.Length > 0) saved += "\r\n" + Second;
            Package.Atomic(file, Package.Utf8.GetBytes(saved));
        }

        /** @brief Compact preview of the separate network choices. */
        internal string Summary {
            get {
                var labels = new List<string>();
                if (Ethernet) labels.Add("Private Ethernet");
                if (Deck.Length > 0) labels.Add(Second.Length > 0 ? "Tailscale (2 devices)" : "Tailscale");
                if (Wire) labels.Add("WireGuard");
                return Any ? String.Join("  ·  ", labels) : "No Suncat firewall rules selected";
            }
        }

        /** @brief Only trusted host address hints go into authenticated HTML. Never emit aliases or peer identities. */
        internal string Meta(VpnStatus live) {
            string result = "";
            bool tail = Deck.Length != 0 && HostConfig.Address(live.TailIp, true);
            bool wire = Wire && live.Tunnels.Any(t => t.Name == WireTunnel && t.Ip == WireLocal);
            if (tail) result += "<meta name=\"suncat-tail\" content=\"" + live.TailIp + "\">";
            if (wire) result += "<meta name=\"suncat-wire\" content=\"" + WireLocal + "\">";
            if (!Ethernet && (tail || wire))
                result += "<meta name=\"suncat-route\" content=\"" + (tail ? "tail" : "wire") + "\">";
            return result;
        }

        /** @brief A detected direct route is an address hint, never proof or approval of inbound access. */
        internal string PairingHints(VpnStatus live) {
            string hints = Ethernet ? "" : "<meta name=\"suncat-home\" content=\"off\">";
            if (Deck.Length == 0 && HostConfig.Address(live.TailIp, true))
                hints += "<meta name=\"suncat-detected-tail\" content=\"" + live.TailIp + "\">";
            return hints;
        }

        /** @brief Offer a host address only for an opted-in scope and a matching active adapter. */
        internal string Address(string lan, VpnStatus live) {
            if (Ethernet && HostConfig.ValidateLan(lan)) return lan;
            if (Deck.Length != 0 && HostConfig.Address(live.TailIp, true)) return live.TailIp;
            if (Wire && live.Tunnels.Any(t => t.Name == WireTunnel && t.Ip == WireLocal)) return WireLocal;
            return "";
        }
    }

    /** @brief A local sheet for home access and two independent remote paths. */
    internal sealed class AccessWindow : Surface {
        private readonly IVpnProvider provider; ///< Official apps and local adapter state.
        private readonly CheckBox lan, tail, wire; ///< Three independent opt-ins.
        private readonly Button tailTab, wireTab, run, refresh, copy, submit, cancel, measure; ///< All changes require a click.
        private readonly Label state, guidance, pickerLabel, ipLabel, feedback, next, steps; ///< Accessible status and instructions.
        private readonly TextBox tailIp, secondIp, wireIp; ///< Only individually validated peer addresses.
        private readonly ComboBox devices, second, tunnels; ///< Transient peer and interface selectors.
        private VpnStatus live = new VpnStatus(); ///< Last successful read.
        private CancellationTokenSource work; ///< Cancel status probes and downloads while respecting Windows Installer.
        private readonly bool hostInstalled; ///< Quick route test is separate from initial setup.
        private bool onWire, populating, installing; ///< UI state. Never launch an installer on a timer.
        private string savedAlias, savedLocal; ///< Restore an exact selection after refreshing.
        private const string Scope = "Only streaming ports are shared. Windows will ask before replacing Suncat’s rules. The dashboard stays on this PC."; ///< Rule scope.
        internal Access Selected; ///< Returned to the launcher on confirmation only.

        /** @brief Make the selected provider, exact PC address and next step visible together. */
        internal AccessWindow(Access current, bool installed, IVpnProvider vpn) : base(546, 674, "Suncat · Network options") {
            provider = vpn;
            hostInstalled = installed;
            savedAlias = current.WireTunnel;
            savedLocal = current.WireLocal;
            onWire = current.Wire && current.Deck.Length == 0;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            Caption("Network options", 25, 20, 490, 39, 26, Ink, true);
            lan = Toggle("Allow home streaming", 29, 71, 481);
            lan.Checked = current.Ethernet;
            Caption("Only your local subnet on private Ethernet.", 70, 102, 442, 27, 14, Muted);
            tailTab = ActionButton("Tailscale", 25, 143, 245, 43, delegate { Tab(false); });
            wireTab = ActionButton("WireGuard", 276, 143, 245, 43, delegate { Tab(true); });
            state = Caption("", 27, 206, 404, 30, 17, Ink, true);
            copy = TextButton("Copy", 437, 198, 80, Copy);
            guidance = Caption("", 28, 241, 487, 54, 14, Muted);
            run = ActionButton("Open", 24, 298, 242, 42, OpenOrInstall);
            refresh = TextButton("Refresh", 283, 300, 109, delegate { Probe(null, false); });
            measure = TextButton("Test route", 396, 300, 118, CheckRoute);
            tail = Toggle("Allow selected Tailscale devices", 29, 360, 488);
            wire = Toggle("Allow one WireGuard device", 29, 360, 488);
            tail.Checked = current.Deck.Length > 0;
            wire.Checked = current.Wire;
            pickerLabel = Caption("", 28, 405, 290, 24, 13, Muted);
            ipLabel = Caption("Device IPv4", 328, 405, 186, 24, 13, Muted);
            devices = List("Tailscale device");
            tunnels = List("Active WireGuard tunnel");
            tailIp = Input("First Tailscale IPv4", current.Deck);
            second = List("Second Tailscale device (optional)");
            second.Top = 476;
            secondIp = Input("Second Tailscale IPv4 (optional)", current.Second);
            secondIp.Top = 476;
            wireIp = Input("Device WireGuard IPv4", current.WirePeer);
            next = Caption("", 28, 371, 489, 30, 16, Ink, true);
            steps = Caption("", 28, 409, 485, 77, 14, Muted);
            feedback = Caption(Scope, 27, 524, 491, 68, 14, Muted);
            cancel = ActionButton("Cancel", 23, 596, 164, 52, Cancel);
            submit = ActionButton(installed ? "Apply changes" : "Use these settings", 196, 596, 326, 52, Submit, true);
            CancelButton = cancel;
            // Enter selects a device in the open list. Saving requires the explicit settings action.
            tail.CheckedChanged += delegate { Render(); if (tail.Checked && !onWire) devices.Focus(); };
            wire.CheckedChanged += delegate { Render(); if (wire.Checked && onWire) wireIp.Focus(); };
            devices.SelectedIndexChanged += DeviceSelected;
            second.SelectedIndexChanged += delegate {
                if (populating) return;
                var device = second.SelectedItem as Endpoint;
                secondIp.Text = device == null ? "" : device.Ip;
            };
            secondIp.TextChanged += delegate {
                var device = second.SelectedItem as Endpoint;
                if (populating || device == null || device.Ip == secondIp.Text) return;
                populating = true;
                try { second.SelectedIndex = 0; } finally { populating = false; }
            };
            tunnels.SelectedIndexChanged += delegate {
                if (populating) return;
                var tunnel = tunnels.SelectedItem as Endpoint;
                savedAlias = tunnel == null ? "" : tunnel.Name;
                savedLocal = tunnel == null ? "" : tunnel.Ip;
                Render();
            };
            tailIp.TextChanged += delegate {
                var device = devices.SelectedItem as Endpoint;
                if (!populating && device != null && device.Ip != tailIp.Text) devices.SelectedIndex = 0;
                if (!populating) UpdateTest();
            };
            Shown += delegate { Probe(null, false); };
            FormClosing += delegate(object sender, FormClosingEventArgs args) {
                if (work == null) return;
                work.Cancel();
                if (installing) {
                    args.Cancel = true;
                    Message("Finish or cancel the Windows prompt first. Downloads will stop.", false);
                }
            };
            Render();
            ResumeLayout();
        }

        /** @brief Native list, including a manual option for private devices hidden by access policy. */
        private ComboBox List(string name) {
            var list = new ComboBox { AccessibleName = name, Bounds = new Rectangle(30, 432, 282, 32),
                Font = Face(15, false), BackColor = Raised, ForeColor = Ink, FlatStyle = FlatStyle.Flat,
                DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 410, MaxDropDownItems = 8 };
            Controls.Add(list);
            return list;
        }

        /** @brief Restrict peer input to a short literal address, with validation at submission. */
        private TextBox Input(string name, string text) {
            var field = new TextBox { Bounds = new Rectangle(330, 432, 183, 32), Font = Face(17, false),
                AccessibleName = name, BorderStyle = BorderStyle.FixedSingle, MaxLength = 15, Text = text,
                BackColor = Raised, ForeColor = Ink };
            Controls.Add(field);
            return field;
        }

        /** @brief Switch tabs without losing a pending choice on the other tab. */
        private void Tab(bool showWire) {
            onWire = showWire;
            Render();
            Message(Scope, false);
        }

        /** @brief Update status without echoing untrusted command output. */
        private void Message(string message, bool warning) {
            feedback.ForeColor = warning ? Warn : Muted;
            feedback.Text = message;
        }

        /** @brief No default device is allowed. Choosing a named device fills the exact editable IP. */
        private void DeviceSelected(object sender, EventArgs args) {
            if (populating) return;
            var chosen = devices.SelectedItem as Endpoint;
            if (chosen != null) tailIp.Text = chosen.Ip;
            else { tailIp.Focus(); tailIp.SelectAll(); }
            UpdateTest();
            Message(Scope, false);
        }

        /** @brief Rebuild just the lists, preserving the exact IP and tunnel or requiring re-selection. */
        private void Populate() {
            populating = true;
            try {
                devices.Items.Clear();
                devices.Items.Add(live.Devices.Count == 0 ? "Enter IP manually" : "Choose a device or type its IP");
                devices.SelectedIndex = 0;
                second.Items.Clear();
                second.Items.Add("Optional second device");
                second.SelectedIndex = 0;
                foreach (var device in live.Devices) {
                    int index = devices.Items.Add(device);
                    if (device.Ip == tailIp.Text.Trim()) devices.SelectedIndex = index;
                    index = second.Items.Add(device);
                    if (device.Ip == secondIp.Text.Trim()) second.SelectedIndex = index;
                }
                tunnels.Items.Clear();
                tunnels.Items.Add(live.Tunnels.Count == 0 ? "No active tunnel" : "Choose a tunnel");
                tunnels.SelectedIndex = 0;
                foreach (var tunnel in live.Tunnels) {
                    int index = tunnels.Items.Add(tunnel);
                    if (tunnel.Name == savedAlias && tunnel.Ip == savedLocal) tunnels.SelectedIndex = index;
                }
                if (live.Tunnels.Count == 1 && savedAlias.Length == 0) tunnels.SelectedIndex = 1;
            } finally { populating = false; }
        }

        /** @brief A single authoritative IP for the Copy action and the visible Add PC hint. */
        private string HostAddress {
            get {
                if (!onWire) return live.TailIp;
                var active = tunnels.SelectedItem as Endpoint;
                return active == null ? "" : active.Ip;
            }
        }

        /** @brief Keep installation independent from allowing a peer. */
        private void Render() {
            bool busy = work != null;
            bool installed = onWire ? live.WireInstalled : live.TailInstalled;
            bool active = onWire ? live.Tunnels.Count != 0 : live.TailIp.Length != 0;
            string name = onWire ? "WireGuard" : "Tailscale";
            tailTab.Text = "Tailscale" + (tail.Checked ? "  ·  On" : "");
            wireTab.Text = "WireGuard" + (wire.Checked ? "  ·  On" : "");
            SelectOption(tailTab, !onWire);
            SelectOption(wireTab, onWire);
            tailTab.Enabled = wireTab.Enabled = !busy;
            bool choose = active || (onWire ? wire.Checked : tail.Checked);
            tail.Visible = devices.Visible = tailIp.Visible = choose && !onWire;
            second.Visible = secondIp.Visible = choose && !onWire && tail.Checked;
            wire.Visible = tunnels.Visible = wireIp.Visible = choose && onWire;
            pickerLabel.Visible = ipLabel.Visible = choose;
            next.Visible = steps.Visible = !choose;
            next.Text = onWire ? "Use a separate profile for each device" : "Connect your Mac or Steam Deck";
            steps.Text = onWire ? "Import each profile in WireGuard on the matching device. Activate the tunnel on both ends. Suncat never needs your private keys." :
                "Sign in to Tailscale on both devices with the same account. Choose Refresh here, then select your devices. No exit node needed.";
            devices.Enabled = tailIp.Enabled = second.Enabled = secondIp.Enabled = !busy && tail.Checked;
            tunnels.Enabled = !busy && live.Tunnels.Count != 0;
            wireIp.Enabled = !busy && wire.Checked;
            tail.Enabled = !busy && (active || tail.Checked);
            wire.Enabled = !busy && (active || wire.Checked);
            lan.Enabled = !installing;
            pickerLabel.Text = onWire ? "Tunnel on this PC" : "Your device";
            ipLabel.Text = "Device IPv4";
            run.Enabled = !busy && (installed || !active);
            refresh.Enabled = submit.Enabled = !busy;
            UpdateTest();
            cancel.Text = installing ? "Cancel setup" : "Cancel";
            run.Text = (installed || active ? "Open " : "Install ") + name;
            state.Text = busy ? (installing ? "Setting up " + name + "…" : "Checking this PC…") :
                HostAddress.Length != 0 ? "This PC    " + HostAddress + ":48189" :
                active ? "Choose the tunnel below" : installed ? name + " is installed" : "Set up " + name;
            copy.Visible = !busy && HostAddress.Length != 0;
            guidance.Text = active ?
                (onWire ? "Use the client’s address inside the tunnel. Keys and profiles stay in WireGuard." :
                    live.Notice != "" ? live.Notice : "Use this PC’s Tailscale address in Moonlight, including the port. Allow up to two devices below.") :
                installed ? (onWire ? "Import and activate your profile in WireGuard. Then come back and choose Refresh." :
                    "Open the Tailscale icon in your Windows system tray and choose Log in. Your browser handles sign-in.") :
                (onWire ? "WireGuard for Windows (3.1 MiB). " : "Tailscale for Windows (164 MiB). ") +
                    "Suncat verifies the download and its signature before Windows opens it.";
        }

        /** @brief Offer a path test only for one online device from this account, after setup. */
        private void UpdateTest() {
            var endpoint = devices.SelectedItem as Endpoint;
            measure.Visible = hostInstalled && !onWire && tail.Checked && endpoint != null && endpoint.Online &&
                endpoint.Ip == tailIp.Text && live.TailIp.Length != 0;
            measure.Enabled = work == null;
        }

        /** @brief Run the optional test on a worker. Never show a remote endpoint, node name or process output. */
        private async void CheckRoute(object sender, EventArgs args) {
            if (work != null || !measure.Visible) return;
            var peer = devices.SelectedItem as Endpoint;
            if (peer == null || !peer.Online || peer.Ip != tailIp.Text) return;
            var request = new CancellationTokenSource();
            var token = request.Token;
            work = request;
            Render();
            Message("Checking this device with eight Tailscale pings. Allow up to 30 seconds.", false);
            try {
                string summary = await Task.Run(() => provider.Measure(peer, token));
                if (!IsDisposed && !token.IsCancellationRequested) Message(summary, false);
            } catch (Exception) {
                if (!IsDisposed && !token.IsCancellationRequested)
                    Message("Route check unavailable. Check Tailscale on both devices.", true);
            } finally {
                work = null;
                request.Dispose();
                if (!IsDisposed) Render();
            }
        }

        /** @brief Clipboard receives only the opt-in address shown, including the custom GameStream port. */
        private void Copy(object sender, EventArgs args) {
            if (HostAddress.Length == 0) return;
            try {
                Clipboard.SetText(HostAddress + ":48189");
                Message("Copied. Choose Add PC in Moonlight and paste this address.", false);
            } catch (System.Runtime.InteropServices.ExternalException) { Message("Clipboard busy. Use the address above.", true); }
        }

        /** @brief Open the vendor or install the pinned MSI only on this local button press. */
        private void OpenOrInstall(object sender, EventArgs args) {
            var app = onWire ? VpnInstaller.WireGuard : VpnInstaller.Tailscale;
            Probe(app, !(onWire ? live.WireInstalled : live.TailInstalled));
        }

        /** @brief Run status queries, downloads and Windows prompts off the UI thread. */
        private async void Probe(VpnInstaller app, bool install) {
            if (work != null) return;
            var request = new CancellationTokenSource();
            var token = request.Token;
            work = request;
            installing = install;
            Render();
            Message(install ? "Starting a verified download…" : Scope, false);
            var progress = new Progress<string>(value => {
                if (!IsDisposed && work == request && !token.IsCancellationRequested) Message(value, false);
            });
            try {
                VpnStatus next = await Task.Run(() => {
                    if (app != null) provider.Start(app, install, ((IProgress<string>)progress).Report, token);
                    token.ThrowIfCancellationRequested();
                    return provider.Inspect(token);
                });
                if (IsDisposed || token.IsCancellationRequested) return;
                live = next;
                Populate();
                if (app != null) Message(install ? "If setup is complete, open " + app.Name + " to connect, then refresh." :
                    "After connecting in " + app.Name + ", choose Refresh here.", false);
            } catch (OperationCanceledException) {
                if (!IsDisposed) Message("Setup canceled. Choose Refresh to check the connection.", false);
            } catch (Exception ex) {
                if (!IsDisposed) Message(token.IsCancellationRequested ? "Setup canceled." :
                    app == null ? "Couldn’t check the network. Refresh to try again." : ex.Message, true);
            } finally {
                work = null;
                installing = false;
                request.Dispose();
                if (!IsDisposed) Render();
            }
        }

        /** @brief Close the sheet or request cancellation of our own setup work. */
        private void Cancel(object sender, EventArgs args) {
            if (work != null && installing) {
                work.Cancel();
                Message("If Windows Installer is open, cancel there to finish.", false);
            } else DialogResult = DialogResult.Cancel;
        }

        /** @brief Confirm an exact peer, tunnel and the active host IP before requesting elevation. */
        private void Submit(object sender, EventArgs args) {
            if (work != null) return;
            string ip = tailIp.Text.Trim();
            string extra = secondIp.Text.Trim();
            string wg = wireIp.Text.Trim();
            var tunnel = tunnels.SelectedItem as Endpoint;
            if (tail.Checked && (live.TailIp.Length == 0 || !HostConfig.Address(ip, true) || ip == live.TailIp)) {
                Tab(false);
                Message(live.TailIp.Length == 0 ? "Connect Tailscale and refresh, or turn off Tailscale access." :
                    "Choose a device or enter its Tailscale IPv4 (100.64 to 100.127).", true);
                tailIp.Focus();
                return;
            }
            if (tail.Checked && extra.Length > 0 && (!HostConfig.Address(extra, true) || extra == ip || extra == live.TailIp)) {
                Tab(false);
                Message("Choose a different second device or leave its address blank.", true);
                secondIp.Focus();
                return;
            }
            if (wire.Checked && (tunnel == null || !VpnStatus.ValidWire(tunnel.Name, tunnel.Ip, wg))) {
                Tab(true);
                Message(tunnel == null ? "Activate a tunnel and refresh, or turn off WireGuard access." :
                    "Enter the client’s private tunnel IPv4. It must be different from this PC’s address.", true);
                wireIp.Focus();
                return;
            }
            Selected = new Access { Ethernet = lan.Checked, Deck = tail.Checked ? ip : "", Second = tail.Checked ? extra : "" };
            if (wire.Checked) {
                Selected.WireTunnel = tunnel.Name;
                Selected.WireLocal = tunnel.Ip;
                Selected.WirePeer = wg;
            }
            DialogResult = DialogResult.OK;
        }
    }
}
