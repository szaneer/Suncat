/**
 * @file Devices.cs
 * @brief Query the active Windows console, Plug and Play, color mode and game controllers without changing them.
 */
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Suncat {
    /** @brief Prove a virtual output by its Windows PnP parent. Friendly monitor names are never trusted. */
    internal static class DeviceNode {
        [StructLayout(LayoutKind.Sequential)]
        private struct InterfaceData {
            internal int Size; ///< SP_DEVICE_INTERFACE_DATA.cbSize.
            internal Guid Type; ///< Interface class.
            internal uint Flags; ///< Interface attributes.
            internal UIntPtr Reserved; ///< Opaque handle.
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DeviceData {
            internal int Size; ///< SP_DEVINFO_DATA.cbSize.
            internal Guid Type; ///< Device class.
            internal uint Instance; ///< Configuration manager devnode.
            internal UIntPtr Reserved; ///< Opaque handle.
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("setupapi.dll", ExactSpelling = true)]
        private static extern IntPtr SetupDiCreateDeviceInfoList(IntPtr type, IntPtr window);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool SetupDiOpenDeviceInterfaceW(IntPtr devices, string path, uint flags, ref InterfaceData item);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr devices, ref InterfaceData item,
            IntPtr detail, uint bytes, out uint needed, ref DeviceData info);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("setupapi.dll", ExactSpelling = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr devices);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Locate_DevNodeW(out uint node, string instance, uint flags);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("cfgmgr32.dll", ExactSpelling = true)]
        private static extern uint CM_Get_Parent(out uint parent, uint node, uint flags);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("cfgmgr32.dll", ExactSpelling = true)]
        private static extern uint CM_Get_DevNode_Registry_PropertyW(uint node, uint key, out uint type,
            [Out] byte[] data, ref uint size, uint flags);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("cfgmgr32.dll", ExactSpelling = true)]
        private static extern uint CM_Get_DevNode_Status(out uint status, out uint problemCode, uint node, uint flags);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Get_Device_ID_List_SizeW(out uint count, string filter, uint flags);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Get_Device_ID_ListW(string filter, [Out] char[] items, uint count, uint flags);

        /** @brief Accept only the complete hardware IDs declared by the signed display INF. */
        internal static bool IsVirtualId(string value) {
            return String.Equals(value, @"Root\MttVDD", StringComparison.OrdinalIgnoreCase) ||
                   String.Equals(value, "MttVDD", StringComparison.OrdinalIgnoreCase);
        }

        /** @brief A stopped or failed devnode cannot carry a session. */
        private static bool Started(uint node) {
            uint status, problem;
            return CM_Get_DevNode_Status(out status, out problem, node, 0) == 0 &&
                   (status & 8) != 0 && problem == 0;
        }

        /** @brief Match a started display node by its complete REG_MULTI_SZ hardware identifiers. */
        private static bool Matches(uint node) {
            var data = new byte[4096];
            uint size = (uint)data.Length, type;
            if (!Started(node) || CM_Get_DevNode_Registry_PropertyW(node, 2, out type, data, ref size, 0) != 0 ||
                type != 7 || size > data.Length || size % 2 != 0) return false;
            return Encoding.Unicode.GetString(data, 0, (int)size).Split('\0').Any(IsVirtualId);
        }

        /** @brief Resolve a monitor interface through Windows, without parsing the opaque symbolic link.
         * @see https://learn.microsoft.com/windows/win32/api/setupapi/nf-setupapi-setupdigetdeviceinterfacedetailw
         */
        internal static bool VirtualParent(string path) {
            if (String.IsNullOrEmpty(path)) return false;
            var devices = SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero);
            if (devices == new IntPtr(-1) || devices == IntPtr.Zero) return false;
            try {
                var item = new InterfaceData { Size = Marshal.SizeOf(typeof(InterfaceData)) };
                if (!SetupDiOpenDeviceInterfaceW(devices, path, 0, ref item) || (item.Flags & 1) == 0) return false;
                var info = new DeviceData { Size = Marshal.SizeOf(typeof(DeviceData)) };
                uint needed;
                // With no detail buffer Windows fills SP_DEVINFO_DATA and returns ERROR_INSUFFICIENT_BUFFER.
                if (SetupDiGetDeviceInterfaceDetailW(devices, ref item, IntPtr.Zero, 0, out needed, ref info) ||
                    Marshal.GetLastWin32Error() != 122 || needed < 8 || info.Instance == 0) return false;
                uint node = info.Instance;
                for (int depth = 0; depth < 4; depth++) {
                    if (Matches(node)) return true;
                    uint parent;
                    if (CM_Get_Parent(out parent, node, 0) != 0) break;
                    node = parent;
                }
                return false;
            } finally { SetupDiDestroyDeviceInfoList(devices); }
        }

        /** @brief Inspect only the display class or the named virtual gamepad bus service. */
        internal static bool Present(bool controller) {
            string filter = controller ? "ViGEmBus" : "{4d36e968-e325-11ce-bfc1-08002be10318}";
            // PRESENT | SERVICE | DONOTGENERATE prevents synthesizing a legacy service node on lookup.
            uint flags = controller ? 0x10000142u : 0x300u;
            uint count;
            if (CM_Get_Device_ID_List_SizeW(out count, filter, flags) != 0 || count < 2 || count > 65536) return false;
            var items = new char[count];
            if (CM_Get_Device_ID_ListW(filter, items, count, flags) != 0) return false;
            foreach (string id in new string(items).Split(new char[] { '\0' }, StringSplitOptions.RemoveEmptyEntries)) {
                uint node;
                if (CM_Locate_DevNodeW(out node, id, 0) == 0 && (controller ? Started(node) : Matches(node))) return true;
            }
            return false;
        }
    }

    /** @brief Immutable identity and current signal of one Windows display path. */
    internal sealed class Output {
        internal long Adapter; ///< Target adapter, independent of the render adapter.
        internal uint Target; ///< Target ID on this adapter.
        internal string Source; ///< GDI source name, matched against Sunshine's fresh enumeration.
        internal string MonitorPath; ///< Used in memory only to reject target reuse.
        internal int Width, Height; ///< Source pixels.
        internal double Refresh; ///< Target refresh in Hz.
        internal bool Virtual, Clone; ///< Verified virtual driver and clone status.
        internal string Color = "Color unknown"; ///< Distinguish Windows HDR from wide color and SDR.

        /** @brief A primary display change can renumber GDI sources while the hardware stays the same. */
        internal bool SameHardware(Output other) {
            return other != null && Virtual && other.Virtual && !Clone && !other.Clone && !String.IsNullOrEmpty(Source) &&
                !String.IsNullOrEmpty(other.Source) && !String.IsNullOrEmpty(MonitorPath) && Adapter == other.Adapter && Target == other.Target &&
                String.Equals(MonitorPath, other.MonitorPath, StringComparison.OrdinalIgnoreCase);
        }

        /** @brief During the short startup probe the source number must stay fixed as well. */
        internal bool Same(Output other) {
            return SameHardware(other) && String.Equals(Source, other.Source, StringComparison.OrdinalIgnoreCase);
        }

        /** @brief Exclude identifying information from the visible signal. */
        internal string Summary() {
            string size = Width > 0 && Height > 0 ? Width + " × " + Height : "Resolution unknown";
            return size + (Refresh >= 1 ? " · " + Refresh.ToString("0.##", CultureInfo.InvariantCulture) + " Hz" : "") +
                " · " + Color;
        }
    }

    /** @brief Read active paths for diagnostics. Standby support lives separately in PanelLayout.cs. */
    internal static partial class Screens {
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] byte[] pathData, ref uint modes,
            [Out] byte[] modeData, IntPtr topology);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern int DisplayConfigGetDeviceInfo([In, Out] byte[] request);

        /** @brief A disconnected Remote Desktop user can still own a running Sunshine process. */
        internal static bool OnConsole() {
            return DesktopSwitch.ConsoleActive();
        }

        /** @brief Form a bounded GET request with the SDK's 20-byte DISPLAYCONFIG_DEVICE_INFO_HEADER. */
        internal static byte[] Request(int kind, int length, long adapter, uint target) {
            byte[] request = new byte[length];
            BitConverter.GetBytes(kind).CopyTo(request, 0);
            BitConverter.GetBytes(length).CopyTo(request, 4);
            BitConverter.GetBytes(adapter).CopyTo(request, 8);
            BitConverter.GetBytes(target).CopyTo(request, 16);
            return request;
        }

        /** @brief Read a fixed-width NUL-terminated WCHAR array. */
        private static string Field(byte[] request, int offset, int length) {
            if (DisplayConfigGetDeviceInfo(request) != 0) return "";
            string value = Encoding.Unicode.GetString(request, offset, length);
            int end = value.IndexOf('\0');
            return end > 0 ? value.Substring(0, end) : "";
        }

        /** @brief Color depth and the user's HDR preference are insufficient evidence of active HDR. */
        internal static string Color(uint flags, uint active, bool modern) {
            if (modern && active == 2 && (flags & 2) != 0) return "HDR active";
            if (modern && active == 1) return "Wide color";
            if (modern && (flags & 16) != 0) return (flags & 8) == 0 ? "HDR off" : "HDR restricted";
            if (!modern && (flags & 2) != 0) return "Advanced color";
            if (!modern && (flags & 1) != 0) return "Advanced color off";
            return "SDR";
        }

        /** @brief Prefer Windows 11's activeColorMode. Legacy APIs conflate WCG and HDR. */
        private static string ReadColor(long adapter, uint id) {
            var modern = Request(15, 36, adapter, id);
            if (DisplayConfigGetDeviceInfo(modern) == 0)
                return Color(BitConverter.ToUInt32(modern, 20), BitConverter.ToUInt32(modern, 32), true);
            var old = Request(9, 32, adapter, id);
            return DisplayConfigGetDeviceInfo(old) == 0 ? Color(BitConverter.ToUInt32(old, 20), 0, false) : "Color unknown";
        }

        /** @brief Decode only an active path with an in-bounds source mode of the correct adapter and ID. */
        internal static Output Parse(byte[] paths, int offset, byte[] modes, uint modeCount) {
            if (paths == null || modes == null || offset < 0 || offset > paths.Length - 72 ||
                modeCount > modes.Length / 64 || BitConverter.ToUInt32(paths, offset + 60) == 0 ||
                (BitConverter.ToUInt32(paths, offset + 68) & 1) == 0) return null;
            uint index = BitConverter.ToUInt32(paths, offset + 12);
            if (index >= modeCount) return null;
            int m = (int)index * 64;
            if (BitConverter.ToUInt32(modes, m) != 1 ||
                BitConverter.ToUInt32(modes, m + 4) != BitConverter.ToUInt32(paths, offset + 8) ||
                BitConverter.ToInt64(modes, m + 8) != BitConverter.ToInt64(paths, offset)) return null;
            uint numerator = BitConverter.ToUInt32(paths, offset + 48), denominator = BitConverter.ToUInt32(paths, offset + 52);
            double hz = denominator == 0 ? 0 : numerator / (double)denominator;
            int width = BitConverter.ToInt32(modes, m + 16), height = BitConverter.ToInt32(modes, m + 20);
            if (width < 64 || height < 64 || width > 32768 || height > 32768) return null;
            return new Output { Width = width, Height = height, Refresh = hz > 1000 ? 0 : hz,
                Adapter = BitConverter.ToInt64(paths, offset + 20), Target = BitConverter.ToUInt32(paths, offset + 28) };
        }

        /** @brief Keep every active path in the join, including physical clone targets. */
        internal static List<Output> Active() {
            for (int attempt = 0; attempt < 3; attempt++) {
                uint count, n;
                if (GetDisplayConfigBufferSizes(2, out count, out n) != 0 || count == 0 || n == 0 ||
                    count > 128 || n > 512) break;
                byte[] paths = new byte[72 * count], modes = new byte[64 * n];
                int status = QueryDisplayConfig(2, ref count, paths, ref n, modes, IntPtr.Zero);
                if (status == 122) continue;
                if (status != 0 || count > paths.Length / 72 || n > modes.Length / 64) break;
                var list = new List<Output>();
                for (int i = 0; i < count; i++) {
                    int p = i * 72;
                    var output = Parse(paths, p, modes, n);
                    if (output == null) return new List<Output>();
                    output.Source = Field(DisplayTarget.SourceRequest(BitConverter.ToInt64(paths, p),
                        BitConverter.ToUInt32(paths, p + 8)), 20, 64);
                    if (String.IsNullOrEmpty(output.Source)) return new List<Output>();
                    output.MonitorPath = Field(Request(2, 420, output.Adapter, output.Target), 164, 256);
                    output.Virtual = !String.IsNullOrEmpty(output.MonitorPath) && DeviceNode.VirtualParent(output.MonitorPath);
                    output.Color = ReadColor(output.Adapter, output.Target);
                    list.Add(output);
                }
                foreach (Output screen in list)
                    screen.Clone = list.Count(d => String.Equals(d.Source, screen.Source, StringComparison.OrdinalIgnoreCase)) > 1;
                return list;
            }
            return new List<Output>();
        }

        /** @brief Bind exactly one active, extended virtual display. Never select a physical display on failure. */
        internal static Output OnlyVirtual(IEnumerable<Output> displays) {
            var matches = displays.Where(x => x.Virtual).ToList();
            if (matches.Count != 1 || matches[0].Clone || !matches[0].Same(matches[0]))
                throw new InvalidOperationException("Use Extend in Windows and keep exactly one active Virtual Display Driver screen.");
            return matches[0];
        }
    }
}
