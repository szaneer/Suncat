/**
 * @file Program.cs
 * @brief Windows entry point and the lightweight native controls shared by setup and network options.
 */
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Suncat")]
[assembly: AssemblyProduct("Suncat")]
[assembly: AssemblyDescription("Suncat · Moonlight-compatible Sunshine host")]
[assembly: AssemblyVersion(Suncat.Program.Release + ".0")]
[assembly: AssemblyFileVersion(Suncat.Program.Release + ".0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyCopyright("Suncat contributors · GPL-3.0-only")]

namespace Suncat {
    /** @brief Open one launcher in the current interactive Windows session. */
    internal static class Program {
        internal const string Release = "0.2.0"; ///< Visible launcher version, independent of the pinned host.

        /** @brief Let WinForms scale from the interactive user's system DPI. */
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        /** @brief A second launch brings the existing window back from the tray. */
        [STAThread]
        private static void Main() {
            bool windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
            if (windows) SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (!windows) {
                MessageBox.Show("Suncat's portable host requires Windows 11 x64.", "Suncat");
                return;
            }
            try { Start(); }
            catch (Exception error) {
                MessageBox.Show(error.Message, "Suncat", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        /** @brief The next process waits for the bootstrapper's wake handle to close before becoming the launcher. */
        private static void Start() {
            const string instance = @"Local\Suncat-5269e60e-1794-4f4b-9d07-9fa466569e3b";
            using (var gate = new Mutex(false, instance + "-startup")) {
                bool held = false, first;
                try {
                    try { held = gate.WaitOne(TimeSpan.FromSeconds(45)); }
                    catch (AbandonedMutexException) { held = true; }
                    if (!held) throw new TimeoutException("Another Suncat window is still starting.");
                    using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, instance, out first)) {
                        if (!first) { wake.Set(); return; }
                        var updates = new UpdateStore(Package.Current());
                        string issue = null;
                        try {
                            if (updates.Redirect(new Version(Release), Application.ExecutablePath, UpdateStore.HostBusy, UpdateStore.Start)) return;
                        } catch (Exception) {
                            issue = "Suncat could not verify its saved update. Opening this copy without applying it.";
                        }
                        gate.ReleaseMutex();
                        held = false;
                        Application.Run(new HostWindow(wake, null, updates, issue));
                    }
                } finally { if (held) gate.ReleaseMutex(); }
            }
        }
    }

    /** @brief Common native colors and widgets. All sizes are in 96 DPI logical pixels. */
    internal abstract class Surface : Form {
        protected static readonly Color Base = Color.FromArgb(17, 21, 27); ///< Window background.
        protected static readonly Color Raised = Color.FromArgb(34, 41, 50); ///< Secondary controls.
        protected static readonly Color Ink = Color.FromArgb(244, 247, 250); ///< Primary labels.
        protected static readonly Color Muted = Color.FromArgb(178, 190, 203); ///< Supporting text.
        protected static readonly Color Mint = Color.FromArgb(121, 242, 202); ///< Primary action.
        protected static readonly Color Warn = Color.FromArgb(255, 198, 125); ///< Warning label.
        protected static readonly Color Slate = Color.FromArgb(10, 39, 35); ///< Dark text on mint.

        /** @brief Place controls using standard form scaling and accessible native text. */
        protected Surface(int width, int height, string title) {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Base;
            ForeColor = Ink;
            ClientSize = new Size(width, height);
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = Face(14, false);
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            DoubleBuffered = true;
            Shown += delegate {
                // Keep all actions accessible on short and high-DPI screens.
                var available = Screen.FromControl(this).WorkingArea;
                if (Height > available.Height || Width > available.Width) {
                    AutoScroll = true;
                    Size = new Size(Math.Min(Width, available.Width - 12), Math.Min(Height, available.Height - 12));
                    CenterToScreen();
                }
            };
        }

        /** @brief Use the user's native UI typeface on Windows. */
        protected static Font Face(float pixels, bool bold) {
            return new Font(Environment.OSVersion.Platform == PlatformID.Win32NT ? "Segoe UI" : "Liberation Sans",
                pixels, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }

        /** @brief Add an accessible label without special treatment of ampersands. */
        protected Label Caption(string value, int x, int y, int w, int h, float size, Color color, bool bold = false) {
            var text = new Label { Text = value, AutoSize = false, Bounds = new Rectangle(x,y,w,h),
                ForeColor = color, Font = Face(size, bold), UseMnemonic = false, BackColor = Color.Transparent };
            Controls.Add(text);
            return text;
        }

        /** @brief Add a native checkbox with keyboard access and an explanatory label. */
        protected CheckBox Toggle(string value, int x, int y, int w) {
            var field = new SwitchField { Text = value, AccessibleName = value, Bounds = new Rectangle(x,y,w,30),
                Cursor = Cursors.Hand, FlatStyle = FlatStyle.Standard, Font = Face(15, true),
                ForeColor = Ink, BackColor = Base, UseVisualStyleBackColor = false };
            Controls.Add(field);
            return field;
        }

        /** @brief Add an action with keyboard focus, enabled, hover and pressed states. */
        protected Button ActionButton(string label, int x, int y, int width, int height, EventHandler click, bool primary = false) {
            var action = new ActionKey(primary) { Text = label, Bounds = new Rectangle(x,y,width,height),
                BackColor = Base, ForeColor = primary ? Slate : Ink, Font = Face(15, true),
                FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, UseMnemonic = false };
            action.Click += click;
            Controls.Add(action);
            return action;
        }

        /** @brief Distinguish the active network option by a separate outline and accessible description. */
        protected static void SelectOption(Button button, bool selected) {
            button.AccessibleDescription = selected ? "Selected" : "Show " + button.Text + " options";
            button.ForeColor = selected ? Mint : Muted;
            ((ActionKey)button).Selected = selected;
            button.Invalidate();
        }

        /** @brief Add a separate keyboard-accessible text action. */
        protected Button TextButton(string label, int x, int y, int w, EventHandler click) {
            var button = new Button { Text = label, Bounds = new Rectangle(x,y,w,36), FlatStyle = FlatStyle.Flat,
                BackColor = Base, ForeColor = Mint, Cursor = Cursors.Hand, UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleCenter, Font = Face(13, false) };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Raised;
            button.Click += click;
            Controls.Add(button);
            return button;
        }

        /** @brief Load an image compiled into the executable without reading an untrusted working directory. */
        protected static Bitmap Artwork(string name) {
            using (Stream input = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (Image decoded = Image.FromStream(input)) return new Bitmap(decoded);
        }

        /** @brief Small, keyboard-operable switch with an always-readable label. */
        private sealed class SwitchField : CheckBox {
            /** @brief Retain the native checkbox state and keyboard handling. */
            internal SwitchField() { DoubleBuffered = true; }

            /** @brief Draw enabled and unavailable switches with a readable, non-embossed title. */
            protected override void OnPaint(PaintEventArgs args) {
                var g = args.Graphics;
                g.Clear(BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int d = Height * 2 / 3, y = (Height - d) / 2, w = d * 17 / 10;
                using (var shape = new GraphicsPath()) {
                    shape.AddArc(1, y, d, d, 90, 180);
                    shape.AddArc(w - d + 1, y, d, d, -90, 180);
                    shape.CloseFigure();
                    using (var track = new SolidBrush(Checked ? Mint : Color.FromArgb(72, 83, 95)))
                        g.FillPath(track, shape);
                    using (var dot = new SolidBrush(Checked ? Slate : (Enabled ? Ink : Muted)))
                        g.FillEllipse(dot, Checked ? w - d + 4 : 4, y + 3, d - 6, d - 6);
                    if (Focused && ShowFocusCues)
                        using (var ring = new Pen(Ink, 1)) g.DrawPath(ring, shape);
                }
                TextRenderer.DrawText(g, Text, Font, new Rectangle(w + 8, 0, Width - w - 8, Height),
                    Enabled ? Ink : Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        /** @brief Rounded button retaining native semantics, narration and tab order. */
        private sealed class ActionKey : Button {
            internal bool Selected { get; set; } ///< Show the active item in a network choice.
            private readonly bool primary; ///< Accent action.
            private bool hovered, pressed; ///< Pointer states.

            /** @brief Configure one native button. */
            internal ActionKey(bool accent) { primary = accent; DoubleBuffered = true; }

            /** @brief Track pointer feedback. */
            protected override void OnMouseEnter(EventArgs args) { hovered = true; base.OnMouseEnter(args); Invalidate(); }
            /** @brief Reset feedback after leaving. */
            protected override void OnMouseLeave(EventArgs args) { hovered = pressed = false; base.OnMouseLeave(args); Invalidate(); }
            /** @brief Draw the compact pressed state. */
            protected override void OnMouseDown(MouseEventArgs args) { pressed = true; base.OnMouseDown(args); Invalidate(); }
            /** @brief Restore the normal size. */
            protected override void OnMouseUp(MouseEventArgs args) { pressed = false; base.OnMouseUp(args); Invalidate(); }

            /** @brief Use a native focus ring and opaque, high-contrast text. */
            protected override void OnPaint(PaintEventArgs args) {
                var g = args.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(BackColor);
                int d = Height - 4;
                int y = pressed ? 3 : 1;
                using (var shape = new GraphicsPath()) {
                    shape.AddArc(2, y, d, d, 90, 180);
                    shape.AddArc(Width - d - 2, y, d, d, -90, 180);
                    shape.CloseFigure();
                    Color fill = Enabled && primary ? Mint : Raised;
                    if (Enabled && hovered) fill = primary ? Color.FromArgb(159, 255, 223) : Color.FromArgb(49, 60, 71);
                    using (var brush = new SolidBrush(fill)) g.FillPath(brush, shape);
                    if (Selected && Enabled)
                        using (var selected = new Pen(Mint, 1.4f)) g.DrawPath(selected, shape);
                    if (Focused && ShowFocusCues) {
                        using (var outline = new Pen(Ink, 2)) g.DrawPath(outline, shape);
                    }
                }
                TextRenderer.DrawText(g, Text, Font, new Rectangle(0, y, Width, d),
                    Enabled ? ForeColor : Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }
    }
}
