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
        private readonly Package paths; ///< This user's install.
        private readonly HostSession session; ///< Tracks only Suncat's Sunshine instance.
        private readonly EventWaitHandle bringToFront; ///< Another launch made by the same user.
        private readonly System.Windows.Forms.Timer watch; ///< Slow UI status check, off the stream path.
        private readonly NotifyIcon tray; ///< Only required while holding a virtual display.
        private readonly Label heading, details, status, virtualInfo, networkInfo; ///< Status copy.
        private readonly CheckBox virtualScreen, local; ///< Both settings require a choice.
        private readonly Button main, access, files, stop; ///< Context-sensitive controls.
        private readonly Bitmap scene, mark; ///< Embedded visuals.
        private readonly PictureBox banner; ///< Top application identity.
        private readonly bool driver; ///< Presence without modifying the driver.
        private CancellationTokenSource cancellation; ///< Cancels setup or an outstanding download.
        private Access selected; ///< Operator choices.
        private bool working, running, networkDirty, ready, silent; ///< Interaction state.
        private DateTime lastSeen; ///< Grace period for native host restarts.
        private string lastWarning; ///< Present a persistent driver warning once, including after resume.
        private string address; ///< Private Ethernet or Wi-Fi address, never collected remotely.

        /** @brief Construct the window. No installation or network changes happen here. */
        internal HostWindow(EventWaitHandle signal) : base(524, 626, "Suncat") {
            bringToFront = signal;
            paths = new Package(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Suncat"));
            session = new HostSession(paths);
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
            files = TextButton("Open host files", 165, 590, 194, OpenFiles);
            AcceptButton = main;
            virtualScreen.CheckedChanged += delegate { if (ready) RefreshView(); };
            local.CheckedChanged += delegate {
                if (!ready || silent) return;
                selected.Ethernet = local.Checked;
                networkDirty = true;
                RefreshView();
            };

            tray = new NotifyIcon { Text = "Suncat · headless host", Icon = Icon, Visible = false };
            tray.DoubleClick += delegate { RestoreWindow(); };
            tray.ContextMenu = new ContextMenu(new MenuItem[] {
                new MenuItem("Show Suncat", delegate { RestoreWindow(); }),
                new MenuItem("Open dashboard", delegate { OpenDashboard(); }),
                new MenuItem("-"),
                new MenuItem("Stop host", delegate { RestoreWindow(); StopClick(this, EventArgs.Empty); })
            });
            watch = new System.Windows.Forms.Timer { Interval = 1500 };
            watch.Tick += Inspect;
            running = session.FindRunning();
            ready = true;
            lastSeen = DateTime.UtcNow;
            RefreshView();
            watch.Start();
            FormClosing += BeforeClose;
            Shown += delegate {
                // Keep essential actions accessible on displays with a large text or DPI setting.
                var available = Screen.FromControl(this).WorkingArea;
                if (Height > available.Height || Width > available.Width) {
                    AutoScroll = true;
                    Size = new Size(Math.Min(Width, available.Width - 12), Math.Min(Height, available.Height - 12));
                    CenterToScreen();
                }
            };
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
            heading.Text = running ? "Your host is running" : installed ? "Start your host" : "Set up this PC";
            details.Text = running ?
                (address.Length == 0 ? "Use Add PC in Moonlight with this PC’s IP and port 48189." :
                    "In Moonlight, choose Add PC and enter " + address + ":48189. Enter the PIN in the dashboard.") :
                installed ? "Start your personal Sunshine host. Your games, dashboard login and paired devices stay on this PC." :
                "Suncat adds a portable Sunshine host to this Windows account. It downloads 36 MB and leaves Apollo installed.";
            virtualScreen.Enabled = !working && !running && driver;
            virtualInfo.Text = running && session.Headless ?
                "Suncat Panel is active. Close this window to keep it running in the tray." :
                driver ? "Use the installed SudoVDA virtual display. End any Apollo stream first." :
                "SudoVDA not detected. Use an active screen or an existing virtual display.";
            local.Enabled = !working && !running;
            networkInfo.Text = networkDirty && running ? "Changes pending. Reopen Network options to apply." :
                running || selected.Deck.Length > 0 ? selected.Summary :
                "Private Ethernet only. Windows asks for approval when adding firewall rules.";
            main.Enabled = !working;
            main.Text = working ? "Working…" : running ? "Open dashboard" : installed ? "Start Suncat" : "Install and start";
            main.Width = running ? stop.Left - main.Left - (int)(12 * banner.Width / 524f) : stop.Right - main.Left;
            stop.Visible = running;
            stop.Enabled = !working;
            files.Visible = Directory.Exists(paths.Config);
            access.Enabled = !working;
            tray.Visible = running && session.Headless;
            status.ForeColor = Muted;
            status.Text = running ?
                (networkDirty ? "Check your network choices before connecting." :
                 selected.Ethernet || selected.Deck.Length > 0 ? "Only this PC can administer the host." :
                    "If Moonlight can’t connect, choose Network options to allow it.") :
                networkDirty ? "Windows will ask for permission to apply your network choices." :
                "The dashboard opens at https://127.0.0.1:48190. Sunshine uses a self-signed certificate.";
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
            if (message.Length > 160)
                MessageBox.Show(this, message, "Suncat", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        /** @brief Serialize disruptive actions, return to the prior view on error and preserve install state. */
        private async Task Run(Action<CancellationToken> job) {
            if (working) return;
            working = true;
            cancellation = new CancellationTokenSource();
            RefreshView();
            Exception failed = null;
            try {
                await Task.Run(() => job(cancellation.Token));
            } catch (OperationCanceledException) {
                failed = new InvalidOperationException("Setup canceled. Open Suncat again to continue.");
            } catch (Exception ex) { failed = ex; }
            finally {
                cancellation.Dispose();
                cancellation = null;
                running = session.FindRunning();
                working = false;
                lastSeen = DateTime.UtcNow;
                RefreshView();
                if (failed != null) Alert(failed.Message);
            }
        }

        /** @brief Apply firewall changes only after the user selects them. No permanent elevation is needed. */
        private void UpdateRules() {
            if (!networkDirty) return;
            Report("Check the Windows prompt for Suncat’s streaming rules…");
            Firewall.Apply(paths, selected.Ethernet, selected.Deck);
            selected.Write(paths);
            networkDirty = false;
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

        /** @brief Open only the dashboard managed by the current user. */
        private void OpenDashboard() {
            try {
                if (session.DashboardReady()) HostSession.Browse(false);
                else Alert("The host is restarting or offline. Try again shortly.");
            } catch (Exception ex) { Alert(ex.Message); }
        }

        /** @brief Wait for explicit consent before bringing down the host and its monitor. */
        private async void StopClick(object sender, EventArgs args) {
            if (working || !running) return;
            if (MessageBox.Show(this, "Stop Suncat and disconnect players? Save your game first. Any Suncat virtual screen will close.",
                "Stop host", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            await Run(token => { Report("Waiting for Sunshine to exit…"); session.Stop(); });
        }

        /** @brief Use either the private LAN, a specified peer, both or no Suncat rules. */
        private async void EditAccess(object sender, EventArgs args) {
            bool installed = File.Exists(paths.Exe);
            using (var choices = new AccessWindow(selected, installed)) {
                if (choices.ShowDialog(this) != DialogResult.OK) return;
                selected = choices.Selected;
                silent = true;
                local.Checked = selected.Ethernet;
                silent = false;
                networkDirty = installed || selected.Ethernet || selected.Deck.Length > 0;
                RefreshView();
                if (installed) await Run(token => UpdateRules());
            }
        }

        /** @brief Reveal the per-user config without reading credentials into the UI. */
        private void OpenFiles(object sender, EventArgs args) {
            try { Process.Start(new ProcessStartInfo(paths.Config) { UseShellExecute = true }); }
            catch (Exception ex) { Alert(ex.Message); }
        }

        /** @brief Restore a tray window on an explicit user action. */
        private void RestoreWindow() {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        /** @brief Tolerate native restarts without losing a virtual monitor. */
        private void Inspect(object sender, EventArgs args) {
            if (bringToFront.WaitOne(0)) RestoreWindow();
            if (working || !running) return;
            if (session.FindRunning()) {
                lastSeen = DateTime.UtcNow;
                string warning = session.DisplayError;
                if (lastWarning != warning) {
                    lastWarning = warning;
                    if (warning != null) Alert(warning);
                    else RefreshView();
                }
            } else if ((DateTime.UtcNow - lastSeen).TotalSeconds > 60) {
                lastWarning = null;
                session.Release();
                running = false;
                RefreshView();
                if (!Visible) Close();
            }
        }

        /** @brief Hide only when needed for the display lease. Closing setup never stops a live game. */
        private void BeforeClose(object sender, FormClosingEventArgs e) {
            if (e.CloseReason != CloseReason.UserClosing) return;
            if (working) {
                if (MessageBox.Show(this, "Request cancellation? The launcher will finish any file changes already in progress.",
                    "Suncat", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    cancellation.Cancel();
                e.Cancel = true;
            } else if (running && session.Headless) {
                Hide();
                e.Cancel = true;
            }
        }

        /** @brief Dispose tray, timer, image and display resources owned by this launcher. */
        protected override void Dispose(bool disposing) {
            if (disposing) {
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
