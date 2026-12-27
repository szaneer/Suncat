/**
 * @file Program.cs
 * @brief Standard-user Windows session companion to the unchanged Suncat 0.2.2 launcher.
 */
using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

[assembly: AssemblyTitle("Suncat Session")]
[assembly: AssemblyDescription("Local display and controller checks for Suncat 0.2.2")]
[assembly: AssemblyCompany("Suncat contributors")]
[assembly: AssemblyCopyright("Suncat contributors · GPL-3.0-only")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Suncat {
    /** @brief One foreground helper per Windows session. No command line, install service or saved choices. */
    internal static class Program {
        internal const string Release = "0.2.2"; ///< Exact launcher version supported by this companion.
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool SetProcessDPIAware();

        /** @brief Start only on a signed-in interactive Windows desktop. */
        [STAThread]
        public static void Main() {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT || !Environment.Is64BitProcess || !Environment.UserInteractive) return;
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var identity = WindowsIdentity.GetCurrent()) {
                if (identity.IsSystem || new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) {
                    MessageBox.Show("Open Suncat Session normally in your Windows account. Only Windows and the driver installers may ask for elevation.", "Suncat Session");
                    return;
                }
            }
            bool first;
            using (var gate = new Mutex(false, @"Local\Suncat-Session-aab33114-3370-4c7a-b320-3a737fb49969", out first)) {
                if (!first) {
                    MessageBox.Show("Suncat Session is already open. Check the Windows taskbar.", "Suncat Session");
                    return;
                }
                using (var window = new SessionWindow(false)) Application.Run(window);
            }
        }
    }

    /** @brief Report the display and input separately. All system-changing actions require a click. */
    internal sealed class SessionWindow : Surface {
        private readonly Button refresh, start, display, driver, test, motion, layout; ///< Explicit controls.
        private readonly Label providerName, host, signal, rates, panel, bus, detail, note, heading; ///< Local observations.
        private readonly ComboBox provider; ///< Only known display drivers.
        private readonly CheckBox xbox; ///< Explicit opt-in for one host process when ViGEmBus is present.
        private readonly Timer input = new Timer { Interval = 33 }, watch = new Timer { Interval = 3000 }; ///< Visible input test and host ownership.
        private readonly Timer settle = new Timer { Interval = 1500 }; ///< Coalesce Windows display changes.
        private readonly HostSession session = new HostSession(Package.Current()); ///< Only the optional session launched here.
        private readonly bool fixture; ///< Never access Windows devices from the visual test harness.
        private SessionState state; ///< Refreshed state, checked again at launch.
        private CancellationTokenSource work; ///< At most one operation at a time.
        private InputCheck buttons; ///< Exists only while the operator is testing input.
        private DateTime end; ///< End of the short foreground input test.
        private bool owns; ///< Keep the display lease while the host we launched is alive.
        private bool transferring; ///< Prevent other work while Windows moves the foreground desktop.
        private bool observing; ///< Keep a lease during a native restart without taking control of a different process.
        private bool measuring; ///< Run a synthetic motion source only while its user-visible window is open.
        private bool follow; ///< Position the helper on the new virtual desktop once.
        private bool passed; ///< Completed two-press test, reset when starting a new session.
        private int retries; ///< Allow a short restart gap without dropping a live lease.

        /** @brief Create standard keyboard-accessible Windows controls at logical 96 DPI. */
        internal SessionWindow(bool preview) : base(608, 714, "Suncat Session 1.1.0") {
            fixture = preview;
            var logo = new PictureBox { Bounds = new Rectangle(27, 23, 43, 43), SizeMode = PictureBoxSizeMode.Zoom, Image = Artwork("mark.png") };
            Controls.Add(logo);
            Title("Suncat Session", 82, 21, 344, 44, 25, Ink, true);
            refresh = Action("Refresh", 452, 24, 126, (s, e) => Inspect());
            host = Title("Checking the launcher…", 31, 79, 548, 26, 15, Muted, false);
            Rule(117);
            heading = Title("Windows display", 30, 134, 548, 31, 20, Ink, true);
            signal = Title("", 31, 172, 548, 28, 17, Mint, true);
            rates = Title("", 31, 203, 548, 45, 15, Muted, false);
            panel = Title("", 31, 253, 548, 44, 15, Ink, false);
            provider = new ComboBox { Bounds = new Rectangle(31, 306, 288, 42), DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Raised, ForeColor = Ink, FlatStyle = FlatStyle.Flat,
                Font = Face(16, false), AccessibleName = "Virtual display driver", IntegralHeight = true };
            providerName = Title("", 31, 298, 304, 44, 15, Ink, true);
            Controls.Add(provider);
            display = Action("Display setup…", 342, 298, 236, (s, e) => Vendor(SetupFile.Display));
            layout = Action("Use on demand…", 342, 298, 236, (s, e) => ChangeLayout());
            layout.Visible = false;
            motion = Action("Check motion…", 342, 298, 236, (s, e) => Motion());
            motion.Visible = false;
            Rule(363);
            Title("Game controller", 30, 380, 548, 31, 20, Ink, true);
            bus = Title("", 31, 416, 548, 44, 15, Muted, false);
            test = Action("Test controller", 30, 467, 287, (s, e) => ToggleTest());
            driver = Action("Xbox setup…", 342, 467, 236, (s, e) => Vendor(SetupFile.Controller));
            xbox = Toggle("Enable Xbox 360 input", 342, 474, 236);
            xbox.AccessibleName = "Enable Xbox 360 input for this session";
            xbox.Visible = false;
            xbox.CheckedChanged += delegate {
                if (xbox.Enabled && xbox.Checked) Message("This session will accept gamepad input from paired clients through ViGEmBus. Your saved settings stay unchanged.", false);
                else if (xbox.Enabled && state != null && !owns) Message("Suncat will use your saved controller settings.", false);
            };
            detail = Title("During a stream, use the Deck’s gamepad layout.", 31, 523, 548, 42, 15, Muted, false);
            Rule(568);
            note = Title("", 31, 580, 548, 51, 15, Muted, false);
            start = Action("Start on virtual display", 30, 643, 548, (s, e) => StartOrStop(), true);
            provider.SelectedIndexChanged += delegate { if (state != null) EnableActions(); };
            input.Tick += TickInput;
            watch.Tick += TickHost;
            settle.Tick += delegate {
                if (work != null || measuring || buttons != null) return;
                settle.Stop();
                if (owns && !fixture) Inspect();
            };
            Deactivate += delegate { if (buttons != null) FinishTest("Test paused. Return here and start a new test.", false); };
            FormClosing += ClosingWindow;
            Shown += delegate { if (!fixture) Inspect(); };
            FormClosed += delegate {
                watch.Dispose();
                settle.Dispose();
                input.Dispose();
                session.Dispose();
                logo.Image.Dispose();
            };
            ResumeLayout();
        }

        /** @brief Refresh after a resolution change, hot unplug or return from Remote Desktop. */
        protected override void WndProc(ref Message message) {
            base.WndProc(ref message);
            if (message.Msg == 0x007e && owns && !fixture && !IsDisposed && settle != null) {
                settle.Stop();
                settle.Start();
            }
        }

        /** @brief Center the text inside a row, leaving room for a second line. */
        private Label Title(string text, int x, int y, int w, int h, int size, Color color, bool bold) {
            var label = Caption(text, x, y, w, h, size, color, bold);
            label.TextAlign = ContentAlignment.MiddleLeft;
            return label;
        }

        /** @brief Visual separation for independent operations. */
        private void Rule(int y) { Controls.Add(new Panel { Bounds = new Rectangle(31, y, 546, 1), BackColor = Color.FromArgb(51, 61, 72) }); }

        /** @brief Use native button focus, keyboard events and accessible text. */
        private Button Action(string title, int x, int y, int w, EventHandler handler, bool primary = false) {
            return ActionButton(title, x, y, w, primary ? 51 : 44, fixture ? null : handler, primary);
        }

        /** @brief Keep setup, refresh, controller input and session changes mutually exclusive. */
        private void EnableActions() {
            bool available = work == null && buttons == null && !transferring && !measuring;
            bool idle = available && state != null;
            refresh.Enabled = available;
            test.Enabled = idle || buttons != null;
            bool free = idle && !owns && !state.Running;
            bool vendor = (string)provider.SelectedItem == "Virtual Display Driver";
            bool canStart = free && state.Verified && (state.Console || state.Remote) &&
                (vendor ? state.Vdd && (!state.Console || state.Panel != null || state.Standby) : state.Sudo);
            layout.Visible = vendor && !owns && state != null && state.Console && state.Layout != null &&
                state.Verified && !state.Running;
            layout.Enabled = free && layout.Visible;
            if (layout.Visible) layout.Text = state.Standby ? "Extend now…" : "Use on demand…";
            if (free && state.Layout != null && state.Sudo) {
                panel.Text = !vendor ? "SudoVDA can create a separate screen for this host." :
                    state.Standby ? "Start connects the virtual screen. Stop returns it to standby." :
                    "Use on demand to connect this screen only while the virtual host runs.";
            }
            if (free && state.Console && state.Verified)
                start.Text = vendor && state.Standby ? "Start with temporary screen" : "Start on virtual display";
            driver.Enabled = free && state.Verified && !state.Bus;
            xbox.Enabled = free && state.Bus && state.Verified;
            display.Enabled = free && state.Verified && !state.Sudo && !state.Vdd;
            display.Visible = !owns && state != null && !state.Sudo && !state.Vdd;
            motion.Visible = owns;
            motion.Enabled = idle && owns && !observing && state.Console && state.Panel != null;
            start.Enabled = available && ((owns && !observing) || canStart || (idle && !owns &&
                ((!state.Verified && state.Bundled) || (state.LauncherOpen && (!state.Verified || state.Running)))));
            provider.Enabled = free && state.Sudo && state.Vdd;
            provider.Visible = provider.Enabled;
            providerName.Visible = !provider.Visible;
            string choice = provider.SelectedItem as string;
            providerName.Text = choice == null ? "Checking display…" : choice == "SudoVDA" ?
                "SudoVDA  ·  Temporary panel" : choice;
            start.Invalidate();
        }

        /** @brief Render observed facts only. The test harness injects fictional state through this method. */
        internal void Present(SessionState current, bool started) {
            state = current;
            owns = started;
            host.Text = (state.Verified ? "Suncat 0.2.2 verified" : "Open Suncat 0.2.2") + "    ·    " +
                (state.Running ? "Host running" : "Host idle") + "    ·    " + (state.Console ? "PC console" : state.Remote ? "Remote Desktop" : "Check sign-in");
            heading.Text = state.Borrowed ? "Temporary display" : state.Panel != null || state.Standby ? "Virtual display" : "Windows display";
            signal.Text = state.ScreenText;
            signal.ForeColor = state.Console && (!owns || state.Panel != null) ? Mint : Warn;
            rates.Text = state.ModeText;
            panel.Text = !state.Console && !state.Remote ? "Unlock this PC and refresh. Windows may be switching desktops." :
                !state.Console ? "Remote Desktop uses a separate display. Keep it connected if it’s your only way back in." :
                owns ? "Enable Optimize game settings in Moonlight to match the resolution. Check rendered fps in client statistics." :
                state.Standby ? "Start connects the virtual screen. Stop returns it to standby." :
                state.Layout != null && !state.Sudo ? "Use on demand to connect this screen only while the virtual host runs." :
                state.Sudo ? "SudoVDA can create a temporary screen. The stream requests its resolution, refresh rate and HDR mode." :
                state.Panel != null ? "The virtual monitor has its own desktop. The stream requests the display mode when it connects." :
                state.Vdd ? "Enable one virtual display in Virtual Driver Control and choose Extend in Windows. Then refresh." :
                "A virtual display is needed for headless streaming. Install it only with a working way back into this PC.";
            string old = provider.SelectedItem as string;
            provider.Items.Clear();
            if (state.Sudo) provider.Items.Add("SudoVDA");
            if (state.Vdd) provider.Items.Add("Virtual Display Driver");
            if (provider.Items.Count == 0) provider.Items.Add("No virtual driver detected");
            provider.SelectedIndex = old != null && provider.Items.Contains(old) ? provider.Items.IndexOf(old) : 0;
            bus.Text = state.Ticket;
            driver.Visible = !state.Bus;
            xbox.Visible = state.Bus;
            if (!state.Bus || (!owns && (state.Running || !state.Verified))) xbox.Checked = false;
            start.Text = observing ? "Waiting for host to stop" : owns ? "Stop virtual host…" : state.Console ? "Start on virtual display" : "Move this session to the PC…";
            if (!owns && (!state.Verified || state.Running) && state.LauncherOpen) start.Text = "Show Suncat";
            else if (!owns && !state.Verified && state.Bundled) start.Text = "Open Suncat 0.2.2";
            else if (!owns && !state.Console && !state.Remote) start.Text = "Waiting for desktop";
            string next = observing ? "The original process ended. For a restarted host, use Stop host in Suncat to release the panel." :
                owns && (!state.Console || state.Panel == null) ? "The virtual screen could not be verified. Stop the host and check the PC before continuing." :
                owns && state.Borrowed ? "Keep Session open. Stop the host here to return the screen to standby after playing." :
                owns ? "Connect in Moonlight. Keep Session open to hold the virtual display. Refresh to see the active mode." :
                !state.Verified && state.Bundled ? "Open the included launcher, then return and refresh. Leave the streaming host stopped for setup." :
                !state.Verified ? "In Suncat, choose Check now and Update to 0.2.2. Reopen the launcher after stopping the host." :
                state.Running ? "Finish playing and stop the host in Suncat before changing the display or installing drivers." :
                !state.Sudo && !state.Vdd ? "Choose Display setup. After the vendor app installs its driver, return here and refresh." :
                !state.Console ? "Moving disconnects Remote Desktop and can expose the signed-in PC locally. Review the warning before continuing." :
                state.Standby ? "Moonlight can request a resolution, refresh rate and HDR. Extend now keeps the screen active after you stop." :
                "Suncat starts on the verified panel. If you unplug a display, Sunshine can switch screens. Stop streaming first.";
            Message(next, owns && (!state.Console || state.Panel == null));
            if (owns && !fixture && follow && state.Panel != null && state.Console)
                follow = !MotionWindow.Place(this, state.Panel.Source, true);
            EnableActions();
        }

        /** @brief Display a short actionable result without dumping local configuration or session IDs. */
        private void Message(string text, bool warn) {
            note.ForeColor = warn ? Warn : Muted;
            note.Text = text;
        }

        /** @brief Dispatch status safely from a worker. */
        private void Status(string text) {
            if (!IsDisposed && IsHandleCreated) BeginInvoke((Action)(() => { if (!IsDisposed) Message(text, false); }));
        }

        /** @brief Do not infer a successful install from an installer launch or a UAC prompt. */
        private async void Inspect() {
            if (work != null || transferring || fixture || buttons != null) return;
            work = new CancellationTokenSource();
            EnableActions();
            try { Present(await Task.Run(() => SessionState.Read(session)), owns); }
            catch (Exception) { state = null; Message("Couldn’t read Windows display or host state. Check your sign-in, then refresh.", true); }
            finally { work.Dispose(); work = null; EnableActions(); }
        }

        /** @brief Launch an explicit, pinned vendor setup only while the host is stopped. */
        private async void Vendor(SetupFile file) {
            if (work != null || transferring || fixture || state == null || !state.Verified || owns || state.Running || buttons != null) return;
            bool video = file == SetupFile.Display;
            string extra = video ? "Open Dashboard in the vendor app and choose Download & install. Display changes can interrupt remote access. Keep a recovery connection available." :
                "ViGEmBus is a retired driver. It provides Xbox 360 and DualShock 4 emulation. Use it only if your existing gamepad support does not work.";
            if (!video && passed) extra = "The button check already passed. You may be able to skip this setup.\r\n\r\n" + extra;
            string prompt = file.Name + " (" + (int)Math.Ceiling(file.Bytes / 1048576.0) + " MiB) from GitHub.\r\n\r\n" +
                extra + "\r\n\r\nCheck that Windows shows " + file.Company + " as the publisher. Keep Windows security enabled. Open setup?";
            if (MessageBox.Show(this, prompt, "Open " + file.Name + "?", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            work = new CancellationTokenSource();
            EnableActions();
            try {
                HostConfig.CheckPorts();
                var progress = new Progress<int>(percent => Message(percent < 100 ?
                    "Downloading " + file.Name + "   " + percent + "%" : "Checking the package and Windows signature…", false));
                await file.Open(Package.Current(), ((IProgress<int>)progress).Report, work.Token);
                Message("Complete setup in the vendor window. Return here and choose Refresh when it finishes.", false);
            } catch (OperationCanceledException) { Message("Setup canceled. Your host is unchanged.", true); }
              catch (InvalidDataException error) { Message(error.Message, true); }
              catch (Exception) { Message("Setup did not open. Check your connection, Windows security and that the host has stopped.", true); }
            finally { work.Dispose(); work = null; EnableActions(); }
        }

        /** @brief Opt in to standby from the physical primary, or undo it without starting a host. */
        private async void ChangeLayout() {
            if (fixture || work != null || state == null || !layout.Visible || !layout.Enabled ||
                state.Layout == null || !state.Console || owns || state.Running) return;
            var current = state.Layout;
            bool connect = !current.Extended;
            string message = connect ?
                "Extend your desktop onto the virtual screen now? It will stay extended when Suncat stops." :
                "Disconnect the virtual screen now? Windows may move open windows to your main display. " +
                "Suncat will reconnect the virtual screen when you start a virtual host and release it on Stop.";
            if (MessageBox.Show(this, message + "\r\n\r\nKeep your main display connected and a way back into this PC. " +
                    "This change is for the current Windows session.", connect ? "Extend desktop now?" : "Use the screen on demand?",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            work = new CancellationTokenSource();
            EnableActions();
            Message(connect ? "Extending the desktop…" : "Putting the virtual screen on standby…", false);
            try {
                await Task.Run(() => {
                    HostSession.CheckInstall(Package.Current(), false);
                    current.Change(connect, () => !work.IsCancellationRequested && HostSession.CanChangeLayout());
                });
                Present(await Task.Run(() => SessionState.Read(session)), false);
            } catch (Exception error) {
                state = null;
                Message(error is InvalidOperationException ? error.Message : PanelLayout.Manual, true);
            } finally {
                work.Dispose();
                work = null;
                EnableActions();
            }
        }

        /** @brief Only this UI can start a virtual session or stop its own host. */
        private async void StartOrStop() {
            if (work != null || transferring || observing || fixture || (state == null && !owns) || buttons != null) return;
            bool sudo = (string)provider.SelectedItem == "SudoVDA";
            bool useXbox = !owns && xbox.Enabled && xbox.Checked;
            bool moving = !owns && !state.Console;
            PanelLayout standby = !owns && !sudo && state.Standby ? state.Layout : null;
            if (!owns && (!state.Verified || state.Running)) {
                try {
                    if (state.LauncherOpen && SessionState.Window(true)) return;
                    if (state.Bundled && SessionState.Bundle(AppDomain.CurrentDomain.BaseDirectory, true)) {
                        Message("Check the Suncat 0.2.2 title bar. Keep the host stopped and choose Refresh here.", false);
                        return;
                    }
                } catch (Exception) { /* Closed between the last inspection and this action. */ }
                Message("Open Suncat 0.2.2 normally, then choose Refresh here.", true);
                return;
            }
            if (owns) {
                if (MessageBox.Show(this, "This ends any current Moonlight stream and releases a temporary display. Stop now?",
                        "Stop the virtual host?", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            } else {
                if (!state.Verified || state.Running || (!state.Sudo && !state.Vdd)) return;
                if (!state.Console) {
                    try {
                        var move = DesktopSwitch.ConfirmAndReturn(this, sudo, useXbox);
                        transferring = true;
                        EnableActions();
                        if (!await move) return;
                    } catch (Win32Exception) { Message("Windows did not approve the move. Stay connected and check your access.", true); return; }
                      catch (InvalidOperationException error) { Message(error.Message, true); return; }
                      catch (Exception) { Message("Couldn’t verify the host and console. Sign in on the PC directly and refresh.", true); return; }
                      finally { transferring = false; EnableActions(); }
                }
            }
            work = new CancellationTokenSource();
            EnableActions();
            watch.Stop();
            try {
                if (owns) {
                    await Task.Run(() => session.StopPanel());
                    owns = false;
                    xbox.Checked = false;
                    passed = false;
                    detail.ForeColor = Muted;
                    detail.Text = "During a stream, use the Deck’s gamepad layout.";
                } else {
                    await Task.Run(() => session.StartPanel(sudo, useXbox, standby, moving, Status, work.Token));
                    owns = true;
                    follow = true;
                    passed = false;
                    detail.ForeColor = Muted;
                    detail.Text = "Connect in Moonlight. Then test the controller.";
                }
                retries = 0;
                Present(await Task.Run(() => SessionState.Read(session)), owns);
            } catch (OperationCanceledException) { Message("Start canceled. Refresh to check the host.", true); }
              catch (Exception error) {
                  owns = session.Attached();
                  if (owns) start.Text = "Stop virtual host…";
                  else state = null;
                  Message(error is InvalidOperationException || error is InvalidDataException ?
                      error.Message : "The display or host was unavailable. Check the console and Windows driver status.", true);
              } finally {
                work.Dispose();
                work = null;
                if (owns) watch.Start();
                EnableActions();
            }
        }

        /** @brief Handle an external stop from the launcher. Allow a brief Sunshine restart. */
        private async void TickHost(object sender, EventArgs args) {
            if (work != null || buttons != null || measuring || !owns) return;
            if (session.Attached()) { retries = 0; return; }
            if (session.HasLease) {
                if (!observing) {
                    observing = true;
                    start.Text = "Waiting for host to stop";
                    Message("Keeping the display during a possible restart. If the host returns, use Stop host in Suncat.", false);
                    EnableActions();
                }
                if (++retries < 20) return;
                using (var observer = new HostSession(Package.Current())) {
                    if (observer.FindRunning()) return;
                }
            }
            watch.Stop();
            observing = false;
            owns = false;
            xbox.Checked = false;
            passed = false;
            detail.ForeColor = Muted;
            detail.Text = "During a stream, use the Deck’s gamepad layout.";
            session.Release();
            if (session.Temporary) {
                work = new CancellationTokenSource();
                EnableActions();
                try { await Task.Run(() => session.ReturnScreen()); }
                catch (Exception) {
                    state = null;
                    Message("Host stopped. Check the virtual display in Windows before restarting.", true);
                    return;
                } finally { work.Dispose(); work = null; EnableActions(); }
            }
            Inspect();
        }

        /** @brief Give an otherwise idle desktop a short animation while Moonlight reports real delivered fps. */
        private void Motion() {
            if (!owns || measuring || observing || fixture || state == null || state.Panel == null || !state.Console) return;
            measuring = true;
            EnableActions();
            try {
                using (var window = new MotionWindow(state.Panel)) {
                    if (!MotionWindow.Place(window, state.Panel.Source, false)) throw new InvalidOperationException();
                    window.ShowDialog(this);
                    Message(window.Result, false);
                }
            } catch (Exception) { Message("Could not open the motion check. Refresh and verify the active virtual display.", true); }
            finally { measuring = false; EnableActions(); }
        }

        /** @brief Start or cancel a 25-second foreground-only input test. */
        private void ToggleTest() {
            if (buttons != null) { FinishTest("Controller check stopped.", false); return; }
            buttons = new InputCheck();
            passed = false;
            test.Text = "Cancel test";
            end = DateTime.UtcNow.AddSeconds(25);
            input.Start();
            EnableActions();
        }

        /** @brief Stop on success, focus loss, API failure or timeout. */
        private void TickInput(object sender, EventArgs args) {
            if (buttons == null) return;
            if (!ContainsFocus || DateTime.UtcNow >= end) {
                FinishTest("No two presses detected. Check the gamepad layout and driver.", false);
                return;
            }
            try {
                bool connected;
                if (buttons.Poll(out connected)) { FinishTest("Windows received two A presses on the same XInput controller.", true); return; }
                detail.ForeColor = Muted;
                detail.Text = connected ? "Press and release A twice on your Deck or Xbox controller." : "Waiting for XInput. Keep this window active during the stream.";
            } catch (Exception) { FinishTest("XInput is unavailable on this Windows session.", false); }
        }

        /** @brief Forget all slot state immediately. */
        private void FinishTest(string text, bool pass) {
            input.Stop();
            buttons = null;
            passed = pass;
            detail.Text = text;
            detail.ForeColor = pass ? Mint : Muted;
            test.Text = "Test controller";
            EnableActions();
        }

        /** @brief An accidental close must not drop the SudoVDA lease while someone is streaming. */
        private void ClosingWindow(object sender, FormClosingEventArgs e) {
            if (e.CloseReason != CloseReason.UserClosing || fixture) return;
            if (transferring) { e.Cancel = true; return; }
            if (work != null) { e.Cancel = true; work.Cancel(); return; }
            if (owns) { e.Cancel = true; WindowState = FormWindowState.Minimized; }
        }
    }
}
