/**
 * @file PanelLayout.cs
 * @brief Temporarily extend one local desktop onto an installed, inactive Virtual Display Driver monitor.
 * @see https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-setdisplayconfig
 *
 * Keep an independent physical primary in every configuration. Never disable a device, write an EDID,
 * save the topology, request a driver restart or change a display from Remote Desktop.
 */
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Suncat {
    /** @brief A narrow, reversible extension of a single physical primary onto one MttVDD target. */
    internal sealed class PanelLayout {
        internal const int PathBytes = 72, ModeBytes = 64; ///< Win32 DISPLAYCONFIG_PATH_INFO and DISPLAYCONFIG_MODE_INFO.
        internal const string Changed = "The screens changed. Check the physical display and choose Refresh."; ///< No hardware identity in errors.
        internal const string Manual = "Check Windows Display settings. Keep your main screen on and use Extend for the virtual screen."; ///< Safe recovery.
        internal readonly Output Panel; ///< Matching monitor interface and PnP ancestry, even when Windows has disconnected the desktop.
        internal readonly bool Extended; ///< True when the virtual target is currently active on its own source.
        private readonly string primary; ///< Opaque interface of the physical primary. Only compared in memory.
        private readonly byte[] physical, modes, extend; ///< Reindexed, independently copied layout records.

        /** @brief Construct only through Read, after validating a complete Windows snapshot. */
        private PanelLayout(Output monitor, bool active, string local, byte[] path, byte[] data, byte[] addition) {
            Panel = monitor;
            Extended = active;
            primary = local;
            physical = path;
            modes = data;
            extend = addition;
        }

        /** @brief Read a DWORD without relying on managed packing of bit fields. */
        private static uint Word(byte[] bytes, int index) { return BitConverter.ToUInt32(bytes, index); }

        /** @brief Require a common wired or built-in primary. Never treat an indirect or wireless output as recovery. */
        private static bool Wired(uint technology) {
            return technology == 4 || technology == 5 || technology == 10 || technology == 11 || technology == 0x80000000;
        }

        /** @brief Only paths to different sources can be extended. Source numbers can repeat across adapters. */
        private static bool Shared(byte[] paths, int a, int b) {
            return BitConverter.ToInt64(paths, a) == BitConverter.ToInt64(paths, b) && Word(paths, a + 8) == Word(paths, b + 8);
        }

        /** @brief Take a fresh snapshot of a target's fixed identity, independent of GDI renumbering. */
        private static bool SameTarget(Output a, Output b) {
            return a != null && b != null && a.Virtual && b.Virtual && a.Adapter == b.Adapter && a.Target == b.Target &&
                   !String.IsNullOrEmpty(a.MonitorPath) && String.Equals(a.MonitorPath, b.MonitorPath, StringComparison.OrdinalIgnoreCase);
        }

        /** @brief Check the newly extended output against the original standby monitor identity. */
        internal bool Matches(Output monitor) { return SameTarget(Panel, monitor) && !monitor.Clone; }

        /** @brief Match the active desktop to the independent all-paths enumeration before offering a switch. */
        internal bool MatchesPrimary(Output monitor) {
            return monitor != null && !monitor.Clone && !monitor.Virtual &&
                monitor.Adapter == BitConverter.ToInt64(physical, 20) && monitor.Target == Word(physical, 28) &&
                String.Equals(primary, monitor.MonitorPath, StringComparison.OrdinalIgnoreCase);
        }

        /** @brief Require the same local primary, complete signal mode and virtual monitor before any restoration. */
        internal bool SamePair(PanelLayout other) {
            return other != null && SameTarget(Panel, other.Panel) &&
                String.Equals(primary, other.primary, StringComparison.OrdinalIgnoreCase) &&
                physical.SequenceEqual(other.physical) && modes.SequenceEqual(other.modes);
        }

        /** @brief Preserve the original source position, exact refresh timings, rotation and pixel format. */
        private static byte[] PrimaryModes(byte[] path, byte[] data, uint count) {
            uint src = Word(path, 12), dst = Word(path, 32);
            if (src >= count || dst >= count || src == dst || Word(path, 48) == 0 || Word(path, 52) == 0 ||
                Screens.Parse(path, 0, data, count) == null) return null;
            int source = (int)src * ModeBytes, target = (int)dst * ModeBytes;
            if (Word(data, source + 28) != 0 || Word(data, source + 32) != 0 ||
                Word(data, target) != 2 || Word(data, target + 4) != Word(path, 28) ||
                BitConverter.ToInt64(data, target + 8) != BitConverter.ToInt64(path, 20)) return null;
            var result = new byte[2 * ModeBytes];
            Buffer.BlockCopy(data, source, result, 0, 36); // The rest of the source union is unused.
            Buffer.BlockCopy(data, target, result, ModeBytes, ModeBytes);
            BitConverter.GetBytes(0u).CopyTo(path, 12);
            BitConverter.GetBytes(1u).CopyTo(path, 32);
            return result;
        }

        /** @brief Inactive paths have no defined mode indices. Ask Windows for its preferred extended signal. */
        private static byte[] AdditionalPath(byte[] data, int index) {
            var path = new byte[PathBytes];
            Buffer.BlockCopy(data, index, path, 0, 12); // Source adapter and source ID.
            Buffer.BlockCopy(data, index + 20, path, 20, 12); // Target adapter and target ID.
            BitConverter.GetBytes(UInt32.MaxValue).CopyTo(path, 12);
            BitConverter.GetBytes(UInt32.MaxValue).CopyTo(path, 32);
            BitConverter.GetBytes(Word(data, index + 36)).CopyTo(path, 36);
            BitConverter.GetBytes(1u).CopyTo(path, 40); // DISPLAYCONFIG_ROTATION_IDENTITY
            BitConverter.GetBytes(128u).CopyTo(path, 44); // DISPLAYCONFIG_SCALING_PREFERRED
            BitConverter.GetBytes(1u).CopyTo(path, 60); // targetAvailable
            BitConverter.GetBytes(1u).CopyTo(path, 68); // DISPLAYCONFIG_PATH_ACTIVE
            return path;
        }

        /** @brief Group each available target by its PnP interface. Reject clones, ambiguity and missing metadata. */
        internal static PanelLayout Read(byte[] paths, uint count, byte[] data, uint modeCount,
            Func<long, uint, string> name, Func<string, bool> virtualParent) {
            if (paths == null || data == null || name == null || virtualParent == null ||
                count < 2 || count > 512 || count > paths.Length / PathBytes ||
                modeCount < 2 || modeCount > 1024 || modeCount > data.Length / ModeBytes) return null;
            int local = -1, live = -1;
            string original = null;
            Output panel = null;
            var candidates = new List<int>();
            var known = new Dictionary<Tuple<long, uint>, Output>();
            for (int i = 0; i < count; ++i) {
                int p = i * PathBytes;
                bool active = (Word(paths, p + 68) & 1) != 0;
                if (Word(paths, p + 60) != 1) {
                    if (active) return null;
                    continue;
                }
                var key = Tuple.Create(BitConverter.ToInt64(paths, p + 20), Word(paths, p + 28));
                Output target;
                if (!known.TryGetValue(key, out target)) {
                    string path = name(key.Item1, key.Item2);
                    if (String.IsNullOrWhiteSpace(path)) return null;
                    target = new Output { Adapter = key.Item1, Target = key.Item2, MonitorPath = path,
                        Virtual = virtualParent(path) };
                    known.Add(key, target);
                }
                if (target.Virtual) {
                    if (panel != null && !SameTarget(panel, target)) return null;
                    panel = target;
                    if (active) {
                        if (live != -1 || Screens.Parse(paths, p, data, modeCount) == null) return null;
                        int origin = (int)Word(paths, p + 12) * ModeBytes;
                        if (Word(data, origin + 28) == 0 && Word(data, origin + 32) == 0) return null;
                        live = p;
                    }
                    candidates.Add(p);
                } else if (active) {
                    if (local != -1 || !Wired(Word(paths, p + 36))) return null;
                    local = p;
                    original = target.MonitorPath;
                }
            }
            if (local < 0 || panel == null || (live >= 0 && Shared(paths, local, live)) ||
                String.Equals(original, panel.MonitorPath, StringComparison.OrdinalIgnoreCase)) return null;
            var physical = new byte[PathBytes];
            Buffer.BlockCopy(paths, local, physical, 0, PathBytes);
            var modes = PrimaryModes(physical, data, modeCount);
            if (modes == null) return null;
            foreach (int p in candidates) {
                if (Shared(paths, local, p) || (live >= 0 && live != p)) continue;
                return new PanelLayout(panel, live >= 0, original, physical, modes, AdditionalPath(paths, p));
            }
            return null;
        }

        /** @brief Produce one complete physical path, optionally followed by the verified virtual output only. */
        internal byte[] Paths(bool connect) {
            var paths = new byte[(connect ? 2 : 1) * PathBytes];
            physical.CopyTo(paths, 0);
            if (connect) extend.CopyTo(paths, PathBytes);
            return paths;
        }

        /** @brief Validate and re-enumerate before a change. Never retry a failed write or apply a saved snapshot blindly. */
        internal void Change(bool connect, Func<bool> ready, Action applied = null) {
            if (!ready()) throw new InvalidOperationException(Changed);
            var now = Screens.Layout();
            if (!SamePair(now) || (Extended == now.Extended && !extend.SequenceEqual(now.extend)))
                throw new InvalidOperationException(Changed);
            if (now.Extended == connect) {
                if (connect) throw new InvalidOperationException(Changed);
                return;
            }
            byte[] planned = now.Paths(connect);
            if (!Configure(planned, now.modes, false)) throw new InvalidOperationException(Manual);
            var checkedAgain = Screens.Layout();
            if (!now.SamePair(checkedAgain) || checkedAgain.Extended != now.Extended ||
                !now.extend.SequenceEqual(checkedAgain.extend) || !planned.SequenceEqual(checkedAgain.Paths(connect)) || !ready())
                throw new InvalidOperationException(Changed);
            if (!Configure(planned, now.modes, true)) throw new InvalidOperationException(Manual);
            if (applied != null) applied();
            for (int i = 0; i < 20; ++i) {
                if (!ready()) break;
                var result = Screens.Layout();
                if (SamePair(result) && result.Extended == connect) return;
                Thread.Sleep(125);
            }
            throw new InvalidOperationException(Manual);
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern int SetDisplayConfig(uint count, [In] byte[] paths, uint modeCount, [In] byte[] modes, uint flags);

        /** @brief Do not allow Windows to adjust supplied modes or save a new default display layout. */
        private static bool Configure(byte[] paths, byte[] modes, bool apply) {
            const uint supplied = 0x20, validate = 0x40, use = 0x80;
            return SetDisplayConfig((uint)(paths.Length / PanelLayout.PathBytes), paths, 2, modes,
                supplied | (apply ? use : validate)) == 0;
        }

    }

    /** @brief A single short-lived claim on a monitor this instance extended. Never take ownership of an active desktop. */
    internal sealed class TemporaryPanel {
        private readonly Func<bool> available; ///< Fresh unlocked console, idle host and available display provider.
        private PanelLayout original; ///< Captured only after the Windows extension succeeds.
        internal bool Held { get { return original != null; } } ///< Preserve the screen through startup and host restarts.

        /** @brief The caller supplies the desktop check so tests never depend on a real Windows console. */
        internal TemporaryPanel(Func<bool> available) {
            this.available = available;
        }

        /** @brief Record ownership before post-activation checks in case startup is canceled. */
        internal void Connect(PanelLayout standby) {
            if (Held || standby == null || standby.Extended) throw new InvalidOperationException(PanelLayout.Changed);
            standby.Change(true, available, () => original = standby);
        }

        /** @brief Only the selected target can be used to start the host. */
        internal bool Matches(Output monitor) { return Held && original.Matches(monitor); }

        /** @brief Allow time for Sunshine to restore primary settings. Never apply a stale release after a failure. */
        internal void Return(bool hostRunning) {
            var snapshot = original;
            if (snapshot == null) return;
            if (hostRunning) throw new InvalidOperationException("Stop the streaming host first.");
            original = null;
            for (int i = 0; i < 25; ++i) {
                if (!available()) break;
                var current = Screens.Layout();
                if (snapshot.SamePair(current)) {
                    snapshot.Change(false, available);
                    return;
                }
                Thread.Sleep(200);
            }
            throw new InvalidOperationException("Host stopped. Check the virtual screen in Windows Display settings.");
        }
    }

    /** @brief Standard Windows queries for one temporary extension in the foreground user's session. */
    internal static partial class Screens {
        /** @brief QDC_ALL_PATHS includes connected virtual monitors detached from the current desktop. */
        internal static PanelLayout Layout() {
            const uint all = 1;
            for (int attempt = 0; attempt < 3; ++attempt) {
                uint paths, modes;
                if (GetDisplayConfigBufferSizes(all, out paths, out modes) != 0 ||
                    paths < 2 || paths > 512 || modes < 2 || modes > 1024) return null;
                byte[] routes = new byte[PanelLayout.PathBytes * paths], signals = new byte[PanelLayout.ModeBytes * modes];
                int rc = QueryDisplayConfig(all, ref paths, routes, ref modes, signals, IntPtr.Zero);
                if (rc == 122) continue;
                if (rc != 0) return null;
                return PanelLayout.Read(routes, paths, signals, modes,
                    (adapter, target) => Field(Request(2, 420, adapter, target), 164, 256), DeviceNode.VirtualParent);
            }
            return null;
        }
    }
}
