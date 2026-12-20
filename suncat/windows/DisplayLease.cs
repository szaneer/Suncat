/**
 * @file DisplayLease.cs
 * @brief Opt-in user-mode interface for an already installed SudoVDA 0.2 driver.
 * @see https://github.com/SudoMaker/SudoVDA/blob/master/Common/Include/sudovda-ioctl.h
 *
 * Does not install a driver, change its registry settings or remove another application's display.
 */
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Suncat {
    /** @brief Hold one virtual display while the user is running a headless host. */
    internal sealed class DisplayLease : IDisposable {
        private static readonly Guid DeviceClass = new Guid("e5bcc234-1e0c-418a-a0d4-ef8b7501414d"); ///< Public SudoVDA interface.
        internal static readonly Guid DisplayId = new Guid("55fedffd-3a38-46ff-ae48-07f4d310af4c"); ///< Stable Suncat-only monitor identity.
        private const uint Version = 0x8ff, Add = 0x800, Remove = 0x801, Ping = 0x888, Watchdog = 0x803; ///< Public protocol functions.
        private readonly object gate = new object(); ///< Serializes ping, resume and removal.
        private SafeFileHandle handle; ///< Only the selected SudoVDA device.
        private Timer heartbeat; ///< No rendering or capture happens here.
        private bool created; ///< Remove only after successful creation.
        private bool disposed; ///< Ignore pending ticks during shutdown.
        private long previous; ///< Detect a large scheduling gap across system sleep.
        private uint timeout; ///< Driver timeout in seconds.
        private volatile DisplayTarget target; ///< Current SudoVDA target, replaced on a fresh ADD response.
        internal volatile string Failure; ///< Actionable error surfaced by the window.

        /** @brief Query the MULTI_SZ size of the installed, active interface list. */
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Get_Device_Interface_List_SizeW(out uint size, ref Guid interfaceClass, string id, uint flags);

        /** @brief Obtain device paths from the Windows configuration manager. */
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Get_Device_Interface_ListW(ref Guid interfaceClass, string id, [Out] char[] data, uint size, uint flags);

        /** @brief Open the existing device using shared Windows file access. */
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        private static extern SafeFileHandle CreateFileW(string name, uint access, uint sharing, IntPtr security, uint creation, uint attributes, IntPtr template);

        /** @brief Exchange one fixed-size request using the driver's documented buffered interface. */
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle file, uint code, [In] byte[] input, uint inputLength,
            [Out] byte[] output, uint outputLength, out uint count, IntPtr overlapped);

        /** @brief Inspect presence without opening the device or creating a monitor. */
        internal static string Find() {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return null;
            Guid id = DeviceClass;
            uint size;
            if (CM_Get_Device_Interface_List_SizeW(out size, ref id, null, 0) != 0 || size < 2 || size > 65536) return null;
            char[] paths = new char[size];
            if (CM_Get_Device_Interface_ListW(ref id, null, paths, size, 0) != 0) return null;
            string[] found = new String(paths).Split(new char[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
            return found.Length == 1 ? found[0] : null;
        }

        /** @brief Serialize the 56-byte ADD request with native Deck LCD timing in millihertz. */
        internal static byte[] AddRequest() {
            byte[] bytes = new byte[56];
            BitConverter.GetBytes(1280u).CopyTo(bytes, 0);
            BitConverter.GetBytes(800u).CopyTo(bytes, 4);
            BitConverter.GetBytes(60000u).CopyTo(bytes, 8);
            DisplayId.ToByteArray().CopyTo(bytes, 12);
            Encoding.ASCII.GetBytes(HostConfig.Monitor).CopyTo(bytes, 28);
            Encoding.ASCII.GetBytes("SUNCAT000001").CopyTo(bytes, 42);
            return bytes;
        }

        /** @brief Use only the public version family of the documented structures. */
        internal static bool Supported(byte[] version) {
            return version != null && version.Length == 4 && version[0] == 0 && version[1] == 2;
        }

        /** @brief Validate response length before inspecting any driver data. */
        private byte[] Exchange(uint function, byte[] input, uint length) {
            uint count;
            byte[] result = length == 0 ? null : new byte[length];
            if (!DeviceIoControl(handle, (0x22u << 16) | (function << 2), input,
                input == null ? 0u : (uint)input.Length, result, length, out count, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if (count != length) throw new InvalidDataException("Unexpected reply from SudoVDA.");
            return result;
        }

        /** @brief Open the selected driver and add only the Suncat monitor. */
        internal DisplayLease() {
            string path = Find();
            if (path == null) throw new InvalidOperationException("SudoVDA was not detected. Choose your existing display or install a supported driver first.");
            try {
                handle = CreateFileW(path, 0xc0000000u, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
                if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
                if (!Supported(Exchange(Version, null, 4)))
                    throw new InvalidOperationException("This version of SudoVDA is incompatible. Choose your existing display.");
                timeout = BitConverter.ToUInt32(Exchange(Watchdog, null, 8), 0);
                target = new DisplayTarget(Exchange(Add, AddRequest(), 12));
                created = true;
                previous = DateTime.UtcNow.Ticks;
                heartbeat = new Timer(Tick, null, 250, timeout == 1 ? 250 : 500);
            } catch {
                Dispose();
                throw;
            }
        }

        /** @brief Inspect the latest target without blocking the watchdog or changing display settings. */
        internal PanelRoute Inspect() { return target.Inspect(); }

        /** @brief Keep the lease alive and reassert the same monitor GUID after a long suspend. */
        private void Tick(object state) {
            lock (gate) {
                if (disposed) return;
                try {
                    long now = DateTime.UtcNow.Ticks;
                    Exchange(Ping, null, 0);
                    if (timeout != 0 && now - previous >= TimeSpan.TicksPerSecond * (long)timeout)
                        target = new DisplayTarget(Exchange(Add, AddRequest(), 12));
                    previous = now;
                    Failure = null;
                } catch (Exception ex) {
                    Failure = "The virtual display stopped responding. Quit Sunshine and reopen Suncat. " + ex.Message;
                }
            }
        }

        /** @brief Drop the lease in order, leaving any displays managed by Apollo alone. */
        public void Dispose() {
            lock (gate) {
                if (disposed) return;
                disposed = true;
                if (heartbeat != null) heartbeat.Dispose();
                if (handle != null && !handle.IsInvalid) {
                    try {
                        if (created) Exchange(Remove, DisplayId.ToByteArray(), 0);
                    } catch (Win32Exception) { /* The device can disappear on unplug or sign-out. */ }
                      catch (InvalidDataException) { /* The handle is closed in all cases. */ }
                }
                if (handle != null) handle.Dispose();
            }
        }
    }
}
