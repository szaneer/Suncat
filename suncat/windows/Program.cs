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
        internal const string Release = "0.2.2"; ///< Visible launcher version, independent of the pinned host.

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
}
