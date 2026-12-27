/**
 * @file SessionState.cs
 * @brief Separate verified launchers, local Windows display signals and observed input from requested stream settings.
 */
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Threading;

namespace Suncat {
    /** @brief Inspect modes Windows actually exposes for this GDI source. */
    internal sealed class Modes {
        internal bool Qhd120, Full120, FourK60, FourK120; ///< Listed modes only, never a measured frame rate.

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool EnumDisplaySettingsExW(string source, int index, [In, Out] byte[] mode, uint flags);

        /** @brief Allow normal 59.94/119.88 rounding. Exclude interlaced and reduced-color modes. */
        internal void Include(int width, int height, int rate, int depth, bool interlaced) {
            if (interlaced || depth != 32 || rate < 1 || rate > 1000) return;
            bool fast = rate == 119 || rate == 120;
            Full120 |= fast && width == 1920 && height == 1080;
            Qhd120 |= fast && width == 2560 && height == 1440;
            FourK120 |= fast && width == 3840 && height == 2160;
            FourK60 |= (rate == 59 || rate == 60) && width == 3840 && height == 2160;
        }

        /** @brief Enumerate a bounded list. Never request a mode change from the diagnostic. */
        internal static Modes Read(string source) {
            var result = new Modes();
            if (String.IsNullOrEmpty(source)) return result;
            for (int i = 0; i < 4096; ++i) {
                var mode = new byte[220]; // DEVMODEW
                BitConverter.GetBytes((ushort)mode.Length).CopyTo(mode, 68);
                if (!EnumDisplaySettingsExW(source, i, mode, 0)) break;
                result.Include(BitConverter.ToInt32(mode, 172), BitConverter.ToInt32(mode, 176),
                    BitConverter.ToInt32(mode, 184), BitConverter.ToInt32(mode, 168),
                    (BitConverter.ToInt32(mode, 180) & 2) != 0);
            }
            return result;
        }

        /** @brief Report only supported client test targets. */
        internal string Listed() {
            var names = new List<string>();
            if (Full120) names.Add("1080p120");
            if (Qhd120) names.Add("1440p120");
            if (FourK60) names.Add("4K60");
            if (FourK120) names.Add("4K120");
            return names.Count == 0 ? "No matching TV modes reported" : "Available   " + String.Join("  ·  ", names);
        }
    }

    /** @brief Observe two separate A button presses on one XInput slot only during an explicit foreground test. */
    internal sealed class InputCheck {
        private readonly bool[] released = new bool[4]; ///< A button held before the test is ignored.
        private readonly int[] hits = new int[4]; ///< Never combine button presses across slots.

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("xinput1_4.dll", ExactSpelling = true)]
        private static extern uint XInputGetState(uint index, [Out] byte[] state);

        /** @brief Require release then press twice without disconnection. Do not store any other control. */
        internal bool Sample(int index, bool attached, bool down) {
            if (!attached) { hits[index] = 0; released[index] = false; return false; }
            if (!down) released[index] = true;
            else if (released[index]) { released[index] = false; ++hits[index]; }
            return hits[index] >= 2;
        }

        /** @brief Check the four local slots. No injection, hooks, mapping changes or disk writes. */
        internal bool Poll(out bool connected) {
            connected = false;
            var state = new byte[16];
            for (int i = 0; i < 4; ++i) {
                bool attached = XInputGetState((uint)i, state) == 0;
                connected |= attached;
                if (Sample(i, attached, (BitConverter.ToUInt16(state, 4) & 0x1000) != 0)) return true;
            }
            return false;
        }
    }

    /** @brief Check the original launcher, live console, installed buses and verified display independently. */
    internal sealed class SessionState {
        private const string ExeHash = "0f9d0153918f297fb20c7f4fbe61a5af13c9ab74d550d5b52630d9f54553f27a"; ///< Public 0.2.2.
        internal bool Console, Verified, Sudo, Vdd, Bus, Running, DriverFile; ///< No login, local address or game data.
        internal bool LauncherOpen, Bundled, Remote; ///< Offer only actions available in this session.
        private const string WindowEvent = @"Local\Suncat-5269e60e-1794-4f4b-9d07-9fa466569e3b"; ///< Standard foreground signal.
        internal Output Panel; ///< Unambiguous active virtual display only.
        internal PanelLayout Layout; ///< Available only on a verified, signed-in local desktop with a physical primary.
        internal bool Standby { get { return Layout != null && !Layout.Extended; } } ///< Virtual hardware is ready but outside the desktop.
        internal bool Borrowed; ///< This instance activated a previously inactive virtual screen.
        internal string ScreenText = "No display reported", ModeText = ""; ///< Do not expose raw hardware paths.
        internal string Ticket = ""; ///< Driver detection is separate from a passed input test.

        /** @brief Only the exact published 0.2.2 launcher qualifies, independent of the filename suffix. */
        internal static bool IsLauncher(Stream image) {
            return image != null && image.Length == 1166848 && Package.Digest(image) == ExeHash;
        }

        /** @brief The 0.2.x launcher has a single local event to restore its existing window. */
        internal static bool Window(bool restore) {
            EventWaitHandle open;
            if (!EventWaitHandle.TryOpenExisting(WindowEvent, EventWaitHandleRights.Modify, out open)) return false;
            using (open) return !restore || open.Set();
        }

        /** @brief Open only the unchanged 0.2.2 executable bundled alongside this tool, with no arguments. */
        internal static bool Bundle(string folder, bool open) {
            string path = Package.SafePath(folder, "Suncat.exe");
            if (!File.Exists(path)) return false;
            using (var file = File.OpenRead(path)) {
                if (!IsLauncher(file)) return false;
                if (!open) return true;
                if (Environment.OSVersion.Platform != PlatformID.Win32NT || Window(false) || UpdateStore.HostBusy()) return false;
                using (var process = Process.Start(new ProcessStartInfo(path) {
                    UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path)
                })) return process != null;
            }
        }

        /** @brief Require the launcher in this interactive session. Never adopt a different user's session. */
        internal static bool Launcher() {
            using (var self = Process.GetCurrentProcess()) {
                var processes = Process.GetProcesses();
                try {
                    foreach (var candidate in processes) {
                        try {
                            if (candidate.Id == self.Id ||
                                !candidate.ProcessName.StartsWith("Suncat", StringComparison.OrdinalIgnoreCase) ||
                                candidate.SessionId != self.SessionId) continue;
                            using (var image = new FileStream(candidate.MainModule.FileName, FileMode.Open, FileAccess.Read, FileShare.Read))
                                if (IsLauncher(image) && !candidate.HasExited) return true;
                        } catch (InvalidOperationException) { }
                          catch (Win32Exception) { }
                          catch (IOException) { }
                          catch (UnauthorizedAccessException) { }
                    }
                } finally { foreach (var candidate in processes) candidate.Dispose(); }
            }
            return false;
        }

        /** @brief Choose the unambiguous display for diagnostic readout. Never guess between local and virtual panels. */
        internal void Describe(List<Output> screens, Func<string, Modes> list, PanelRoute leased = null, Output expected = null) {
            var verified = screens.Where(s => s.Virtual && s.Same(s)).ToList();
            Panel = verified.Count == 1 && screens.Count(s => s.Virtual) == 1 ? verified[0] : null;
            if (leased != null) {
                var active = screens.Where(s => leased.Source.Length > 0 && !s.Clone &&
                    String.Equals(s.Source, leased.Source, StringComparison.OrdinalIgnoreCase)).ToList();
                Panel = active.Count == 1 ? active[0] : null;
            }
            if (expected != null && !expected.SameHardware(Panel)) Panel = null;
            var shown = Panel ?? (expected == null && leased == null && screens.Count == 1 && !screens[0].Clone ? screens[0] : null);
            if (shown != null) {
                ScreenText = shown.Summary();
                ModeText = list(shown.Source).Listed();
            } else if (leased != null || expected != null) {
                ScreenText = "Virtual display unavailable";
                ModeText = "Stop the stream. Windows may have switched screens.";
            } else if (screens.Count > 0) {
                ScreenText = screens.Count + " active Windows displays";
                ModeText = "Use Extend and a single virtual monitor.";
            } else {
                ScreenText = Console ? "No active display reported" : "Remote or disconnected desktop";
                ModeText = Console ? "Check the display driver in Device Manager." : "Windows may hide console displays in this session.";
            }
            Ticket = Bus ? "Windows reports a running ViGEmBus device." : DriverFile ?
                "ViGEmBus is present on disk. Check its device status." : "No active ViGEmBus device. Test existing input first.";
        }

        /** @brief Show standby only when the second enumeration agrees with all active outputs. */
        internal void IdentifyLayout(PanelLayout layout, List<Output> screens) {
            Layout = null;
            if (!Console || Remote || !Vdd || !Verified || Running || Borrowed ||
                layout == null || screens == null || screens.Count != (layout.Extended ? 2 : 1) ||
                screens.Any(s => s == null || s.Clone) || screens.Count(s => !s.Virtual) != 1 ||
                !layout.MatchesPrimary(screens.Single(s => !s.Virtual))) return;
            if (layout.Extended ? Panel == null || !layout.Matches(Panel) : Panel != null) return;
            Layout = layout;
            if (Standby) {
                ScreenText = "Virtual screen on standby";
                ModeText = "Your main display stays connected.";
            }
        }

        /** @brief Read Windows state only on demand. Never run a vendor setup as a side effect of discovery. */
        internal static SessionState Read(HostSession owner) {
            var result = new SessionState {
                Verified = Launcher(), Console = Screens.OnConsole(), Sudo = DisplayLease.Find() != null,
                Remote = DesktopSwitch.InRemoteSession(), LauncherOpen = Window(false),
                Vdd = DeviceNode.Present(false), Bus = DeviceNode.Present(true),
                DriverFile = File.Exists(Path.Combine(Environment.SystemDirectory, "drivers", "ViGEmBus.sys"))
            };
            using (var session = new HostSession(Package.Current())) result.Running = session.FindRunning();
            if (!result.Verified && !result.LauncherOpen && !result.Running) {
                try { result.Bundled = Bundle(AppDomain.CurrentDomain.BaseDirectory, false); }
                catch (IOException) { } catch (InvalidDataException) { } catch (UnauthorizedAccessException) { }
            }
            var panel = owner == null ? null : owner.LeaseRoute();
            var screens = Screens.Active();
            if (panel != null && !panel.Stable(owner.LeaseRoute())) panel = new PanelRoute(PanelState.Unavailable);
            result.Describe(screens, Modes.Read, panel, owner != null && owner.Attached() ? owner.Selected : null);
            result.Borrowed = owner != null && owner.Temporary;
            if (result.Console && result.Verified && result.Vdd && !result.Running && panel == null && !result.Borrowed)
                result.IdentifyLayout(Screens.Layout(), screens);
            return result;
        }
    }
}
