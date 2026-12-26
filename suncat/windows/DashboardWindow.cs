/**
 * @file DashboardWindow.cs
 * @brief A single window for setup, the transition to the real host, and authenticated pairing.
 */
using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Suncat {
    /** @brief Treat all client-supplied labels as untrusted. Never show a PIN on the lock screen. */
    internal sealed class PairAlert {
        internal readonly string Id, Caption; ///< Exact opaque request and a bounded notification label.

        /** @brief Construct a sanitized notification, retaining the request ID only in this process. */
        private PairAlert(string id, string caption) { Id = id; Caption = caption; }

        /** @brief Accept only the one notification format. No URLs, paths or commands cross the bridge. */
        internal static PairAlert Read(string message) {
            if (String.IsNullOrEmpty(message) || message.Length > 256) return null;
            string[] parts = message.Split(new[] { '|' });
            if (parts.Length != 4 || parts[0] != "pair" ||
                !Regex.IsMatch(parts[1], @"\A[a-f0-9]{32}\z")) return null;
            IPAddress ip;
            if (!IPAddress.TryParse(parts[2], out ip) || ip.ToString() != parts[2] ||
                ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return null;
            string name = parts[3].Trim();
            if (!Regex.IsMatch(name, @"\A[a-zA-Z0-9 _()\-]{1,42}\z") || name.Equals("roth", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("unknown", StringComparison.OrdinalIgnoreCase)) name = "Moonlight device";
            return new PairAlert(parts[1], name + "  ·  " + ip);
        }
    }

    /** @brief No WebView2 assembly is required to render an offline/error state. */
    internal sealed class DashboardWindow : Form {
        private readonly Package paths; ///< The original installed host.
        private readonly Action<string> notify, onError; ///< No external callback can supply shell commands.
        private readonly Label progress; ///< Shown throughout the probe-to-host transition.
        private IDashboard content; ///< Each change of server gets a new pin and session.
        private DashboardPin identity; ///< Revalidate the original listener before reusing a window.
        private int generation; ///< Discard late completions after close, failure or a host change.
        internal bool Loading { get; private set; } ///< An asynchronous open is already in progress.
        internal bool Setup { get; private set; } ///< Do not leave a completed Welcome page stranded.
        internal bool Connected { get { return content != null && !Loading; } } ///< A viewer exists.
        internal bool Reusable { get { return Connected && identity != null && identity.Allows(HostConfig.Dashboard); } } ///< The original process still serves this view.

        /** @brief Match the local dashboard's dark canvas while authenticating its server. */
        internal DashboardWindow(Package package, Icon icon, Action<string> pairing, Action<string> error) {
            paths = package;
            notify = pairing;
            onError = error;
            Icon = icon;
            Text = "Suncat · Dashboard";
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(1180, 790);
            BackColor = Color.FromArgb(17, 21, 27);
            progress = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
                Padding = new Padding(32), Font = new Font("Segoe UI", 12), ForeColor = Color.White, UseMnemonic = false };
            Controls.Add(progress);
            Shown += delegate {
                var available = Screen.FromControl(this).WorkingArea;
                if (Width > available.Width || Height > available.Height) WindowState = FormWindowState.Maximized;
            };
        }

        /** @brief Minimize to Suncat's tray icon, preserving the authenticated session for notifications. */
        protected override void OnResize(EventArgs e) {
            base.OnResize(e);
            if (Visible && WindowState == FormWindowState.Minimized) Hide();
        }

        /** @brief Restore without losing a partially completed form. */
        internal void Present() {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            if (!Visible) Show();
            Activate();
        }

        /** @brief Remove the former browser before the underlying listener can change. */
        internal void WaitForHost(string message) {
            generation++;
            identity = null;
            if (content != null) { content.Dispose(); content = null; }
            progress.Text = message;
            progress.Visible = true;
            Loading = false;
        }

        /** @brief Leave a readable explanation in both windows on failure, even if one is hidden. */
        private void Error(int attempt, string message) {
            if (attempt != generation || IsDisposed) return;
            WaitForHost(message);
            onError(message);
        }

        /** @brief Verify off the UI thread, then start a tightly scoped in-process WebView. */
        internal async Task Open(Func<bool> owner, bool welcome, bool pair, Action refresh = null) {
            WaitForHost("Checking the dashboard on this PC…");
            int attempt = generation;
            Loading = true;
            Setup = welcome;
            Text = welcome ? "Suncat · Set up your account" : "Suncat · Dashboard";
            Present();
            try {
                var pin = await Task.Run(() => {
                    var verified = DashboardPin.Verify(paths, owner);
                    if (refresh != null) refresh();
                    return verified;
                });
                if (attempt != generation || IsDisposed) return;
                identity = pin;
                DashboardRuntime.Load(paths);
                progress.Text = "Opening your dashboard…";
                content = DashboardRuntime.NewView(paths, message => {
                    // WebView2 event callbacks must return before their controller is disposed.
                    if (!IsDisposed && IsHandleCreated) BeginInvoke((Action)(() => Error(attempt, message)));
                }, notify);
                Controls.Add(content.Control);
                content.Control.BringToFront();
                await content.Open(pin, welcome ? "welcome" : pair ? "pin" : "");
                if (attempt != generation || IsDisposed) return;
                progress.Visible = false;
                Loading = false;
            } catch (Exception ex) {
                Error(attempt, ex is IOException || ex is InvalidDataException ? ex.Message :
                    "The dashboard couldn’t start. Check Microsoft Edge WebView2 Runtime in Windows Installed apps, then try again. (" +
                    ex.GetType().Name + ")");
            }
        }

        /** @brief The native timer triggers only small, authenticated pairing checks in a minimized view. */
        internal void CheckPairing() {
            if (Connected && !Setup && !Visible) content.CheckPairing();
        }

        /** @brief Reopen the existing page and select a still-pending request. */
        internal void Review(string id) {
            Present();
            if (Connected && !Setup) content.Review(id);
        }

        /** @brief Stop notifications and end the signed-in WebView session on close. */
        protected override void Dispose(bool disposing) {
            if (disposing) {
                generation++;
                if (content != null) { content.Dispose(); content = null; }
            }
            base.Dispose(disposing);
        }
    }
}
