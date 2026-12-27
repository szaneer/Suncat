/**
 * @file VirtualHost.cs
 * @brief Companion-only launch path for an independently installed, signed Virtual Display Driver or SudoVDA.
 */
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Suncat {
    /** @brief Join Windows and Sunshine enumerations, then build a one-session profile. */
    internal static class VirtualProfile {
        /** @brief A known source must map to one and only one GUID in the current probe. */
        internal static string Match(string log, Output before, Output after) {
            if (before == null || !before.Same(after) ||
                !Regex.IsMatch(before.Source, @"\A\\\\\.\\DISPLAY[0-9]{1,6}\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                throw new InvalidOperationException("The virtual display changed. Refresh the display list and try again.");
            string block = PanelReport.Extract(log);
            if (block == null) throw new InvalidDataException(PanelReport.Unreadable);
            object[] items = new JavaScriptSerializer { MaxJsonLength = 524288, RecursionLimit = 20 }
                .DeserializeObject(block) as object[];
            if (items == null || items.Length == 0 || items.Length > 256) throw new InvalidDataException(PanelReport.Unreadable);
            var ids = new HashSet<Guid>();
            string match = null;
            foreach (var item in items) {
                var device = item as IDictionary<string, object>;
                object raw, source;
                Guid id;
                if (device == null || !device.TryGetValue("device_id", out raw) ||
                    !Guid.TryParseExact(raw as string, "B", out id) || id == Guid.Empty ||
                    !device.TryGetValue("display_name", out source) || !(source is string))
                    throw new InvalidDataException(PanelReport.Unreadable);
                if (!ids.Add(id)) throw new InvalidOperationException(PanelReport.Conflict);
                if (!String.Equals(source as string, before.Source, StringComparison.OrdinalIgnoreCase)) continue;
                if (match != null) throw new InvalidOperationException(PanelReport.Shared);
                match = id.ToString("B");
            }
            if (match == null) throw new InvalidOperationException(PanelReport.Unmatched);
            return match;
        }

        /** @brief Apply overrides to this process only. Keep all launcher security settings and normal config files intact. */
        internal static string Arguments(string id, bool xbox) {
            Guid parsed;
            if (!Guid.TryParseExact(id, "B", out parsed) || parsed == Guid.Empty)
                throw new InvalidDataException(PanelReport.Conflict);
            return HostConfig.LaunchArguments(false, false) + " output_name=" + parsed.ToString("B") +
                " dd_configuration_option=ensure_primary dd_resolution_option=auto dd_refresh_rate_option=auto" +
                " dd_hdr_option=auto dd_config_revert_on_disconnect=enabled dd_config_revert_delay=3000" +
                (xbox ? " controller=enabled gamepad_driver=vigembus gamepad=x360" : "");
        }

        /** @brief No silent fallback from a virtual panel to the physical or remote desktop. */
        internal static void RequireIdleHost(bool running, bool installed, bool account) {
            if (running) throw new InvalidOperationException("Finish playing and stop the existing Suncat host first.");
            if (!installed) throw new InvalidOperationException("Open the verified Suncat 0.2.2 launcher and leave it open.");
            if (!account) throw new InvalidOperationException("Finish setting up your local account in Suncat first.");
        }
    }

    /** @brief Use the same verified per-user host, display lease and private bootstrap as the launcher. */
    internal sealed partial class HostSession {
        internal Output Selected { get; private set; } ///< Verified virtual hardware for this specific native process.
        private readonly TemporaryPanel temporary = new TemporaryPanel(CanChangeLayout); ///< Own only our temporary extension.
        internal bool Temporary { get { return temporary.Held; } } ///< No ownership of a screen that was already active.
        internal bool HasLease { get { return display != null || Temporary; } } ///< Preserve the display while a native restart settles.

        /** @brief A startup error after process launch must never orphan a running display lease. */
        internal bool Attached() { return host != null && !host.HasExited; }

        /** @brief Check both the console and the host again before touching any display configuration. */
        internal static bool CanChangeLayout() {
            return Screens.OnConsole() && DeviceNode.Present(false) && !UpdateStore.HostBusy();
        }

        /** @brief Only release our inactive-at-start monitor after our host exits and the original primary returns. */
        internal void ReturnScreen() {
            temporary.Return(Attached());
        }

        /** @brief A host that is still running must keep its screen. */
        internal void StopPanel() {
            Stop();
            ReturnScreen();
        }

        /** @brief Return only the display actively leased by this companion. */
        internal PanelRoute LeaseRoute() {
            if (display == null) return null;
            return display.Failure == null ? display.Inspect() : new PanelRoute(PanelState.Unavailable);
        }

        /** @brief Keep discovery separate from ownership. A competing host is never eligible for Stop here. */
        internal static void CheckInstall(Package package, bool xbox) {
            Package.CheckPath(package.Root, package.State);
            using (var observer = new HostSession(package))
                VirtualProfile.RequireIdleHost(observer.FindRunning(), SessionState.Launcher(), HostConfig.HasAccount(package.State));
            HostConfig.CheckPorts();
            if (xbox && !DeviceNode.Present(true)) throw new InvalidOperationException("The gamepad driver is no longer running. Refresh first.");
            Package.CheckPath(package.Root, package.DesktopConfig);
            HostConfig.CheckProfile(package.DesktopConfig);
            package.VerifyBinary();
        }

        /** @brief Obtain one new enumeration using a loopback-only host. No active game is stopped. */
        private string FindInstalledPanel(Output expected, CancellationToken cancel) {
            string name = "suncat-session-" + Guid.NewGuid().ToString("N") + ".log";
            string file = Package.SafePath(paths.Config, name);
            Package.CheckPath(paths.Root, file);
            if (File.Exists(file)) throw new IOException("Another display check is in progress.");
            try {
                using (var probe = Launch(HostConfig.LaunchArguments(true, false) + " log_path=" + name)) {
                    try {
                        WaitReady(probe, true, cancel);
                        for (int i = 0; i < 15; ++i) {
                            cancel.ThrowIfCancellationRequested();
                            string log = null;
                            try { log = HostConfig.ReadShared(file, 524288); }
                            catch (IOException) { /* The new probe has not started its log yet. */ }
                            if (PanelReport.Extract(log) != null)
                                return VirtualProfile.Match(log, expected, Screens.OnlyVirtual(Screens.Active()));
                            cancel.WaitHandle.WaitOne(150);
                        }
                        throw new InvalidDataException(PanelReport.Unreadable);
                    } finally { Shutdown(probe, true); }
                }
            } finally {
                try { Package.CheckPath(paths.Root, file); File.Delete(file); }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        /** @brief Start a verified virtual output on an active console. Recheck it after the local probe exits. */
        internal void StartPanel(bool sudo, bool xbox, PanelLayout standby, bool moved, Action<string> status, CancellationToken cancel) {
            if (Attached() || HasLease) throw new InvalidOperationException("Stop the previous virtual host first.");
            if (host != null) { host.Dispose(); host = null; }
            Selected = null;
            if (!Screens.OnConsole()) throw new InvalidOperationException("Sign in on the PC’s main desktop first. Remote Desktop has its own display.");
            CheckInstall(paths, xbox);
            Output installed = null;
            PanelRoute verifiedRoute = null;
            try {
                cancel.ThrowIfCancellationRequested();
                string id;
                if (sudo) {
                    status("Creating a temporary Suncat Panel…");
                    display = new DisplayLease();
                    id = PanelReport.Resolve(i => {
                        var path = DisplayTarget.WaitForArrival(display.Inspect, cancel);
                        if (path.State != PanelState.Active || path.Source.Length == 0)
                            throw new InvalidOperationException("Windows could not activate an independent SudoVDA screen. Check Extend in Display settings.");
                        verifiedRoute = path;
                        if (display.Failure != null) throw new InvalidOperationException(display.Failure);
                        return Probe(true, true, status, cancel);
                    }, cancel);
                } else {
                    // A transfer can only inspect local screens after the console has stabilized.
                    var layout = moved ? Screens.Layout() : standby;
                    if (layout != null && !layout.Extended) {
                        status("Extending the desktop onto the temporary screen…");
                        temporary.Connect(layout);
                        cancel.ThrowIfCancellationRequested();
                    }
                    status("Matching the virtual screen to Sunshine…");
                    installed = Screens.OnlyVirtual(Screens.Active());
                    if (Temporary && !temporary.Matches(installed)) throw new InvalidOperationException(PanelLayout.Changed);
                    id = FindInstalledPanel(installed, cancel);
                }
                status("Starting Suncat on the verified virtual screen…");
                HostConfig.CheckPorts();
                if (!Screens.OnConsole() || !SessionState.Launcher() ||
                    (display != null && (verifiedRoute == null || !verifiedRoute.Stable(LeaseRoute()))) ||
                    (installed != null && !installed.Same(Screens.OnlyVirtual(Screens.Active()))))
                    throw new InvalidOperationException("The display changed. Refresh and try again.");
                cancel.ThrowIfCancellationRequested();
                LocalOnly = false;
                host = Launch(VirtualProfile.Arguments(id, xbox));
                Selected = installed;
                WaitReady(host, false, CancellationToken.None);
            } catch {
                if (host == null || host.HasExited) {
                    Release();
                    ReturnScreen();
                }
                throw;
            }
        }
    }
}
