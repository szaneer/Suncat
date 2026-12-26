/**
 * @file HostWindow.cs
 * @brief The portable Suncat setup, host launcher and optional headless tray companion.
 */
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Suncat {
    /** @brief One local window controls installation, network consent and opening the dashboard. */
    internal sealed class HostWindow : Surface {
        private readonly IVpnProvider networks; ///< Local provider, queried only when opening network options.
        private readonly Package paths; ///< This user's install.
        private readonly UpdateStore store; ///< Signed releases, staged only with user consent.
        private readonly CancellationTokenSource checks = new CancellationTokenSource(); ///< Stop background metadata checks at exit.
        private Release available; ///< Latest authentic, newer version only.
        private string checkResult; ///< Last release check or error, visible in Updates.
        private UpdateWindow openUpdates; ///< Receives a check already in progress when the sheet was opened.
        private bool checking; ///< Only one metadata read per active window.
        private readonly HostSession session; ///< Tracks only Suncat's Sunshine instance.
        private readonly EventWaitHandle bringToFront; ///< Another launch made by the same user.
        private readonly System.Windows.Forms.Timer watch; ///< Slow UI status check, off the stream path.
        private readonly NotifyIcon tray; ///< One Suncat icon for setup, local administration and streaming.
        private readonly MenuItem trayDashboard, trayPair, trayStop, trayExit; ///< Context-safe tray actions.
        private DashboardWindow dashboard; ///< One private viewer, reused during setup.
        private PairAlert request; ///< Notification target. Never holds a PIN or a credential.
        private DateTime lastAlert; ///< Bound the notification rate.
        private bool waitingAccount, exitRequested; ///< Dashboard-only setup and explicit exit.
        private string dashboardFailure; ///< Propagate a cancelled setup viewer's real failure.
        private readonly Label heading, details, status, virtualInfo, networkInfo; ///< Status copy.
        private readonly CheckBox virtualScreen, local; ///< Both settings require a choice.
        private readonly Button main, access, files, stop, current, manage, updates; ///< Context-sensitive controls.
        private readonly Bitmap scene, mark; ///< Embedded visuals.
        private readonly PictureBox banner; ///< Top application identity.
        private readonly bool driver; ///< Presence without modifying the driver.
        private CancellationTokenSource cancellation; ///< Cancels setup or an outstanding download.
        private Access selected; ///< Operator choices.
        private bool working, running, networkDirty, ready, silent; ///< Interaction state.
        private DateTime lastSeen; ///< Grace period for native host restarts.
        private string lastWarning; ///< Present a persistent driver warning once, including after resume.
        private string address; ///< Private Ethernet or Wi-Fi address, never collected remotely.
        private string direct; ///< Current direct Tailscale address, refreshed after resume or adapter changes.
        private DateTime nextRoutes, nextPairing; ///< Keep idle route and pairing checks small and infrequent.
        private bool adopted; ///< An installed older launcher may have left the host running with older assets.

        /** @brief Construct the window. No installation or network changes happen here. */
        internal HostWindow(EventWaitHandle signal, IVpnProvider provider = null, UpdateStore releases = null,
                            string startupIssue = null) : base(524, 626, "Suncat " + Program.Release) {
            bringToFront = signal;
            paths = Package.Current();
            store = releases ?? new UpdateStore(paths);
            networks = provider ?? new WindowsVpn(paths);
            session = new HostSession(paths, ShowSetup, FinishSetup);
            selected = Access.Read(paths);
            driver = DisplayLease.Find() != null;
            address = HostConfig.Lan();
            scene = Artwork("banner.png");
            mark = Artwork("mark.png");
            banner = new PictureBox { Bounds = new Rectangle(0, 0, 524, 184), Image = scene, SizeMode = PictureBoxSizeMode.StretchImage,
                AccessibleName = "Suncat", BackColor = Base };
            banner.Paint += DrawBrand;
            Controls.Add(banner);

            heading = Caption("", 27, 204, 468, 40, 24, Ink, true);
            details = Caption("", 28, 250, 465, 54, 14, Muted);
            virtualScreen = Toggle("Headless mode", 31, 314, 462);
            virtualInfo = Caption("", 72, 346, 417, 43, 14, Muted);
            local = Toggle("Allow home streaming", 31, 394, 296);
            local.Checked = selected.Ethernet;
            access = TextButton("Network options", 353, 390, 146, EditAccess);
            networkInfo = Caption("", 72, 426, 417, 43, 14, Muted);
            status = Caption("", 28, 476, 464, 56, 13, Muted);
            main = ActionButton("", 26, 536, 472, 54, Primary, true);
            stop = ActionButton("Stop host", 338, 536, 160, 54, StopClick);
            manage = ActionButton("Dashboard only", 322, 536, 176, 54, ManageClick);
            files = TextButton("Host files", 26, 590, 112, OpenFiles);
            current = TextButton("Use current screen", 12, 590, 182, UseCurrentScreen);
            updates = TextButton("Updates & repair", 310, 590, 201, EditUpdates);
            AcceptButton = main;
            virtualScreen.CheckedChanged += delegate { if (ready) RefreshView(); };
            local.CheckedChanged += delegate {
                if (!ready || silent) return;
                selected.Ethernet = local.Checked;
                networkDirty = true;
                RefreshView();
            };

            tray = new NotifyIcon { Text = "Suncat", Icon = Icon };
            tray.DoubleClick += delegate { RestoreWindow(); };
            tray.BalloonTipClicked += delegate { if (request != null) ReviewPairing(); else RestoreWindow(); };
            trayDashboard = new MenuItem("Open dashboard", delegate { OpenDashboard(); });
            trayPair = new MenuItem("Pair a device", delegate { ReviewPairing(); });
            trayStop = new MenuItem("Stop host", delegate { RestoreWindow(); StopClick(this, EventArgs.Empty); });
            trayExit = new MenuItem("Exit Suncat", delegate { ExitLauncher(); });
            tray.ContextMenu = new ContextMenu(new MenuItem[] {
                new MenuItem("Show Suncat", delegate { RestoreWindow(); }),
                trayDashboard, trayPair,
                new MenuItem("-"),
                new MenuItem("Updates and repair", delegate { RestoreWindow(); updates.PerformClick(); }),
                trayStop, trayExit
            });
            Resize += delegate { if (Visible && WindowState == FormWindowState.Minimized) Hide(); };
            watch = new System.Windows.Forms.Timer { Interval = 1500 };
            watch.Tick += Inspect;
            running = session.FindRunning();
            adopted = running;
            waitingAccount = running && session.LocalOnly && !HostConfig.HasAccount(paths.State);
            ready = true;
            lastSeen = DateTime.UtcNow;
            RefreshView();
            Shown += delegate {
                tray.Visible = true;
                if (releases == null) return;
                try {
                    store.Acknowledge();
                    if (startupIssue != null) Alert(startupIssue);
                    else if (store.Notice != null) status.Text = store.Notice;
                    Version waiting = store.Waiting();
                    if (waiting != null) updates.Text = "Update ready";
                    if (store.CheckOnOpen) CheckRelease();
                } catch (Exception ex) { Alert(ex.Message); }
            };
            watch.Start();
            FormClosing += BeforeClose;
            ResumeLayout();
        }

        /** @brief Draw only the static header at the current display scale. */
        private void DrawBrand(object sender, PaintEventArgs args) {
            var g = args.Graphics;
            float scale = banner.Width / 524f;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.ScaleTransform(scale, scale);
            g.DrawImage(mark, 26, 54, 45, 45);
            using (Font brand = Face(33, true))
            using (Brush white = new SolidBrush(Ink))
                g.DrawString("Suncat", brand, white, 73, 55);
            using (Font sub = Face(15, false))
            using (Brush grey = new SolidBrush(Color.FromArgb(206, 228, 229)))
                g.DrawString("Moonlight host", sub, grey, 28, 108);
        }

        /** @brief Update the native controls after an explicit action or process-state change. */
        private void RefreshView() {
            bool installed = File.Exists(paths.Exe);
            bool admin = running && session.LocalOnly;
            heading.Text = admin ? "Dashboard only" : running ? "Your host is running" : installed ? "Start your host" : "Set up this PC";
            var live = running && !admin ? VpnStatus.Adapters() : new VpnStatus();
            direct = live.TailIp;
            string target = running && !admin ? selected.Address(address, live) : "";
            details.Text = admin ? "Streaming is off. Manage your account and settings here. Stop the dashboard before starting a stream." : running ?
                (target.Length == 0 ? "Use Add PC in Moonlight with this PC’s IP and port 48189." :
                    "In Moonlight, choose Add PC and enter " + target + ":48189. Keep the dashboard open to receive pairing requests.") :
                SystemInformation.TerminalServerSession ? "Using Remote Desktop? Choose Dashboard only to sign in and manage settings without starting a stream." :
                installed ? "Start your personal Sunshine host. Your games, dashboard login and paired devices stay on this PC." :
                "Stream your games with Moonlight. Suncat downloads Sunshine (36 MiB) for this account and leaves Apollo installed.";
            virtualScreen.Enabled = !working && !running && driver;
            virtualInfo.Text = admin ? "No screen is captured in this mode. Your remote desktop stays connected." :
                running && session.Headless ?
                "Suncat Panel is active. Close this window to keep it running in the tray." :
                driver && SystemInformation.TerminalServerSession ?
                    "Remote Desktop can hide the PC’s displays. Keep your connection open." :
                driver ? "Create a separate SudoVDA display. Keep a way to reconnect before switching." :
                "Leave your monitor on for the first test. Headless mode needs the SudoVDA driver.";
            local.Enabled = !working && !running;
            networkInfo.Text = admin ? "Home and VPN streaming are inactive. Your saved network choices stay in place." :
                networkDirty && running ? "Changes pending. Reopen Network options to apply." :
                running || selected.Deck.Length > 0 || selected.Wire ? selected.Summary :
                "Private Ethernet only. Windows asks for approval when adding firewall rules.";
            main.Enabled = !working;
            main.Text = working ? "Working…" : running ? "Open dashboard" : installed ? "Start Suncat" : "Install and start";
            main.Width = (running ? stop.Left : manage.Left) - main.Left - (int)(12 * banner.Width / 524f);
            manage.Visible = !running;
            manage.Enabled = !working;
            stop.Visible = running;
            stop.Text = admin ? "Stop dashboard" : "Stop host";
            stop.Enabled = !working;
            files.Visible = Directory.Exists(paths.Config);
            current.Visible = false;
            files.Left = main.Left;
            updates.Enabled = !working;
            access.Enabled = !working && !admin;
            tray.Text = "Suncat · " + (admin ? "Dashboard only" : running ? "Host running" : working ? "Setting up" : "Streaming off");
            trayDashboard.Enabled = !working && running;
            trayPair.Enabled = !working && running && !admin;
            trayStop.Enabled = !working && running;
            trayStop.Text = stop.Text;
            trayExit.Enabled = !working && !running;
            trayExit.Text = running ? "Stop before exiting" : "Exit Suncat";
            status.ForeColor = Muted;
            if (admin) {
                status.Text = "Only this PC can connect. Minimize to keep Suncat in the system tray.";
                return;
            }
            status.Text = running ?
                (networkDirty ? "Check your network choices before connecting." :
                 live.TailIp.Length > 0 ? "Away from home? In Moonlight, add this PC directly over Tailscale at " + live.TailIp + ":48189." :
                 selected.Any ? "Only this PC can administer the host." :
                    "If Moonlight can’t connect, choose Network options to allow it.") :
                networkDirty ? "Windows will ask for permission to apply your network choices." :
                "Dashboard only keeps streaming off. Minimize Suncat to find it in the system tray.";
        }

        /** @brief Update progress on the UI thread from a background task. */
        private void Report(string message) {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke((Action)delegate {
                if (working) status.Text = message;
            });
        }

        /** @brief Present the exact failure without writing it to telemetry or cloud storage. */
        private void Alert(string message) {
            status.ForeColor = Warn;
            status.Text = message;
            if (!working && !running && virtualScreen.Checked && message.StartsWith("H0", StringComparison.Ordinal)) {
                heading.Text = "Check your display";
                details.Text = "Streaming is off. Choose Dashboard only to manage settings now, or try the virtual display from the PC’s main desktop.";
                main.Text = "Retry headless setup";
                files.Left = (banner.Width - files.Width) / 2;
                current.Visible = true;
            }
            if (message.Length > 160)
                MessageBox.Show(this, message, "Suncat", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        /** @brief Require another explicit Start before any physical or remote desktop is shared. */
        private void UseCurrentScreen(object sender, EventArgs args) {
            if (working || running) return;
            virtualScreen.Checked = false;
            status.Text = "Headless mode is off. Start Suncat to stream the current desktop.";
            main.Focus();
        }

        /** @brief Serialize disruptive actions, return to the prior view on error and preserve install state. */
        private async Task Run(Action<CancellationToken> job) {
            if (working) return;
            working = true;
            cancellation = new CancellationTokenSource();
            RefreshView();
            Exception failed = null;
            dashboardFailure = null;
            try {
                await Task.Run(() => job(cancellation.Token));
            } catch (OperationCanceledException) {
                failed = new InvalidOperationException(dashboardFailure ?? "Setup canceled. Choose Start to continue.");
            } catch (Exception ex) { failed = ex; }
            finally {
                cancellation.Dispose();
                cancellation = null;
                running = session.FindRunning();
                working = false;
                lastSeen = DateTime.UtcNow;
                RefreshView();
                if (failed != null) {
                    if (dashboard != null && dashboard.Setup) dashboard.Close();
                    RestoreWindow();
                    Alert(failed.Message);
                }
            }
        }

        /** @brief Apply firewall changes only after the user selects them. No permanent elevation is needed. */
        private void UpdateRules() {
            if (!networkDirty) return;
            Report("Check the Windows prompt for Suncat’s streaming rules…");
            Firewall.Apply(paths, selected);
            selected.Write(paths);
            networkDirty = false;
            address = HostConfig.Lan();
            paths.InstallWeb(address, false, true);
        }

        /** @brief Install or start without overwriting previously saved settings. */
        private async void Primary(object sender, EventArgs args) {
            if (working) return;
            if (running) { OpenDashboard(); return; }
            bool useVirtual = virtualScreen.Checked;
            bool started = false;
            await Run(token => {
                address = HostConfig.Lan();
                paths.Prepare(AppDomain.CurrentDomain.BaseDirectory, address, Report, token);
                token.ThrowIfCancellationRequested();
                UpdateRules();
                session.Start(useVirtual, address, Report, token);
                started = true;
            });
            if (started && running) OpenDashboard();
        }

        /** @brief Start an explicitly local dashboard, without opening firewall ports or adding displays. */
        private async void ManageClick(object sender, EventArgs args) {
            if (working || running) return;
            await Run(token => {
                paths.Prepare(AppDomain.CurrentDomain.BaseDirectory, "", Report, token, false, true);
                session.StartLocal(Report, token);
            });
            if (running && session.LocalOnly) {
                waitingAccount = !HostConfig.HasAccount(paths.State);
                OpenDashboard();
            }
        }

        /** @brief Keep the login entirely in WebView2. Closing the setup window cancels only the temporary probe. */
        private DashboardWindow Viewer() {
            if (dashboard == null || dashboard.IsDisposed) {
                dashboard = new DashboardWindow(paths, Icon, NotifyPairing, message => {
                    if (working && dashboard != null && dashboard.Setup && cancellation != null) {
                        dashboardFailure = message;
                        cancellation.Cancel();
                    } else Alert(message);
                });
                dashboard.FormClosed += delegate {
                    if (working && dashboard.Setup && cancellation != null) cancellation.Cancel();
                    request = null;
                    dashboard = null;
                };
            }
            return dashboard;
        }

        /** @brief Called on the startup worker. Never block the WinForms thread waiting for WebView2. */
        private void ShowSetup(Func<bool> owner) {
            Task opening = (Task)Invoke((Func<Task>)(() => Viewer().Open(owner, true, false)));
            opening.GetAwaiter().GetResult();
        }

        /** @brief Keep one visible window during the transition, with no stale browser tab or authenticated requests. */
        private void FinishSetup() {
            Invoke((Action)delegate {
                if (dashboard != null) dashboard.WaitForHost("Account created. Starting your host…");
            });
        }

        /** @brief Reuse an authenticated viewer. A setup-to-host transition requires a fresh identity. */
        private async void OpenDashboard(bool pair = false) {
            if (working || !running) return;
            try {
                var owner = session.DashboardOwner();
                var window = Viewer();
                if (window.Loading || (window.Reusable && window.Setup == waitingAccount)) {
                    if (pair) window.Review(request == null ? "" : request.Id);
                    else window.Present();
                    return;
                }
                // Adopt a running installation without restarting the host or changing its settings.
                bool localOnly = session.LocalOnly, setup = waitingAccount, install = adopted;
                await window.Open(owner, setup, pair, () => {
                    if (install || !localOnly) paths.InstallWeb(HostConfig.Lan(), setup, !install, localOnly);
                });
                if (window.Connected) adopted = false;
            } catch (Exception ex) { RestoreWindow(); Alert(ex.Message); }
        }

        /** @brief Never approve a request from a notification. Its only action is to open Review. */
        private void NotifyPairing(string message) {
            if (!running || session.LocalOnly || working) return;
            if (message == "no-pairing") { request = null; return; }
            var next = PairAlert.Read(message);
            if (next == null || (request != null && next.Id == request.Id) ||
                (DateTime.UtcNow - lastAlert).TotalSeconds < 8) return;
            request = next;
            lastAlert = DateTime.UtcNow;
            tray.ShowBalloonTip(9000, "Moonlight pairing request", next.Caption + Environment.NewLine +
                "Review this request in Suncat.", ToolTipIcon.Info);
        }

        /** @brief Reach the authenticated request list even if Windows suppressed a notification. */
        private void ReviewPairing() {
            if (running && !session.LocalOnly && !working) OpenDashboard(true);
        }

        /** @brief Wait for explicit consent before bringing down the host and its monitor. */
        private async void StopClick(object sender, EventArgs args) {
            if (working || !running) return;
            if (!session.LocalOnly && MessageBox.Show(this, "Stop Suncat and disconnect players? Save your game first. Any Suncat virtual screen will close.",
                "Stop host", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (dashboard != null) dashboard.Close();
            waitingAccount = false;
            request = null;
            await Run(token => { Report("Waiting for Sunshine to exit…"); session.Stop(); });
        }

        /** @brief Configure home access, one peer per selected VPN, or no Suncat rules. */
        private async void EditAccess(object sender, EventArgs args) {
            bool installed = File.Exists(paths.Exe);
            using (var choices = new AccessWindow(selected, installed, networks)) {
                if (choices.ShowDialog(this) != DialogResult.OK) return;
                selected = choices.Selected;
                silent = true;
                local.Checked = selected.Ethernet;
                silent = false;
                networkDirty = installed || selected.Any;
                RefreshView();
                if (installed) await Run(token => UpdateRules());
            }
        }

        /** @brief Reveal the per-user config without reading credentials into the UI. */
        private void OpenFiles(object sender, EventArgs args) {
            try { Process.Start(new ProcessStartInfo(paths.Config) { UseShellExecute = true }); }
            catch (Exception ex) { Alert(ex.Message); }
        }

        /** @brief A launch check sends no device identifiers or settings and downloads no code. */
        private async void CheckRelease() {
            if (checking) return;
            checking = true;
            try {
                var result = await Release.CheckOnline(checks.Token);
                if (IsDisposed) return;
                if (store.CanStage(result, Release.Running)) {
                    available = result;
                    updates.Text = "Update to " + result.Number;
                    if (request == null)
                        tray.ShowBalloonTip(8000, "Suncat " + result.Number + " is available",
                            "Choose Update in Suncat when you’re ready.", ToolTipIcon.Info);
                }
                checkResult = available == null ? "Checked just now. You have the latest release." : null;
            } catch (InvalidDataException ex) { checkResult = ex.Message; }
              catch (Exception) { checkResult = "Couldn’t reach GitHub. Your installed version works offline."; }
            finally {
                checking = false;
                if (openUpdates != null && !openUpdates.IsDisposed) openUpdates.CheckedOnOpen(available, checkResult);
            }
        }

        /** @brief Updates never stop a host. A repair needs both explicit consent and an idle installation. */
        private async void EditUpdates(object sender, EventArgs args) {
            if (working) return;
            try {
                using (var sheet = new UpdateWindow(store, available, checkResult, running,
                        Directory.Exists(Path.GetDirectoryName(paths.Home)))) {
                    openUpdates = sheet;
                    try { sheet.ShowDialog(this); }
                    finally { openUpdates = null; }
                    if (sheet.Available != null && (available == null || available.Number < sheet.Available.Number))
                        available = sheet.Available;
                    if (available != null && !store.CanStage(available, Release.Running)) available = null;
                    checkResult = sheet.Result ?? checkResult;
                    updates.Text = store.Waiting() != null ? "Update ready" :
                        available == null ? "Updates & repair" : "Update to " + available.Number;
                    if (!sheet.Repair || running || session.FindRunning()) return;
                }
                bool repaired = false;
                await Run(token => {
                    paths.Prepare(AppDomain.CurrentDomain.BaseDirectory, HostConfig.Lan(), Report, token, true);
                    repaired = true;
                });
                if (repaired) status.Text = "Host files repaired. Your settings, account and paired devices are unchanged.";
            } catch (Exception ex) { Alert(ex.Message); }
        }

        /** @brief Restore a tray window on an explicit user action. */
        private void RestoreWindow() {
            WindowState = FormWindowState.Normal;
            Show();
            Activate();
        }

        /** @brief Only an idle launcher can quit from the tray. Stopping a live host is always explicit. */
        private void ExitLauncher() {
            if (working || running) { RestoreWindow(); return; }
            exitRequested = true;
            Close();
        }

        /** @brief Tolerate native restarts without losing a virtual monitor. */
        private void Inspect(object sender, EventArgs args) {
            if (bringToFront.WaitOne(0)) RestoreWindow();
            if (working || !running) return;
            if (session.FindRunning()) {
                lastSeen = DateTime.UtcNow;
                if (waitingAccount && session.LocalOnly && HostConfig.HasAccount(paths.State)) {
                    waitingAccount = false;
                    if (dashboard != null && dashboard.Setup) OpenDashboard();
                }
                if (dashboard != null && !session.LocalOnly && !waitingAccount && lastSeen >= nextPairing) {
                    nextPairing = lastSeen.AddSeconds(3);
                    dashboard.CheckPairing();
                }
                if (!session.LocalOnly && lastSeen >= nextRoutes) {
                    nextRoutes = lastSeen.AddSeconds(20);
                    string lan = HostConfig.Lan();
                    if (lastWarning == null && (address != lan || direct != VpnStatus.Adapters().TailIp)) {
                        address = lan;
                        RefreshView();
                    }
                }
                string warning = session.DisplayError;
                if (lastWarning != warning) {
                    lastWarning = warning;
                    if (warning != null) Alert(warning);
                    else RefreshView();
                }
            } else if ((DateTime.UtcNow - lastSeen).TotalSeconds > 60) {
                lastWarning = null;
                if (dashboard != null) dashboard.Close();
                waitingAccount = false;
                session.Release();
                running = false;
                RefreshView();
            }
        }

        /** @brief A running host remains available in the tray, including without a virtual display. */
        private void BeforeClose(object sender, FormClosingEventArgs e) {
            if (e.CloseReason != CloseReason.UserClosing || exitRequested) return;
            if (working) {
                if (MessageBox.Show(this, "Request cancellation? The launcher will finish any file changes already in progress.",
                    "Suncat", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    cancellation.Cancel();
                e.Cancel = true;
            } else if (running) {
                Hide();
                e.Cancel = true;
            }
        }

        /** @brief Dispose tray, timer, image and display resources owned by this launcher. */
        protected override void Dispose(bool disposing) {
            if (disposing) {
                if (!checks.IsCancellationRequested) { checks.Cancel(); checks.Dispose(); }
                if (dashboard != null) dashboard.Dispose();
                if (watch != null) watch.Dispose();
                if (tray != null) { tray.Visible = false; tray.Dispose(); }
                if (session != null) session.Dispose();
                if (scene != null) scene.Dispose();
                if (mark != null) mark.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
