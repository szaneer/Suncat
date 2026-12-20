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
    internal static class Checks {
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
            File.WriteAllText("fixture-rules.ps1", Firewall.Rules(exe, sid, true, "100.99.1.15"), Package.Utf8);
        }

        /** @brief Verify the public SudoVDA structures, log parsing and wrong-display protection. */
        private static void MonitorRules() {
            byte[] data = DisplayLease.AddRequest();
            Require(data.Length == 56 && BitConverter.ToUInt32(data, 0) == 1280 &&
                BitConverter.ToUInt32(data, 4) == 800 && BitConverter.ToUInt32(data, 8) == 60000, "preferred display timing");
            Require(new Guid(data.Skip(12).Take(16).ToArray()) == DisplayLease.DisplayId, "monitor GUID");
            Require(Encoding.ASCII.GetString(data, 28, 14).TrimEnd('\0') == HostConfig.Monitor && data[41] == 0 && data[55] == 0,
                "name and serial boundaries");
            Require(DisplayLease.Supported(new byte[] { 0, 2, 1, 0 }), "current protocol");
            Require(!DisplayLease.Supported(new byte[] { 0, 3, 1, 0 }), "don't assume an untested driver interface");
            Require(!DisplayLease.Supported(new byte[] { 0, 1, 0, 0 }) && !DisplayLease.Supported(new byte[] { 1, 2, 1, 0 }), "unsupported protocol");
            string id = Guid.NewGuid().ToString("B");
            const string marker = "Info: Currently available display devices:\r\n";
            string target = "{\"device_id\":\"" + id + "\",\"friendly_name\":\"Suncat Panel  \",\"info\":null}";
            string physical = "{\"device_id\":\"" + Guid.NewGuid().ToString("B") + "\",\"friendly_name\":\"Physical Display\"}";
            string signal = marker + "[\r\n" + physical + "," + target + "\r\n]\r\n[2026-12-19 15:10:20.123]: Info: Sunshine";
            Require(HostConfig.FindMonitor(signal) == id, "native display report");
            Require(HostConfig.FindMonitor(marker + "[" + target + "," + target + "]") == null, "ambiguous display");
            Require(HostConfig.FindMonitor(signal + marker + "[]") == null, "ignore old display probe");
            Require(HostConfig.FindMonitor(marker + "[invalid]") == null, "incomplete probe");
            Require(HostConfig.FindMonitor(marker + "[" + physical + "]") == null, "never silently select another screen");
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
            File.WriteAllText(package.State, "{\"username\":\"temporary\"}");
            Require(!HostConfig.HasAccount(package.State), "incomplete account");
            string fake = "{\"username\":\"sample\",\"salt\":\"fixture\",\"password\":\"fixture\",\"root\":{\"named_devices\":[]}}";
            File.WriteAllText(package.State, fake);
            Require(HostConfig.HasAccount(package.State), "native account detected");
            string config = HostConfig.Defaults() + "max_bitrate = 50000\r\n";
            File.WriteAllText(package.DesktopConfig, config);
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
        }

        /** @brief Capture the real .NET setup forms in an isolated Xvfb session. */
        private static void FormsPreview() {
            System.Windows.Forms.Application.EnableVisualStyles();
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
            using (var window = new HostWindow(signal))
            using (var access = new AccessWindow(new Access(), false)) {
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
            if (argv.Length == 1 && argv[0] == "--forms") { FormsPreview(); return; }
            if (argv.Length != 1 || !File.Exists(argv[0]) || Path.GetFileName(argv[0]) != Package.Archive)
                throw new ArgumentException("Supply the original " + Package.Archive);
            string root = Path.Combine(Path.GetTempPath(), "Suncat-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try {
                Rules(root);
                MonitorRules();
                Install(root, Path.GetFullPath(argv[0]));
                Console.WriteLine("Passed " + checks + " Suncat installer assertions.");
            } finally { Directory.Delete(root, true); }
        }
    }
}
