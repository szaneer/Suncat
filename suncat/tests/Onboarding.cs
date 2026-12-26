/**
 * @file Onboarding.cs
 * @brief Offline form checks and a screen capture fixture. Included only in Suncat.Tests.exe.
 * The normal launcher has no preview mode. This fixture cannot start a VPN, approve rules or start Sunshine.
 */
using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace Suncat {
    /** @brief Deterministic vendor transitions in a synthetic Linux desktop. */
    internal sealed class Onboarding : IVpnProvider {
        private bool tailInstalled, wireInstalled, tailConnected, wireConnected; ///< Test-only transitions.
        private int tailOpens, wireOpens; ///< An explicit refresh follows simulated sign-in or activation.
        private int checks; ///< Total form checks.

        /** @brief Never execute an installer, vendor app or shell command. */
        public void Start(VpnInstaller app, bool install, Action<string> progress, CancellationToken token) {
            token.ThrowIfCancellationRequested();
            if (app == VpnInstaller.Tailscale) {
                if (install) tailInstalled = true;
                else if (tailInstalled) tailOpens = 1;
            } else if (app == VpnInstaller.WireGuard) {
                if (install) wireInstalled = true;
                else if (wireInstalled) wireOpens = 1;
            } else throw new InvalidOperationException();
        }

        /** @brief Supply a sample result after an explicit click only. */
        public string Measure(Endpoint peer, CancellationToken token) {
            token.ThrowIfCancellationRequested();
            if (!peer.Online || peer.Name != "Steam Deck") throw new InvalidOperationException("Wrong device.");
            return "Direct   ·   51 ms median   ·   58 ms peak   ·   5/5 replies.";
        }

        /** @brief Synthetic addresses. No network adapters or remote endpoints are queried. */
        public VpnStatus Inspect(CancellationToken token) {
            token.ThrowIfCancellationRequested();
            if (tailOpens > 0 && tailOpens++ > 1) tailConnected = true;
            if (wireOpens > 0 && wireOpens++ > 1) wireConnected = true;
            var live = new VpnStatus { TailInstalled = tailInstalled, WireInstalled = wireInstalled };
            if (tailConnected) {
                live.TailIp = "100.89.0.3";
                live.Devices.Add(new Endpoint("Steam Deck", "100.89.0.8"));
                live.Devices.Add(new Endpoint("Notebook", "100.89.0.7", false));
            }
            if (wireConnected) live.Tunnels.Add(new Endpoint("Home", "10.47.0.1"));
            return live;
        }

        /** @brief Use the real private controls in tests, keeping a test API out of the shipping build. */
        private static T Field<T>(Form form, string name) {
            return (T)form.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
        }

        /** @brief Fail on the first unexpected permission or action. */
        private void Check(bool value, string message) {
            if (!value) throw new InvalidOperationException("Onboarding check failed: " + message);
            checks++;
        }

        /** @brief Pump only the test UI until a local operation has completed. */
        private void Ready(AccessWindow window) {
            var timer = Stopwatch.StartNew();
            do {
                Application.DoEvents();
                if (timer.ElapsedMilliseconds > 5000) throw new TimeoutException("Network dialog did not settle.");
            } while (Field<CancellationTokenSource>(window, "work") != null);
        }

        /** @brief Exercise the native login strip with an inert browser substitute and no credentials. */
        private void DashboardRetry() {
            int retries = 0;
            var viewer = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(17,21,27) };
            using (var window = new Form { ClientSize = new Size(880, 460) })
            using (var frame = new DashboardFrame(viewer, () => retries++)) {
                window.Controls.Add(frame);
                window.Show();
                Application.DoEvents();
                var strip = frame.Controls.OfType<Panel>().Single(panel => panel != viewer);
                var action = strip.Controls.OfType<Button>().Single();
                Check(!action.Visible && viewer.Visible, "retry is absent during setup");
                Check(frame.Complete(false, 401, true, false), "do not close login window");
                Application.DoEvents();
                Check(viewer.Visible && action.Visible && action.Text == "Sign in again", "keep browser and offer retry");
                Check(!viewer.Bounds.IntersectsWith(strip.Bounds), "login hint leaves the WebView unobstructed");
                Check(!viewer.IsDisposed && retries == 0, "no automatic credential retry");
                Check(frame.Complete(false, 0, false, true) && action.Visible, "cancel keeps explicit retry");
                action.PerformClick();
                Check(retries == 1, "one requested retry");
                Check(frame.Complete(true, 200, false, false), "successful second navigation");
                Application.DoEvents();
                Check(!action.Visible && viewer.Bounds == frame.ClientRectangle, "successful login restores full view");
                Check(!frame.Complete(false, 500, false, false), "server error remains an error");
            }
            Check(viewer.IsDisposed, "closing still disposes the private viewer");
        }

        /** @brief Simulate failed panel discovery without touching a driver or starting a host. */
        private void PanelRecovery() {
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
            using (var host = new HostWindow(signal, this)) {
                var flags = BindingFlags.NonPublic | BindingFlags.Instance;
                typeof(HostWindow).GetField("driver", flags).SetValue(host, true);
                host.Show();
                Application.DoEvents();
                var toggle = Field<CheckBox>(host, "virtualScreen");
                var current = Field<Button>(host, "current");
                var files = Field<Button>(host, "files");
                var main = Field<Button>(host, "main");
                Check(host.Text == "Suncat " + Program.Release && !current.Visible, "normal window before display failure");
                toggle.Checked = true;
                files.Visible = true;
                var alert = typeof(HostWindow).GetMethod("Alert", flags);
                alert.Invoke(host, new object[] { PanelReport.Unmatched });
                Application.DoEvents();
                Check(main.Text == "Retry headless setup" && toggle.Checked, "headless mode remains selected after failure");
                Check(current.Visible && !files.Bounds.IntersectsWith(current.Bounds), "recovery actions are distinct");
                Check(Field<Label>(host, "status").Text == PanelReport.Unmatched, "display code without identifiers");
                host.Refresh();
                using (var shot = new Bitmap(host.ClientSize.Width, host.ClientSize.Height)) {
                    using (var graphics = Graphics.FromImage(shot))
                        graphics.CopyFromScreen(host.PointToScreen(Point.Empty), Point.Empty, host.ClientSize);
                    shot.Save("panel-recovery.png", System.Drawing.Imaging.ImageFormat.Png);
                }
                current.PerformClick();
                Application.DoEvents();
                Check(!toggle.Checked && !current.Visible && main.Enabled, "choose current screen");
                Check(!Field<bool>(host, "working") && !Field<bool>(host, "running"), "selection does not start streaming");
                Check(Field<Label>(host, "status").Text.Contains("Headless mode is off"), "confirmation before sharing");
                var tray = Field<NotifyIcon>(host,"tray");
                Check(tray.Visible, "tray available with no display lease");
                Check(Field<Button>(host,"manage").Enabled && Field<Button>(host,"manage").Visible, "dashboard without a display");
                Check(!Field<Button>(host,"manage").Bounds.IntersectsWith(main.Bounds), "independent modes");
                Check(!Field<Button>(host,"updates").Bounds.IntersectsWith(files.Bounds), "footer controls distinct");
                host.Hide();
                signal.Set();
                typeof(HostWindow).GetMethod("Inspect", flags).Invoke(host, new object[] { this, EventArgs.Empty });
                Application.DoEvents();
                Check(host.Visible && tray.Visible, "second launch restores from tray");
                using (var update = new UpdateWindow(new UpdateStore(Package.Current()), null, null, true, true)) {
                    update.Show(host);
                    Application.DoEvents();
                    Check(!Field<Button>(update, "repair").Enabled && Field<Button>(update, "check").Enabled, "no live repair");
                    Check(!Field<Button>(update, "download").Enabled, "no download before verification");
                    using (var shot = new Bitmap(update.ClientSize.Width, update.ClientSize.Height)) {
                        using (var graphics = Graphics.FromImage(shot))
                            graphics.CopyFromScreen(update.PointToScreen(Point.Empty), Point.Empty, update.ClientSize);
                        shot.Save("updates.png", System.Drawing.Imaging.ImageFormat.Png);
                    }
                    update.CheckedOnOpen(null, "Checked while already open.");
                    Check(Field<Label>(update, "detail").Text == "Checked while already open.", "late check reaches visible sheet");
                }
            }
        }

        /** @brief Exercise every transition before taking any screenshots. */
        private void Exercise() {
            DashboardRetry();
            PanelRecovery();
            using (var page = new AccessWindow(new Access(), false, this)) {
                page.Show(); Ready(page);
                var action = Field<Button>(page, "run");
                var refresh = Field<Button>(page, "refresh");
                var allow = Field<CheckBox>(page, "tail");
                var devices = Field<ComboBox>(page, "devices");
                var address = Field<TextBox>(page, "tailIp");
                var confirm = Field<Button>(page, "submit");
                Check(page.AcceptButton == null, "a selection in the list cannot submit firewall choices");
                Check(!allow.Checked && !allow.Enabled && !address.Enabled, "off by default");
                Check(action.Text == "Install Tailscale" && !tailInstalled, "no automatic install");
                action.PerformClick(); Ready(page);
                Check(action.Text == "Open Tailscale" && !allow.Enabled, "explicit installation");
                action.PerformClick(); Ready(page);
                Check(!allow.Enabled, "manual login required");
                refresh.PerformClick(); Ready(page);
                Check(allow.Enabled && !allow.Checked && address.Text == "", "connected does not grant access");
                allow.Checked = true;
                Check(devices.Enabled && devices.Items.Count == 3 && devices.SelectedIndex == 0, "no automatic selection");
                address.Text = "100.89.0.3";
                confirm.PerformClick();
                Check(page.Selected == null && page.DialogResult != DialogResult.OK, "reject PC as its own peer");
                devices.SelectedIndex = 1;
                Check(address.Text == "100.89.0.8", "device IP filled");
                address.Text = "10.1.2.4";
                Check(devices.SelectedIndex == 0, "manual override clears identity");
                confirm.PerformClick();
                Check(page.Selected == null, "wrong network");
                devices.SelectedIndex = 1;
                var second = Field<ComboBox>(page, "second");
                var secondIp = Field<TextBox>(page, "secondIp");
                Check(second.Visible && secondIp.Text == "", "no automatic second device");
                second.SelectedIndex = 1;
                confirm.PerformClick();
                Check(page.Selected == null, "do not repeat first device");
                second.SelectedIndex = 2;
                Check(secondIp.Text == "100.89.0.7", "explicit second peer");
                secondIp.Text = "100.89.0.3";
                confirm.PerformClick();
                Check(page.Selected == null && second.SelectedIndex == 0, "no self connection or stale label");
                second.SelectedIndex = 2;
                Field<Button>(page,"wireTab").PerformClick();
                var tunnel = Field<CheckBox>(page,"wire");
                Check(!tunnel.Enabled && action.Text == "Install WireGuard" && allow.Checked, "independent VPNs");
                action.PerformClick(); Ready(page);
                Check(action.Text == "Open WireGuard" && !tunnel.Enabled, "import in official manager");
                action.PerformClick(); Ready(page);
                refresh.PerformClick(); Ready(page);
                Check(!tunnel.Checked && tunnel.Enabled, "connection does not choose a peer");
                tunnel.Checked = true;
                Field<TextBox>(page,"wireIp").Text = "10.47.0.1";
                confirm.PerformClick();
                Check(page.Selected == null, "tunnel local address rejected");
                Field<TextBox>(page,"wireIp").Text = "10.47.0.2";
                Field<CheckBox>(page,"lan").Checked = true;
                confirm.PerformClick();
                Check(page.Selected != null && page.Selected.Ethernet && page.Selected.Deck == "100.89.0.8", "LAN and Tailscale");
                Check(page.Selected.Second == "100.89.0.7", "preserve both selected peers across tabs");
                Check(page.Selected.WireLocal == "10.47.0.1" && page.Selected.WirePeer == "10.47.0.2" &&
                    page.Selected.WireTunnel == "Home", "exact tunnel");
                var saved = page.Selected;
                using (var repeat = new AccessWindow(saved, true, this)) {
                    repeat.Show(); Ready(repeat);
                    var test = Field<Button>(repeat, "measure");
                    Check(test.Visible && test.Enabled, "offer test only after install");
                    test.PerformClick(); Ready(repeat);
                    Check(Field<Label>(repeat, "feedback").Text.StartsWith("Direct") && repeat.Selected == null, "no firewall action from test");
                    Field<ComboBox>(repeat,"devices").SelectedIndex = 2;
                    Check(!test.Visible, "offline device");
                    Field<TextBox>(repeat,"tailIp").Text = "100.64.1.2";
                    Check(!test.Visible, "no arbitrary IP probes");
                    repeat.Close();
                }
                using (var stale = new AccessWindow(saved, true, new Onboarding())) {
                    stale.Show(); Ready(stale);
                    var apply = Field<Button>(stale, "submit");
                    apply.PerformClick();
                    Check(stale.Selected == null, "missing adapters never silently broaden the policy");
                    Field<CheckBox>(stale,"tail").Checked = false;
                    Field<CheckBox>(stale,"wire").Checked = false;
                    Field<CheckBox>(stale,"lan").Checked = false;
                    apply.PerformClick();
                    Check(stale.Selected != null && !stale.Selected.Any, "remove even while disconnected");
                }
                Check(saved.Wire && saved.Deck.Length > 0, "original choices unchanged");
            }
            Console.WriteLine("Passed " + checks + " native onboarding checks.");
        }

        /** @brief Test-only desktop. The last click is intercepted before the actual installer could run. */
        internal static void Run(bool capture) {
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                throw new PlatformNotSupportedException("Run the fixture on a disposable Linux display only.");
            Application.EnableVisualStyles();
            if (!capture) { new Onboarding().Exercise(); return; }
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
            using (var desktop = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
                    Bounds = Screen.PrimaryScreen.Bounds, BackColor = Color.FromArgb(8,14,20), ShowInTaskbar = false })
            using (var host = new HostWindow(signal, new Onboarding())) {
                desktop.Show();
                Button start = Field<Button>(host,"main");
                // Never pass the last click through to an installation, even with keyboard input.
                var key = typeof(Control).GetFields(BindingFlags.Static | BindingFlags.NonPublic)
                    .First(k => k.Name.Equals("ClickEvent", StringComparison.OrdinalIgnoreCase));
                var storage = typeof(System.ComponentModel.Component).GetProperty("Events", BindingFlags.NonPublic | BindingFlags.Instance);
                var events = (System.ComponentModel.EventHandlerList)storage.GetValue(start, null);
                object click = key.GetValue(null);
                if (events[click] == null) throw new InvalidOperationException("Test click handler not found.");
                events.RemoveHandler(click, events[click]);
                if (events[click] != null) throw new InvalidOperationException("Test click handler still attached.");
                start.Click += delegate {
                    start.Enabled = false;
                    start.Text = "Working…";
                    Field<Label>(host,"status").Text = "Checking local Sunshine package…";
                    Console.WriteLine("End of native flow.");
                };
                host.Shown += delegate { Console.WriteLine("Native flow ready."); };
                Application.Run(host);
            }
        }
    }
}
