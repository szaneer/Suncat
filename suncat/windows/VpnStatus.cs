/**
 * @file VpnStatus.cs
 * @brief Read-only, local discovery for the native network sheet. No tunnel keys, config files or cloud APIs.
 */
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Suncat {
    /** @brief One safe display name and canonical IPv4, never a shell argument from device metadata. */
    internal sealed class Endpoint {
        internal readonly string Name, Ip; ///< Local tunnel alias or a peer's short label and IP.
        internal readonly bool Online; ///< Only a hint from Tailscale, not a reachability test.
        internal Endpoint(string name, string ip, bool online = true) { Name = name; Ip = ip; Online = online; }

        /** @brief Always show the IP so duplicate names can be distinguished before approval. */
        public override string ToString() { return Name + "   ·   " + Ip + (Online ? "" : "   ·   Offline"); }
    }

    /** @brief One transient snapshot. Only explicit access choices are saved. */
    internal sealed class VpnStatus {
        internal bool TailInstalled, WireInstalled; ///< The vendor UI was found in Program Files.
        internal string TailIp = ""; ///< Canonical local Tailscale IPv4, if active.
        internal string Notice = ""; ///< Non-sensitive reason for manual selection.
        internal readonly List<Endpoint> Tunnels = new List<Endpoint>(); ///< Active private IPv4 tunnels.
        internal readonly List<Endpoint> Devices = new List<Endpoint>(); ///< Same-account peer hints.
        internal const int Limit = 2097152; ///< Maximum CLI output in characters.

        /** @brief Match the official Windows client's tunnel names and reject special device names. */
        internal static bool Alias(string value) {
            return value != null && Regex.IsMatch(value, @"\A[a-zA-Z0-9_=+.-]{1,32}\z") &&
                value[0] != '.' && !value.EndsWith(".", StringComparison.Ordinal) &&
                !Regex.IsMatch(value, @"\A(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\.|\z)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) &&
                !String.Equals(value, "Tailscale", StringComparison.OrdinalIgnoreCase);
        }

        /** @brief A saved rule requires a tunnel, an address assigned to this PC and one different peer. */
        internal static bool ValidWire(string alias, string host, string peer) {
            return Alias(alias) && HostConfig.ValidateLan(host) && HostConfig.ValidateLan(peer) && host != peer;
        }

        /** @brief Ignore inactive adapters, public addresses, generic VPNs and unsafe aliases. */
        internal void Adapter(string alias, string description, string ip, bool up) {
            if (!up) return;
            if (String.Equals(alias, "Tailscale", StringComparison.OrdinalIgnoreCase) && HostConfig.Address(ip, true)) TailIp = ip;
            if (Alias(alias) && HostConfig.ValidateLan(ip) && description != null &&
                Regex.IsMatch(description, @"\AWireGuard Tunnel(?: #[0-9]+)?\z", RegexOptions.CultureInvariant) &&
                !Tunnels.Any(w => w.Name == alias && w.Ip == ip)) Tunnels.Add(new Endpoint(alias, ip));
        }

        /** @brief Read active interfaces on this PC. Does not contact any peer. */
        internal static VpnStatus Adapters() {
            var state = new VpnStatus();
            try {
                foreach (NetworkInterface item in NetworkInterface.GetAllNetworkInterfaces()) {
                    if (item.OperationalStatus != OperationalStatus.Up) continue;
                    try {
                        foreach (var address in item.GetIPProperties().UnicastAddresses)
                            state.Adapter(item.Name, item.Description, address.Address.ToString(), true);
                    } catch (NetworkInformationException) { /* Adapter changed mid-scan. */ }
                }
            } catch (NetworkInformationException) { /* Keep manual LAN setup available. */ }
            return state;
        }

        /** @brief Read one untrusted JSON field without implicit string conversions. */
        private static object Field(IDictionary<string, object> map, string key) {
            object result;
            return map != null && map.TryGetValue(key, out result) ? result : null;
        }

        /** @brief Match only a positive numeric account, never a tagged identity. */
        private static long Owner(IDictionary<string, object> node) {
            var user = Field(node, "UserID");
            var tags = Field(node, "Tags");
            if (tags != null && (!(tags is object[]) || ((object[])tags).Length != 0)) return 0;
            return user is int ? (int)user : user is long ? (long)user : 0;
        }

        /** @brief Select an exact private IPv4 from the local CLI's list. */
        private static string Address(IDictionary<string, object> node) {
            var ips = Field(node, "TailscaleIPs") as object[];
            return ips == null ? "" : ips.OfType<string>().FirstOrDefault(ip => HostConfig.Address(ip, true)) ?? "";
        }

        /** @brief Offer only matching untagged devices. No automatic trust based on name, status or account. */
        internal void ReadStatus(string json) {
            Devices.Clear();
            if (String.IsNullOrEmpty(json) || json.Length > Limit || !json.TrimStart(new char[0]).StartsWith("{", StringComparison.Ordinal)) return;
            var parser = new JavaScriptSerializer { MaxJsonLength = Limit, RecursionLimit = 24 };
            IDictionary<string, object> body;
            try { body = parser.DeserializeObject(json) as IDictionary<string, object>; }
            catch (ArgumentException) { return; }
            catch (InvalidOperationException) { return; }
            if ((Field(body, "BackendState") as string) != "Running" || TailIp.Length == 0) return;
            var self = Field(body, "Self") as IDictionary<string, object>;
            var peers = Field(body, "Peer") as IDictionary<string, object>;
            long owner = Owner(self);
            if (Address(self) != TailIp || owner <= 0 || peers == null) return;
            var offered = new HashSet<string> { TailIp };
            foreach (object raw in peers.Values) {
                var peer = raw as IDictionary<string, object>;
                if (Owner(peer) != owner || Object.Equals(Field(peer, "Expired"), true) ||
                    Object.Equals(Field(peer, "ShareeNode"), true) ||
                    Field(peer, "AltSharerUserID") != null || Object.Equals(Field(peer, "InNetworkMap"), false)) continue;
                string ip = Address(peer);
                if (ip.Length == 0 || !offered.Add(ip)) continue;
                string label = Field(peer, "HostName") as string;
                if (label == null || !Regex.IsMatch(label, @"\A[A-Za-z0-9_][A-Za-z0-9_. -]{0,35}\z")) label = "Device";
                Devices.Add(new Endpoint(label, ip, Object.Equals(Field(peer, "Online"), true)));
            }
            Devices.Sort((a, b) => a.Online == b.Online ? String.CompareOrdinal(a.Name, b.Name) : b.Online.CompareTo(a.Online));
        }
    }

    /** @brief A small boundary between the local options form and Windows. */
    internal interface IVpnProvider {
        string Measure(Endpoint peer, CancellationToken token); ///< Explicit check of the selected peer only.
        VpnStatus Inspect(CancellationToken token); ///< Read attached interfaces and status.
        void Start(VpnInstaller app, bool install, Action<string> report, CancellationToken token); ///< Explicit button only.
    }

    /** @brief Use the official desktop applications. No sign-in tokens, routes or key management. */
    internal sealed class WindowsVpn : IVpnProvider {
        private readonly Package package; ///< Location for short-lived signed downloads.
        internal WindowsVpn(Package paths) { package = paths; }

        /** @brief Cap both memory use and line length even if a CLI behaves unexpectedly. */
        private static string Bounded(TextReader stream, bool keep) {
            var output = new StringBuilder();
            var chars = new char[4096];
            int count;
            while ((count = stream.Read(chars, 0, chars.Length)) > 0) {
                if (!keep) continue;
                if (output.Length + count > VpnStatus.Limit) throw new InvalidDataException("Device list too large.");
                output.Append(chars, 0, count);
            }
            return output.ToString();
        }

        /** @brief Read an authenticated local Tailscale CLI only. Discard stderr and all raw output. */
        private static string RunTool(string tool, CancellationToken token, string selectedIp = null) {
            VpnInstaller.Tailscale.VerifyApp(tool);
            token.ThrowIfCancellationRequested();
            var start = new ProcessStartInfo(tool, selectedIp == null ? "status --json" : RouteCheck.Arguments(selectedIp)) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, WorkingDirectory = Path.GetDirectoryName(tool)
            };
            using (var proc = Process.Start(start)) {
                if (proc == null) return "";
                var output = Task.Run(() => Bounded(proc.StandardOutput, true));
                var errors = Task.Run(() => Bounded(proc.StandardError, false));
                try {
                    var watch = Stopwatch.StartNew();
                    int deadline = selectedIp == null ? 5000 : 28000;
                    while (!proc.WaitForExit(100)) {
                        token.ThrowIfCancellationRequested();
                        if (watch.ElapsedMilliseconds > deadline || output.IsFaulted || errors.IsFaulted)
                            throw new TimeoutException();
                    }
                    if (!Task.WaitAll(new Task[] { output, errors }, 1000)) return "";
                    return proc.ExitCode == 0 ? output.Result : "";
                } finally {
                    if (!proc.HasExited) {
                        try { proc.Kill(); } catch (InvalidOperationException) { /* Already exited. */ }
                    }
                }
            }
        }

        /** @brief Discovery is optional. Manual entry works even when the device list is unavailable. */
        public VpnStatus Inspect(CancellationToken token) {
            VpnStatus state = VpnStatus.Adapters();
            state.TailInstalled = VpnInstaller.Tailscale.App != null;
            state.WireInstalled = VpnInstaller.WireGuard.App != null;
            string tool = VpnInstaller.StatusTool;
            if (state.TailIp.Length != 0 && tool != null) {
                try { state.ReadStatus(RunTool(tool, token)); }
                catch (OperationCanceledException) { throw; }
                catch (Exception) {
                    state.Devices.Clear();
                    state.Notice = "Device list unavailable. Enter the Deck’s IP manually.";
                }
            }
            return state;
        }

        /** @brief Recheck ownership and availability immediately before a user-requested route test. */
        public string Measure(Endpoint peer, CancellationToken token) {
            string tool = VpnInstaller.StatusTool;
            if (tool == null || peer == null || !peer.Online || !HostConfig.Address(peer.Ip, true) ||
                !Inspect(token).Devices.Any(d => d.Ip == peer.Ip && d.Name == peer.Name && d.Online))
                throw new InvalidOperationException("This device is unavailable. Refresh the list to try again.");
            return RouteCheck.Summary(RunTool(tool, token, peer.Ip), peer.Ip);
        }

        /** @brief Use vendor interaction exclusively. Never request a password or import a tunnel. */
        public void Start(VpnInstaller app, bool install, Action<string> report, CancellationToken token) {
            if (install) app.Install(package, report, token);
            else app.Open();
        }
    }
}
