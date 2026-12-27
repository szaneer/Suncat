/**
 * @file DesktopSwitch.cs
 * @brief Interactive return of the caller's own active Windows desktop to its console.
 * @see https://learn.microsoft.com/windows-server/administration/windows-commands/tscon
 *
 * No service, scheduled action, logon, session selector, remote command, credentials or retries.
 * The caller must confirm the local privacy and recovery warnings on the foreground window.
 */
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Suncat {
    /** @brief Permit an explicit return from this user's unlocked, interactive RDP session only. */
    internal static class DesktopSwitch {
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern uint WTSGetActiveConsoleSessionId();
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("wtsapi32.dll", ExactSpelling = true)]
        private static extern bool WTSQuerySessionInformationW(IntPtr server, uint session, int query, out IntPtr data, out uint count);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("wtsapi32.dll", ExactSpelling = true)]
        private static extern void WTSFreeMemory(IntPtr data);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr GetForegroundWindow();
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool GetUserObjectInformationW(IntPtr handle, int index, StringBuilder name, uint bytes, out uint count);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool CloseDesktop(IntPtr handle);

        /** @brief A lock or Windows security prompt can own the input desktop even in WTSActive state. */
        private static bool OrdinaryDesktop() {
            IntPtr input = OpenInputDesktop(0, false, 1); // DESKTOP_READOBJECTS
            if (input == IntPtr.Zero) return false;
            try {
                uint length;
                var name = new StringBuilder(256);
                return GetUserObjectInformationW(input, 2, name, 512, out length) && length <= 512 &&
                    String.Equals(name.ToString(), "Default", StringComparison.OrdinalIgnoreCase);
            } finally { CloseDesktop(input); }
        }

        /** @brief Only a current, active, unlocked local session may start a virtual host. */
        internal static bool Local(int own, uint console, int protocol, int state, bool desktop) {
            return own > 0 && own == console && protocol == 0 && state == 0 && desktop;
        }

        /** @brief Read fresh WTS state after each connection change in this process. */
        internal static bool ConsoleActive() {
            using (var self = Process.GetCurrentProcess()) {
                uint id = (uint)self.SessionId;
                return Local(self.SessionId, WTSGetActiveConsoleSessionId(), Query(id, 16), Query(id, 8), OrdinaryDesktop());
            }
        }

        /** @brief Do not suggest moving a disconnected, locked, local or unrecognized session. */
        internal static bool InRemoteSession() {
            using (var self = Process.GetCurrentProcess()) {
                uint id = (uint)self.SessionId;
                return id > 0 && Query(id, 16) == 2 && Query(id, 8) == 0 && OrdinaryDesktop();
            }
        }

        /** @brief Require active RDP, a distinct empty console and an owner window. Unknown state is a denial. */
        internal static bool Allowed(int own, uint console, int protocol, int state, bool empty, bool foreground) {
            return own > 0 && own != console && console != UInt32.MaxValue && protocol == 2 && state == 0 && empty && foreground;
        }

        /** @brief Query only local state, protocol or the presence of a console user. Never copy a user name. */
        private static int Query(uint id, int key) {
            IntPtr data;
            uint length;
            if (!WTSQuerySessionInformationW(IntPtr.Zero, id, key, out data, out length)) return -1;
            try {
                if (data == IntPtr.Zero || length < 2) return -1;
                if (key == 5) return Marshal.ReadInt16(data) == 0 ? 0 : 1; // WTSUserName
                if (key == 16) return Marshal.ReadInt16(data); // WTSClientProtocolType
                if (key == 8 && length >= 4) return Marshal.ReadInt32(data); // WTSConnectState
                return -1;
            } finally { WTSFreeMemory(data); }
        }

        /** @brief Return the current process's own session ID or reject an unsafe handoff. */
        private static int Eligible(Form owner) {
            using (var self = Process.GetCurrentProcess()) {
                uint id = WTSGetActiveConsoleSessionId();
                if (id == UInt32.MaxValue || !Allowed(self.SessionId, id, Query((uint)self.SessionId, 16),
                    Query((uint)self.SessionId, 8), Query(id, 5) == 0,
                    owner.Visible && owner.ContainsFocus && GetForegroundWindow() == owner.Handle && OrdinaryDesktop()))
                    throw new InvalidOperationException("Windows could not verify an active Remote Desktop and an empty console. Sign in on the PC directly.");
                return self.SessionId;
            }
        }

        /** @brief Windows handles the requested transfer, permission prompt and access check. No shell command interpreter. */
        internal static async Task<bool> ConfirmAndReturn(Form owner, bool sudo, bool xbox) {
            int session = Eligible(owner);
            if (MessageBox.Show(owner,
                "This disconnects Remote Desktop and moves your current signed-in session to the PC. " +
                "The PC may be unlocked and visible to anyone nearby, even with a virtual monitor.\r\n\r\n" +
                "Continue only if the PC is physically secure, you have another way to sign in, and you want to start streaming. " +
                (sudo ? "" : "Suncat may temporarily extend the desktop onto a standby Virtual Display Driver screen. ") +
                "If Windows App is your only recovery option, choose No. Windows may ask for approval.\r\n\r\n" +
                "Move this session and start the virtual host?",
                "Return to the gaming PC?", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return false;
            HostSession.CheckInstall(Package.Current(), xbox);
            if (Eligible(owner) != session || (sudo ? DisplayLease.Find() == null : !DeviceNode.Present(false)))
                throw new InvalidOperationException("The session or driver changed. Refresh first.");
            string transfer = Path.Combine(Environment.SystemDirectory, "tscon.exe");
            if (!File.Exists(transfer)) throw new InvalidOperationException("Windows session transfer is unavailable on this PC.");
            using (var command = Process.Start(new ProcessStartInfo(transfer, session.ToString(CultureInfo.InvariantCulture) + " /dest:console") {
                WorkingDirectory = Environment.SystemDirectory, Verb = "runas", UseShellExecute = true
            })) {
                if (command == null) throw new InvalidOperationException("Windows could not open session transfer.");
                bool finished = await Task.Run(() => command.WaitForExit(20000));
                if (!finished || command.ExitCode != 0)
                    throw new InvalidOperationException("Windows did not confirm the transfer. Check the current desktop before continuing.");
            }
            int stable = 0;
            for (int i = 0; i < 50; i++) {
                await Task.Delay(400);
                if (Screens.OnConsole()) stable++;
                else stable = 0;
                if (stable >= 4) return true;
            }
            throw new InvalidOperationException("No stable console was detected. Reconnect in Windows App and check the display.");
        }
    }
}
