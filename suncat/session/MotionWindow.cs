/**
 * @file MotionWindow.cs
 * @brief A bounded, local SDR animation for comparing a moving desktop with Moonlight's render statistics.
 */
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Suncat {
    /** @brief This counts drawing submissions. Only the client can measure decoded or displayed frames. */
    internal sealed class MotionWindow : Surface {
        private readonly Track track; ///< The only region redrawn on each tick.
        private readonly Label counter; ///< Human-readable local diagnostics.
        private readonly string source; ///< Active virtual GDI source at the time of the click.
        private bool ended; ///< Guard continuations after dismissal or a display transition.
        internal string Result = "Motion check stopped. Compare the delivered frame rate in Moonlight."; ///< No client FPS estimate.
        private const int Duration = 20; ///< Never run a background benchmark.

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("dwmapi.dll", ExactSpelling = true)]
        private static extern int DwmFlush();

        /** @brief Size the test for the current desktop. Do not touch the system mode or steal keyboard focus. */
        internal MotionWindow(Output panel) : base(708, 418, "Suncat · Motion check") {
            source = panel.Source;
            Caption("Motion check", 30, 22, 640, 35, 24, Ink, true);
            Caption(panel.Summary(), 31, 63, 640, 24, 16, Mint, true);
            track = new Track { Bounds = new Rectangle(32, 102, 644, 154), AccessibleName = "Moving marker" };
            Controls.Add(track);
            counter = Caption("Starting…", 31, 276, 640, 28, 16, Ink, true);
            Caption("Watch rendered fps in Moonlight. This SDR animation only measures how often Windows redraws it.",
                31, 316, 445, 68, 15, Muted);
            CancelButton = ActionButton("End check", 506, 318, 170, 46, (s, e) => Close());
            FormClosed += delegate { ended = true; };
            Shown += Run;
            ResumeLayout();
        }

        /** @brief Center a utility window on the matching GDI output. Never guess another screen. */
        internal static bool Place(Form form, string name, bool primary) {
            var screen = Screen.AllScreens.FirstOrDefault(s => (!primary || s.Primary) &&
                String.Equals(name, s.DeviceName, StringComparison.OrdinalIgnoreCase));
            if (screen == null || form.WindowState != FormWindowState.Normal) return false;
            var area = screen.WorkingArea;
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(area.Left + Math.Max(0, (area.Width - form.Width) / 2),
                area.Top + Math.Max(0, (area.Height - form.Height) / 2));
            return true;
        }

        /** @brief Stop if the user moves to another desktop, changes monitors or ends the check. */
        private async void Run(object sender, EventArgs args) {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            try {
                if (!Place(this, source, false) || !Screens.OnConsole()) { Close(); return; }
                var watch = Stopwatch.StartNew();
                int draws = 0, previous = -1;
                double now = 0;
                while (!ended && !IsDisposed && Visible && WindowState == FormWindowState.Normal &&
                    (now = watch.Elapsed.TotalSeconds) < Duration) {
                    if ((int)now != previous) {
                        previous = (int)now;
                        if (!Screens.OnConsole() || !String.Equals(Screen.FromControl(this).DeviceName, source, StringComparison.OrdinalIgnoreCase)) {
                            Result = "The desktop changed. Refresh and confirm the active display.";
                            break;
                        }
                        counter.Text = (Duration - previous) + " seconds left    ·    " + Rate(now, draws);
                    }
                    track.Frame(now);
                    ++draws;
                    var before = watch.Elapsed.TotalMilliseconds;
                    int hr = await Task.Run(() => DwmFlush());
                    if (hr != 0) { Result = "The Windows compositor is unavailable. Refresh the display and try again."; break; }
                    // Bound CPU use on drivers that return immediately without waiting for a refresh.
                    if (watch.Elapsed.TotalMilliseconds - before < 3) await Task.Delay(4);
                }
                if (now >= Duration) Result = Rate(now, draws) + ". Check rendered fps in Moonlight for the actual stream.";
            } catch (Exception) { Result = "Couldn’t measure redraws. Check the current virtual display."; }
            finally { if (!IsDisposed && !ended) Close(); }
        }

        /** @brief Use the actual elapsed wall time and avoid startup readings. */
        internal static string Rate(double seconds, int count) {
            return seconds < 1 || count < 1 ? "Measuring Windows redraws…" :
                (count / seconds).ToString("0.0", CultureInfo.InvariantCulture) + " Windows redraws/s";
        }

        /** @brief A smooth constant-period sweep, bounded away from the edges. */
        internal static double Phase(double seconds) { return .5 - .5 * Math.Cos(seconds * Math.PI / 1.5); }

        /** @brief Draw a calibrated moving marker without screenshots or access to game pixels. */
        private sealed class Track : Control {
            private double time; ///< Elapsed seconds.
            /** @brief Use the compositor's back buffer and repaint only this child. */
            internal Track() { DoubleBuffered = true; BackColor = Raised; TabStop = false; }

            /** @brief Present one position synchronously before the next DwmFlush call. */
            internal void Frame(double seconds) { time = seconds; Refresh(); }

            /** @brief Fixed tick marks and a short trail make repeated frames easy to spot. */
            protected override void OnPaint(PaintEventArgs e) {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float gap = Height * .21f, middle = Height * .5f, span = Width - 2 * gap;
                using (var fill = new LinearGradientBrush(ClientRectangle, Color.FromArgb(23, 34, 46),
                        Color.FromArgb(18, 52, 57), LinearGradientMode.Horizontal))
                    g.FillRectangle(fill, ClientRectangle);
                using (var ticks = new Pen(Color.FromArgb(103, 140, 147), 1f)) {
                    for (int i = 0; i <= 40; i++) {
                        float x = gap + i * span / 40;
                        float height = i % 5 == 0 ? Height * .09f : Height * .038f;
                        g.DrawLine(ticks, x, Height * .12f, x, Height * .12f + height);
                        g.DrawLine(ticks, x, Height * .88f, x, Height * .88f - height);
                    }
                }
                using (var brush = new SolidBrush(Mint)) {
                    for (int i = 14; i >= 0; i--) {
                        float x = gap + (float)Phase(time - i * .016) * span;
                        float r = Height * (.105f - i * .005f);
                        brush.Color = i == 0 ? Mint : Color.FromArgb(135 - i * 9, Mint);
                        g.FillEllipse(brush, x - r, middle - r, 2 * r, 2 * r);
                    }
                }
            }
        }
    }
}
