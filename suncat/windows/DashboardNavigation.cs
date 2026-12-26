/**
 * @file DashboardNavigation.cs
 * @brief Handle WebView2's intermediate navigation events without destroying its sign-in prompt.
 */
using System;
using System.Drawing;
using System.Windows.Forms;

namespace Suncat {
    /** @brief Keep WebView2 alive until authentication completes, is retried, or the window closes. */
    internal sealed class DashboardNavigation {
        internal bool Waiting { get; private set; } ///< A 401 is a challenge, not a sign-out.

        /** @brief Permit only HTTP Basic on the already verified local Suncat process. Never supply credentials. */
        internal static bool MayPrompt(DashboardPin pin, string uri, string challenge) {
            if (String.IsNullOrEmpty(challenge) ||
                !(challenge.Equals("Basic", StringComparison.OrdinalIgnoreCase) ||
                  challenge.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))) return false;
            // Some runtime events report an origin without the root path. Accept only the exact local authority.
            if (uri == HostConfig.Dashboard.Substring(0, HostConfig.Dashboard.Length - 1)) uri += "/";
            return pin.Allows(uri);
        }

        /**
         * @brief Return false only for a terminal failure. WebView2 reports the initial 401 before showing its UI.
         * @param success Whether navigation succeeded.
         * @param status The main-resource HTTP status, or zero if unavailable.
         * @param needsCredentials The SDK's ValidAuthenticationCredentialsRequired status.
         * @param interrupted A deferred certificate decision or an interrupted navigation.
         * @return True while the viewer can continue. Repeated challenges must keep the native dialog alive.
         */
        internal bool Complete(bool success, int status, bool needsCredentials, bool interrupted) {
            if (needsCredentials || status == 401) {
                Waiting = true;
                return true;
            }
            if (success) {
                Waiting = false;
                return true;
            }
            return interrupted;
        }
    }

    /** @brief The browser owns the login fields. This local strip only reopens the verified destination. */
    internal sealed class DashboardFrame : Panel {
        private readonly Panel strip; ///< Visible only after a challenge and before a successful navigation.
        private readonly Button retry; ///< Explicit retry after dismissing the runtime's login prompt.
        private readonly DashboardNavigation navigation = new DashboardNavigation(); ///< Per-view login state.

        /** @brief Dock the message below the WebView, leaving the browser visible and focused. */
        internal DashboardFrame(Control browser, Action retryLogin) {
            Dock = DockStyle.Fill;
            BackColor = Color.FromArgb(17, 21, 27);
            var font = new Font("Segoe UI", 10);
            int unit = font.Height;
            strip = new Panel { Dock = DockStyle.Bottom, Visible = false, Height = unit * 5,
                BackColor = Color.FromArgb(27, 35, 44), Padding = new Padding(unit, unit, unit, unit) };
            var message = new Label {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false,
                Padding = new Padding(0, 0, unit, 0), Font = font, ForeColor = Color.FromArgb(236, 244, 249),
                Text = "Sign in with your Suncat account on this PC. If you closed the prompt, try again."
            };
            retry = new Button {
                Dock = DockStyle.Right, Width = unit * 9, Text = "Sign in again", UseMnemonic = false,
                AccessibleName = "Sign in again", FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 10, FontStyle.Bold), BackColor = Color.FromArgb(121, 242, 202),
                ForeColor = Color.FromArgb(10, 39, 35), UseVisualStyleBackColor = false
            };
            retry.FlatAppearance.BorderSize = 0;
            retry.Click += delegate { if (navigation.Waiting && !IsDisposed) retryLogin(); };
            strip.Controls.Add(message);
            strip.Controls.Add(retry);
            Controls.Add(browser);
            Controls.Add(strip);
        }

        /** @brief Update the strip without replacing the WebView or stealing focus from its prompt. */
        internal bool Complete(bool success, int status, bool needsCredentials, bool interrupted) {
            if (!navigation.Complete(success, status, needsCredentials, interrupted)) return false;
            strip.Visible = navigation.Waiting;
            return true;
        }
    }
}
