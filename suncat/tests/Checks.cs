/**
 * @file Checks.cs
 * @brief Portable checks for the signed-in user's setup logic. Does not run Sunshine or modify the firewall.
 */
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Suncat {
    /** @brief Exercise the actual package, filesystem, native packet layouts and config rules. */
    internal static partial class Checks {
        private static int checks; ///< Total successful assertions.

        /** @brief Require a condition with a diagnostic. */
        private static void Require(bool ok, string label) {
            if (!ok) throw new InvalidOperationException("Check failed: " + label);
            checks++;
        }

        /** @brief Assert invalid data is rejected at the public boundary. */
        private static void Reject<T>(Action action, string label) where T : Exception {
            try { action(); }
            catch (T) { checks++; return; }
            throw new InvalidOperationException("Expected rejection: " + label);
        }

        /** @brief Exercise archive and address validation without external network access. */
        private static void Rules(string root) {
            foreach (string path in new string[] { "../outside", "/tmp/x", "..\\host.exe", "foo/../../bad", "config/.", "http:x", "C:\\test", "a/b /c" })
                Reject<InvalidDataException>(() => Package.SafePath(root, path), path);
            Require(Package.SafePath(root, "one/two").EndsWith("two"), "valid path");
            string folder = root + Path.DirectorySeparatorChar;
            Package.CheckPath(folder, root);
            Require(Package.SafePath(folder, @"setup-test\Tailscale.msi") ==
                Path.Combine(root, "setup-test", "Tailscale.msi"), "installer path under a trailing separator");
            Reject<InvalidDataException>(() => Package.CheckPath(folder, root + "-other"), "similar sibling folder");
            Require(HostConfig.ValidateLan("10.15.1.73"), "10/8");
            Require(HostConfig.ValidateLan("172.31.5.55"), "private subnet");
            Require(!HostConfig.ValidateLan("172.32.1.1"), "public IP");
            Require(!HostConfig.ValidateLan("192.168.1.1\" onerror='alert()"), "HTML escaped");
            Require(!HostConfig.ValidateLan("127.0.0.1"), "loopback is not LAN");
            Require(!HostConfig.ValidateLan("192.168.1"), "short IPv4");
            foreach (string ip in new string[] { "100.64.0.1", "100.127.255.255" })
                Require(HostConfig.Address(ip, true), "tailnet IP");
            foreach (string ip in new string[] { "100.63.0.1", "100.128.0.1", "0.0.0.0/0", "100.64.1.1;exit", "*", "::1", "example.org" })
                Reject<ArgumentException>(() => Firewall.Rules("host", "S-1-5-21", false, ip), "invalid tailnet address");
            const string sid = "S-1-5-21-1278-1248";
            const string exe = @"C:\Users\O'Brian & Co\AppData\Local\Suncat\sunshine.exe";
            string local = Firewall.Rules(exe, sid, true, "");
            Require(!local.Contains("48190") && !local.Contains("Public") && !local.Contains("-Profile Any"), "no dashboard or public rules");
            Require(local.Contains("Private -InterfaceType Wired -RemoteAddress LocalSubnet"), "wired private only");
            Require(local.Contains("O''Brian & Co") && local.Contains("-Program $program"), "program-specific escaped path");
            Require(local.Contains("48184,48189,48210") && local.Contains("48198,48199,48200"), "native ports");
            string peer = Firewall.Rules(exe, sid, false, "100.119.5.6");
            Require(peer.Contains("-InterfaceAlias 'Tailscale' -RemoteAddress '100.119.5.6'") &&
                !peer.Contains("LocalSubnet") && !peer.Contains("48190"), "single peer only");
            string clear = Firewall.Rules(exe, sid, false, "");
            Require(clear.Contains("Remove-NetFirewallRule") && !clear.Contains("New-NetFirewallRule"), "remove owned rules");
            Reject<ArgumentException>(() => Firewall.Rules("host", "S-1-5-21;test", false, ""), "unsafe SID");
            Reject<ArgumentException>(() => Firewall.Rules("host\u2019.ps1", sid, false, ""), "smart quote path");
            string both = Firewall.Rules(exe, sid, true, "100.99.1.15", "deck-us", "10.47.0.1", "10.47.0.2");
            Require(both.Contains("-InterfaceAlias 'deck-us' -LocalAddress '10.47.0.1' -RemoteAddress '10.47.0.2'"), "literal wire scope");
            Require(!both.Contains("48190") && !both.Contains("Forwarding") && both.Contains("Get-NetAdapter"), "no router or admin rules");
            foreach (string bad in new [] {"", "Tailscale", "CON", "nul.txt", "port.", ".link", "WG;4", "*", "[]", "vpn'", "n\n", new string('a', 33)})
                Reject<ArgumentException>(() => Firewall.Rules(exe, sid, false, "", bad, "10.4.5.1", "10.4.5.2"), "unsafe interface alias");
            foreach (string bad in new [] {"", "10.4.5.1", "8.8.8.8", "100.80.0.1", "0.0.0.0/0", "*", "host", "192.168.4.1/24", "10.4.1.2\n"})
                Reject<ArgumentException>(() => Firewall.Rules(exe, sid, false, "", "vpn", "10.4.5.1", bad), "unsafe wire address");
            string two = Firewall.Rules(exe, sid, true, "100.99.1.15", "deck-us", "10.47.0.1", "10.47.0.2", "100.87.23.6");
            Require(two.Contains("-RemoteAddress '100.99.1.15','100.87.23.6'") && !two.Contains("48190"), "two exact Tailscale nodes");
            foreach (string bad in new[] { "100.99.1.15", "100.99.1.12/32", "100.87.23.7,100.87.23.6", "10.4.5.6", "100.99.1.1'" })
                Reject<ArgumentException>(() => Firewall.Rules(exe, sid, true, "100.99.1.15", second:bad), "unsafe second device");
            Reject<ArgumentException>(() => Firewall.Rules(exe, sid, true, "", second:"100.67.88.77"), "no second-only device");
            File.WriteAllText("fixture-rules.ps1", two, Package.Utf8);
        }

        /** @brief Verify package allowlists, local interface discovery and narrow peer suggestions. */
        private static void PrivateNetworks(string root) {
            foreach (var vendor in new[] { VpnInstaller.Tailscale, VpnInstaller.WireGuard }) {
                Require(Package.AllowedDownload(vendor.Source, new Uri(vendor.Source)), "fixed MSI link");
                Require(!Package.AllowedDownload(vendor.Source, new Uri(vendor.Source + ".new")), "unpinned URL");
                Require(!Package.AllowedDownload(Package.Source, new Uri(vendor.Source)), "cross-vendor redirect");
                using (var bad = new MemoryStream(new byte[] {1,2,3})) Require(!vendor.Matches(bad), "short MSI");
            }
            foreach (var url in new[] {"http://release-assets.githubusercontent.com/x", "https://github.com/a", "https://release-assets.githubusercontent.com.example.com/x",
                    "https://example.com@release-assets.githubusercontent.com/zip","https://release-assets.githubusercontent.com:4433/zip","file:///tmp/a"})
                Require(!Package.AllowedDownload(Package.Source, new Uri(url)), "unexpected redirect");
            Require(Package.AllowedDownload(Package.Source, new Uri(Package.Source)), "host source");
            Require(Package.AllowedDownload(Package.Source, new Uri("https://release-assets.githubusercontent.com/x?sig=fixture")), "github release CDN");
            string example = Path.Combine(root, "path with spaces", "vendor.msi");
            Require(VpnInstaller.Arguments(example) == "/i \"" + example + "\" /norestart", "interactive installation");
            foreach (var invalid in new[] {"relative.msi", example + "\" /quiet \"x.msi",example + ".exe",example + "\n.msi"})
                Reject<ArgumentException>(() => VpnInstaller.Arguments(invalid), "unexpected MSI path");
            var state = new VpnStatus();
            state.Adapter("Ethernet","WireGuard","192.168.1.1",true);
            state.Adapter("vpn","WireGuard Tunnel","8.8.8.8",true);
            state.Adapter("another","WireGuard Tunnel","10.5.1.1",false);
            state.Adapter("Tailscale","Tailscale Tunnel","192.168.1.1",true);
            state.Adapter("bad;alias","WireGuard Tunnel","10.5.1.1",true);
            Require(state.TailIp == "" && state.Tunnels.Count == 0, "skip invalid and inactive adapters");
            state.Adapter("Tailscale","Tailscale Tunnel","100.80.1.2",true);
            state.Adapter("deck-us","WireGuard Tunnel #2","10.47.0.1",true);
            Require(state.TailIp == "100.80.1.2" && state.Tunnels.Single().Name == "deck-us", "active VPNs");
            string json = @"{'BackendState':'Running','Self':{'UserID':90000000001,'TailscaleIPs':['100.80.1.2']},'Peer':{
                'a':{'UserID':90000000001,'HostName':'Test Deck','Online':true,'TailscaleIPs':['::1','100.67.1.8']},
                'b':{'UserID':90000000001,'HostName':'<bad>','Online':false,'TailscaleIPs':['100.67.1.7']},
                'c':{'UserID':90000000001,'Tags':['tag:server'],'TailscaleIPs':['100.67.1.6']},
                'd':{'UserID':7,'HostName':'Other user','TailscaleIPs':['100.67.1.5']},
                'e':{'UserID':90000000001,'HostName':'Bad IP','TailscaleIPs':['100.67.1.4/8']},
                'f':{'UserID':90000000001,'TailscaleIPs':['100.80.1.2']},
                'g':{'UserID':90000000001,'TailscaleIPs':['100.67.1.7']},
                'h':{'UserID':90000000001,'Expired':true,'TailscaleIPs':['100.67.1.9']},
                'i':{'UserID':90000000001,'ShareeNode':true,'TailscaleIPs':['100.67.1.10']},
                'j':{'UserID':90000000001,'AltSharerUserID':4,'TailscaleIPs':['100.67.1.11']},
                'k':{'UserID':90000000001,'InNetworkMap':false,'TailscaleIPs':['100.67.1.12']}}}".Replace('\'','"');
            state.ReadStatus(" \r\n\t" + json);
            Require(state.Devices.Count == 2, "filter unrelated, self, tagged, duplicate, invalid and expired devices");
            Require(state.Devices[0].Name == "Test Deck" && state.Devices[0].Ip == "100.67.1.8", "online device first");
            Require(state.Devices[1].Name == "Device" && state.Devices[1].ToString().Contains("Offline"), "safe untrusted name");
            foreach (string bad in new[] { json.Replace("Running","Stopped"), json.Replace("100.80.1.2","100.80.1.3"),
                    json.Replace("90000000001","0"), new string('x', VpnStatus.Limit + 1), "{broken", "null", "{}" }) {
                state.ReadStatus(bad);
                Require(state.Devices.Count == 0, "skip unrelated, invalid, oversized or offline status");
            }
            var package = new Package(root);
            string path = Path.Combine(root, "network.txt");
            File.WriteAllText(path, "LAN\r\n100.74.1.2");
            var access = Access.Read(package);
            Require(access.Ethernet && !access.Wire && access.Deck == "100.74.1.2", "legacy settings");
            access.Second = "100.77.21.1";
            access.Write(package);
            access = Access.Read(package);
            Require(!access.Wire && access.Second == "100.77.21.1", "two Tailscale devices without WireGuard");
            access.WireTunnel = "deck-us"; access.WireLocal = "10.47.0.1"; access.WirePeer = "10.47.0.2";
            access.Write(package);
            access = Access.Read(package);
            Require(access.Ethernet && access.Deck == "100.74.1.2" && access.Wire && access.WirePeer == "10.47.0.2", "two VPNs with LAN");
            Require(access.Address("192.168.1.4", state) == "192.168.1.4", "prefer private LAN");
            access.Ethernet = false;
            Require(access.Address("192.168.1.4", state) == state.TailIp, "prefer Tailscale when away");
            var hints = access.Meta(state);
            Require(access.Second == "100.77.21.1" && !hints.Contains(access.Second), "second device retained only on this PC");
            Require(hints.Contains("100.80.1.2") && hints.Contains("10.47.0.1") && hints.Contains("suncat-route"), "host hints");
            Require(!hints.Contains("deck-us") && !hints.Contains(access.Deck) && !hints.Contains(access.WirePeer), "no peer or alias hint");
            access.Deck = "";
            Require(access.Address("", state) == "10.47.0.1", "active WireGuard hint");
            state.Tunnels.Clear();
            Require(access.Meta(state) == "" && access.Address("", state) == "", "no stale WireGuard address");
            File.WriteAllText(path, "OFF\n100.67.1.2/24\nbad*\n10.47.0.1\n10.47.0.2");
            Require(!Access.Read(package).Any, "corrupt file");
            File.Delete(path);
        }

        /** @brief Reject incomplete samples and unknown paths. Never include a device or IP in output. */
        private static void Routes() {
            const string ip = "100.70.8.1";
            const string report = "pong from deck (100.70.8.1) via ";
            const string relay = report + "DERP(xyz) in 160ms\r\n";
            const string direct = report + "192.0.2.12:44556 in ";
            const string timeout = "ping \"100.70.8.1\" timed out\n";
            const string warm = relay + relay + timeout;
            const string run = direct + "56ms\n" + direct + "50ms\n" + direct + "57ms\n" + direct + "52ms\n" + direct + "51ms\n";
            Require(RouteCheck.Arguments(ip) == "ping --until-direct=false --c 8 --timeout=2s " + ip, "bounded foreground test");
            foreach (string invalid in new[] {"10.0.0.1", "name", "1.2.3.4;thing", "--all", "100.70.8.1/10", "", "::1"})
                Reject<ArgumentException>(() => RouteCheck.Arguments(invalid), "unexpected route target");
            string result = RouteCheck.Summary(warm + run, ip);
            Require(result.StartsWith("Direct") && result.Contains("52 ms median") && result.Contains("57 ms peak"), "ignore relay during initial negotiation");
            Require(!result.Contains(ip) && !result.Contains("192.0.2.") && !result.Contains("deck"), "no addresses or hostnames");
            Require(RouteCheck.Summary(warm + run.Replace("192.0.2.12:44556","[2001:db8::1]:32001"), ip).StartsWith("Direct"), "direct IPv6 endpoint");
            Require(RouteCheck.Summary(warm + run.Replace("192.0.2.12:44556","peer-relay(1)"), ip).StartsWith("Peer relay"), "peer relay");
            Require(RouteCheck.Summary(warm + run.Replace("192.0.2.12:44556","DERP(ord)"), ip).StartsWith("DERP relay"), "DERP");
            Require(RouteCheck.Summary(warm + run.Replace("192.0.2.12:44556","unknown:70"), ip).StartsWith("Unknown path"), "unknown cannot be direct");
            Require(RouteCheck.Summary(warm + run.Replace(direct + "56ms\n",relay),ip).StartsWith("Mixed path"), "route changed");
            Require(RouteCheck.Summary(warm + run.Replace(direct + "56ms\n",timeout),ip).Contains("4/5 replies"), "missed reply");
            Require(RouteCheck.Summary(warm + run.Replace("57ms","1.105s"), ip).Contains("1105 ms peak"), "fractional seconds");
            foreach (string broken in new [] {warm + run + relay, warm, run, warm + run.Replace(ip,"100.70.8.2"),
                warm + run.Replace("56ms","56s"), new string('x',16385), warm+timeout+timeout+timeout+timeout+timeout})
                Reject<InvalidDataException>(() => RouteCheck.Summary(broken, ip), "no misleading result");
        }

        /** @brief Verify the public SudoVDA structures, log parsing and wrong-display protection. */
        private static void MonitorRules() {
            byte[] data = DisplayLease.AddRequest();
            Require(data.Length == 56 && BitConverter.ToUInt32(data, 0) == 1280 &&
                BitConverter.ToUInt32(data, 4) == 800 && BitConverter.ToUInt32(data, 8) == 60000, "preferred display timing");
            Require(new Guid(data.Skip(12).Take(16).ToArray()) == DisplayLease.DisplayId, "monitor GUID");
            Require(Encoding.ASCII.GetString(data, 28, 14).TrimEnd(new char[] { '\0' }) == HostConfig.Monitor && data[41] == 0 && data[55] == 0,
                "name and serial boundaries");
            Require(DisplayLease.Supported(new byte[] { 0, 2, 1, 0 }), "current protocol");
            Require(!DisplayLease.Supported(new byte[] { 0, 3, 1, 0 }), "don't assume an untested driver interface");
            Require(!DisplayLease.Supported(new byte[] { 0, 1, 0, 0 }) && !DisplayLease.Supported(new byte[] { 1, 2, 1, 0 }), "unsupported protocol");
            string id = Guid.NewGuid().ToString("B");
            PanelTests();
            Require(HostConfig.Headless(id).Contains("output_name = " + id), "headless display");
            Require(HostConfig.Headless(id).Contains("dd_configuration_option = ensure_primary"), "preserve other displays");
            Require(!HostConfig.Defaults().Contains("ensure_primary"), "physical default");
            Reject<ArgumentException>(() => HostConfig.Headless("bad\r\nupnp = enabled"), "invalid display id");
            var table = new byte[28];
            table[0] = 1;
            table[8] = 127; table[11] = 1;
            table[12] = (byte)(48190 >> 8); table[13] = (byte)(48190 & 255);
            table[24] = 120;
            Require(HostSession.OwnsPort(table, 120, 48190, true), "local setup owner");
            Require(!HostSession.OwnsPort(table, 120, 48190, false), "no WAN confusion");
            Require(!HostSession.OwnsPort(table, 121, 48190, true), "other process rejected");
            Require(!HostSession.OwnsPort(table, 120, 48189, true), "other port rejected");
            table[8] = table[11] = 0;
            Require(HostSession.OwnsPort(table, 120, 48190, false), "all-interface listener");
            table[0] = 2;
            Require(!HostSession.OwnsPort(table, 120, 48190, false), "truncated TCP table");
            var ambiguous = new byte[52];
            table.CopyTo(ambiguous, 0);
            Array.Copy(table, 4, ambiguous, 28, 24);
            ambiguous[48] = 122;
            Require(!HostSession.OwnsPort(ambiguous, 120, 48190, false), "conflicting listener");
            ambiguous[36] = 1;
            Require(HostSession.OwnsPort(ambiguous, 120, 48190, false), "unrelated port");
            foreach (bool probe in new bool[] { false, true }) {
                foreach (bool headless in new bool[] { false, true }) {
                    string args = HostConfig.LaunchArguments(probe, headless);
                    Require(args.Contains("address_family=ipv4 origin_web_ui_allowed=pc upnp=disabled") &&
                        args.Contains("lan_encryption_mode=2 wan_encryption_mode=2"), "native restart overrides");
                    Require(args.Contains("bind_address=127.0.0.1") == probe, "probe-only binding");
                    Require(args.Contains("min_log_level=info") == probe, "probe enumeration even if host logging is disabled");
                    Require(args.Contains("headless.conf") == (headless && !probe), "correct display profile");
                }
            }
        }

        /** @brief Install the exact public ZIP, rerun, and verify preservation of user settings and secrets. */
        private static void Install(string root, string archive) {
            var package = new Package(root);
            using (var bogus = new MemoryStream(new byte[Package.ArchiveBytes]))
                Reject<InvalidDataException>(() => package.InstallArchive(bogus), "same-size corrupt archive");
            Require(!File.Exists(package.Exe), "bad ZIP not executed or extracted");
            package.Prepare(Path.GetDirectoryName(archive), "192.168.1.26", Console.WriteLine, CancellationToken.None);
            Require(File.Exists(Path.Combine(package.Home, "assets", "apps.json")), "stock apps");
            Require(File.Exists(Path.Combine(package.Web, "config.html")), "advanced settings retained");
            Require(File.Exists(Path.Combine(package.Web, "clients.html")), "clients page installed");
            Require(File.Exists(Path.Combine(root, "notices", "LICENSE.txt")), "included license");
            Require(File.ReadAllText(Path.Combine(package.Web,"index.html")).Contains("192.168.1.26"), "local address in authenticated HTML");
            foreach (string page in Directory.GetFiles(package.Web, "*.html"))
                Require(File.ReadAllText(page).Contains("name=\"suncat-managed\" content=\"1\""), "profile marker");
            string welcome = File.ReadAllText(Path.Combine(package.Web, "welcome.html"));
            Require(!welcome.Contains("192.168.1.26") && welcome.Contains("suncat-setup"), "welcome leaks no address");
            HostConfig.CheckProfile(package.DesktopConfig);
            Require(!HostConfig.HasAccount(package.State), "initial setup");
            PanelProfileTests(package);
            File.WriteAllText(package.State, "{\"username\":\"temporary\"}");
            Require(!HostConfig.HasAccount(package.State), "incomplete account");
            string fake = "{\"username\":\"sample\",\"salt\":\"fixture\",\"password\":\"fixture\",\"root\":{\"named_devices\":[]}}";
            File.WriteAllText(package.State, fake);
            Require(HostConfig.HasAccount(package.State), "native account detected");
            string config = HostConfig.Defaults() + "max_bitrate = 50000 # port = 123 # local comment\r\n";
            File.WriteAllText(package.DesktopConfig, config);
            HostConfig.CheckProfile(package.DesktopConfig);
            package.Prepare(Path.GetDirectoryName(archive), "bad", Console.WriteLine, CancellationToken.None);
            Require(File.ReadAllText(package.DesktopConfig) == config && File.ReadAllText(package.State) == fake, "settings and pairings preserved");
            Require(!File.ReadAllText(Path.Combine(package.Web, "welcome.html")).Contains("suncat-setup"), "setup tag removed");
            Require(!File.ReadAllText(Path.Combine(package.Web, "index.html")).Contains("192.168.1.26"), "stale hint removed");
            File.WriteAllText(package.DesktopConfig, config.Replace("= pc", "= wan"));
            Reject<InvalidDataException>(() => HostConfig.CheckProfile(package.DesktopConfig), "scope must stay local");
            foreach (string unsafeConfig in new string[] {
                    config.Replace("upnp = disabled","upnp = enabled"),
                    config.Replace("lan_encryption_mode = 2","lan_encryption_mode = 1"),
                    config.Replace("address_family = ipv4","address_family = both"),
                    config + "csrf_allowed_origins = [https://example.invalid]",
                    config + "cert = redirected.pem",
                    config + "pkey = redirected.pem",
                    config + "bind_address = 0.0.0.0"
                }) {
                File.WriteAllText(package.DesktopConfig, unsafeConfig);
                Reject<InvalidDataException>(() => HostConfig.CheckProfile(package.DesktopConfig), "portable access policy");
            }
            File.WriteAllText(package.DesktopConfig, config.Replace("upnp = disabled","").Replace("address_family = ipv4",""));
            HostConfig.CheckProfile(package.DesktopConfig);
            File.WriteAllText(package.DesktopConfig, config + "file_state = outside.json");
            Reject<InvalidDataException>(() => HostConfig.CheckProfile(package.DesktopConfig), "private state");
            File.WriteAllText(package.DesktopConfig, config + "port = 47989");
            Reject<InvalidDataException>(() => HostConfig.CheckProfile(package.DesktopConfig), "duplicate option");
            File.AppendAllText(package.Exe, "test corruption");
            Reject<InvalidDataException>(package.VerifyBinary, "changed executable");
            RepairTests(package, archive);
        }

        /** @brief Capture the real .NET setup forms in an isolated Xvfb session. */
        private static void FormsPreview() {
            System.Windows.Forms.Application.EnableVisualStyles();
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
            using (var window = new HostWindow(signal))
            using (var access = new AccessWindow(new Access(), false, new WindowsVpn(new Package(Path.GetTempPath())))) {
                foreach (var form in new System.Windows.Forms.Form[] { window, access }) {
                    form.Show();
                    System.Windows.Forms.Application.DoEvents();
                    form.Refresh();
                    using (var shot = new System.Drawing.Bitmap(form.Width, form.Height)) {
                        using (var g = System.Drawing.Graphics.FromImage(shot))
                            g.CopyFromScreen(form.Location, System.Drawing.Point.Empty, form.Size);
                        shot.Save(form == window ? "launcher.png" : "access.png", System.Drawing.Imaging.ImageFormat.Png);
                    }
                    form.Hide();
                }
            }
        }

        /** @brief Run in a new local test directory. No game, application or credentials are needed. */
        [STAThread]
        public static void Main(string[] argv) {
            if (argv.Length == 4 && (argv[0] == "--upgrade-from-original" || argv[0] == "--upgrade-preview")) {
                UpgradeFromOriginal(argv[1], argv[2], argv[3], argv[0] == "--upgrade-preview");
                return;
            }
            if (argv.Length == 3 && argv[0] == "--signed") {
                SignedDelivery(argv[1], argv[2]);
                return;
            }
            if (argv.Length == 3 && argv[0] == "--tls") {
                LocalTls(argv[1], Int32.Parse(argv[2]));
                return;
            }
            if (argv.Length == 3 && argv[0] == "--msi") {
                using (var tail = File.OpenRead(argv[1]))
                using (var wire = File.OpenRead(argv[2])) {
                    Require(VpnInstaller.Tailscale.Matches(tail), "verified Tailscale package");
                    Require(VpnInstaller.WireGuard.Matches(wire), "verified WireGuard package");
                    Console.WriteLine("Both optional vendor package hashes match.");
                }
                return;
            }
            if (argv.Length == 1 && (argv[0] == "--network-form" || argv[0] == "--walkthrough")) {
                Onboarding.Run(argv[0] == "--walkthrough");
                return;
            }
            if (argv.Length == 1 && argv[0] == "--forms") { FormsPreview(); return; }
            if (argv.Length != 1 || !File.Exists(argv[0]) || Path.GetFileName(argv[0]) != Package.Archive)
                throw new ArgumentException("Supply the original " + Package.Archive);
            string root = Path.Combine(Path.GetTempPath(), "Suncat-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try {
                Rules(root);
                PrivateNetworks(root);
                Routes();
                MonitorRules();
                WindowTrust(root);
                UpdateTests(root);
                Install(root, Path.GetFullPath(argv[0]));
                Console.WriteLine("Passed " + checks + " Suncat installer assertions.");
            } finally { Directory.Delete(root, true); }
        }
    }
}
