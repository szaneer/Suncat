/**
 * @file DisplayTarget.cs
 * @brief Read-only matching of SudoVDA's ADD reply to the Windows display configuration.
 * @see https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-querydisplayconfig
 * @see https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-displayconfiggetdeviceinfo
 */
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace Suncat {
    /** @brief Windows topology for one requested panel. An inactive target can still have EDID data. */
    internal enum PanelState { Pending, Active, Inactive, Unavailable, Denied, Shared }

    /** @brief A distinct Windows source name is useful only while this exact display path is active. */
    internal sealed class PanelRoute {
        internal readonly PanelState State; ///< Result of the Windows topology query.
        internal readonly string Source; ///< GDI source for an unshared target, or empty.

        /** @brief Reject any noncanonical display name, including command or path fragments. */
        internal PanelRoute(PanelState state, string name = "") {
            State = state;
            Source = state == PanelState.Active && name != null &&
                Regex.IsMatch(name, @"\A\\\\\.\\DISPLAY[0-9]{1,10}\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                ? name : "";
        }

        /** @brief Compare two consecutive snapshots before starting a new Sunshine probe. */
        internal bool Stable(PanelRoute previous) {
            return previous != null && State == previous.State && Source == previous.Source &&
                (State == PanelState.Active || State == PanelState.Inactive);
        }
    }

    /** @brief The adapter LUID and target ID returned by the installed virtual display driver. */
    internal sealed class DisplayTarget {
        private const uint AllPaths = 0x01 | 0x10; ///< QDC_ALL_PATHS and QDC_VIRTUAL_MODE_AWARE.
        private const int PathBytes = 72, ModeBytes = 64; ///< Win32 DISPLAYCONFIG_PATH_INFO and DISPLAYCONFIG_MODE_INFO.
        private readonly long adapter; ///< Native target adapter LUID, including the high word.
        private readonly uint target; ///< OS target ID, unique only within its adapter.

        /** @brief Capture the full VIRTUAL_DISPLAY_ADD_OUT packet, including a valid target ID of zero. */
        internal DisplayTarget(byte[] reply) {
            if (reply == null || reply.Length != 12) throw new InvalidDataException("Invalid SudoVDA display identity.");
            adapter = BitConverter.ToInt64(reply, 0);
            target = BitConverter.ToUInt32(reply, 8);
        }

        /** @brief Ask Windows for the current display configuration buffer sizes. */
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);

        /** @brief Query only. No display settings are changed by the launcher. */
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] byte[] pathData,
            ref uint modes, [Out] byte[] modeData, IntPtr topology);

        /** @brief Resolve the source adapter and ID from an active path into its GDI name. */
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern int DisplayConfigGetDeviceInfo([In, Out] byte[] request);

        /** @brief Build DISPLAYCONFIG_SOURCE_DEVICE_NAME with a 20-byte header and 32 UTF-16 characters. */
        internal static byte[] SourceRequest(long sourceAdapter, uint sourceId) {
            byte[] request = new byte[84];
            BitConverter.GetBytes(1u).CopyTo(request, 0); // DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME
            BitConverter.GetBytes(request.Length).CopyTo(request, 4);
            BitConverter.GetBytes(sourceAdapter).CopyTo(request, 8);
            BitConverter.GetBytes(sourceId).CopyTo(request, 16);
            return request;
        }

        /** @brief Read a source name using the source adapter, which can differ from the target adapter. */
        private static string SourceName(long sourceAdapter, uint sourceId) {
            byte[] request = SourceRequest(sourceAdapter, sourceId);
            if (DisplayConfigGetDeviceInfo(request) != 0) return "";
            string name = Encoding.Unicode.GetString(request, 20, 64);
            int end = name.IndexOf('\0');
            return end > 0 ? name.Substring(0, end) : "";
        }

        /** @brief Ignore unused capacity, disconnected targets, other adapters and inactive alternatives.
         * Never use a GDI source shared with a physical monitor or another virtual desktop.
         */
        internal PanelRoute Match(byte[] paths, uint count, Func<long, uint, string> sourceName) {
            if (paths == null || count > paths.Length / PathBytes)
                return new PanelRoute(PanelState.Unavailable);
            int active = -1;
            bool present = false;
            for (int offset = 0; offset < count * PathBytes; offset += PathBytes) {
                if (BitConverter.ToInt64(paths, offset + 20) != adapter ||
                    BitConverter.ToUInt32(paths, offset + 28) != target ||
                    BitConverter.ToInt32(paths, offset + 60) == 0) continue;
                present = true;
                if ((BitConverter.ToUInt32(paths, offset + 68) & 1) == 0) continue;
                if (active >= 0) return new PanelRoute(PanelState.Shared);
                active = offset;
            }
            if (active < 0) return new PanelRoute(present ? PanelState.Inactive : PanelState.Pending);
            long sourceAdapter = BitConverter.ToInt64(paths, active);
            uint sourceId = BitConverter.ToUInt32(paths, active + 8);
            for (int offset = 0; offset < count * PathBytes; offset += PathBytes) {
                if (offset != active && (BitConverter.ToUInt32(paths, offset + 68) & 1) != 0 &&
                    BitConverter.ToInt64(paths, offset) == sourceAdapter &&
                    BitConverter.ToUInt32(paths, offset + 8) == sourceId)
                    return new PanelRoute(PanelState.Shared);
            }
            return new PanelRoute(PanelState.Active, sourceName(sourceAdapter, sourceId));
        }

        /** @brief Bound native allocations and retry a changing topology on the next sample. */
        internal PanelRoute Inspect() {
            uint count, modes;
            int result = GetDisplayConfigBufferSizes(AllPaths, out count, out modes);
            if (result == 0 && count <= 16384 && modes <= 32768) {
                if (count == 0) return new PanelRoute(PanelState.Pending);
                byte[] data = new byte[count * PathBytes];
                byte[] modeData = new byte[Math.Max(modes, 1u) * ModeBytes];
                result = QueryDisplayConfig(AllPaths, ref count, data, ref modes, modeData, IntPtr.Zero);
                if (result == 0) return Match(data, count, SourceName);
            }
            if (result == 122) return new PanelRoute(PanelState.Pending); // ERROR_INSUFFICIENT_BUFFER
            return new PanelRoute(result == 5 ? PanelState.Denied : PanelState.Unavailable);
        }

        /** @brief Wait for Windows to publish the panel, allowing an inactive path time to become active. */
        internal static PanelRoute WaitForArrival(Func<PanelRoute> inspect, CancellationToken token) {
            PanelRoute current = null;
            for (int sample = 0; sample < 40; sample++) {
                token.ThrowIfCancellationRequested();
                PanelRoute previous = current;
                current = inspect();
                if (current.State == PanelState.Denied || (current.Stable(previous) &&
                    ((current.Source.Length != 0 && sample >= 3) || sample >= 12))) break;
                if (current.State == PanelState.Unavailable && sample >= 12) break;
                if (token.WaitHandle.WaitOne(200)) token.ThrowIfCancellationRequested();
            }
            return current;
        }

        /** @brief An RDP session can return a valid list containing only its own remote adapter. */
        internal static PanelRoute ForSession(PanelRoute route, bool remote) {
            return remote && route.State == PanelState.Pending ? new PanelRoute(PanelState.Denied) : route;
        }

        /** @brief Remote Desktop can deny the Windows display API in a separate user session. */
        internal static string AccessHelp(bool remote) {
            return remote ? "H01 · Remote Desktop cannot see the PC’s displays. Keep this session open and try from the PC’s main desktop." :
                "H01 · Windows denied display access. Unlock the PC and start Suncat from its main desktop.";
        }

        /** @brief Provide a local action without ending or switching the current session. */
        internal static string AccessHelp() {
            return AccessHelp(Environment.OSVersion.Platform == PlatformID.Win32NT && SystemInformation.TerminalServerSession);
        }
    }
}
