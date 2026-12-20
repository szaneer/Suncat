/**
 * @file HostSession.cs
 * @brief Launch and observe only this installation's Sunshine process.
 */
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;

namespace Suncat {
    /** @brief Manage a first-run loopback probe, then a normal per-user host. */
    internal sealed class HostSession : IDisposable {
        private readonly Package paths; ///< Per-user install.
        private DisplayLease display; ///< Optional, no driver changes.
        private Process host; ///< Normal streaming process. Never terminate on application disposal.
        internal bool Headless { get { return display != null; } } ///< Whether a virtual monitor is currently held.
        internal string DisplayError { get { return display == null ? null : display.Failure; } } ///< Watchdog warning.

        /** @brief Query the owning PID of an IPv4 listener on the local Windows PC. */
        [DllImport("iphlpapi.dll", SetLastError = true)]
        private static extern uint GetExtendedTcpTable(IntPtr table, ref uint bytes, bool order, uint family, int type, uint reserved);

        /** @brief Attach only to an existing console belonging to the validated child. */
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(uint process);

        /** @brief Stop sharing the child's console. */
        [DllImport("kernel32.dll")]
        private static extern bool FreeConsole();

        /** @brief Ignore CTRL+C in the launcher while sending it to the standalone host. */
        [DllImport("kernel32.dll")]
        private static extern bool SetConsoleCtrlHandler(IntPtr callback, bool add);

        /** @brief Send the native shutdown signal to a single, dedicated console. */
        [DllImport("kernel32.dll")]
        private static extern bool GenerateConsoleCtrlEvent(uint ctrlEvent, uint group);

        /** @brief Do not send a console signal when the console is shared with other processes. */
        [DllImport("kernel32.dll")]
        private static extern uint GetConsoleProcessList([Out] uint[] ids, uint count);

        /** @brief Use the runtime folder selected by the launcher. */
        internal HostSession(Package package) { paths = package; }

        /** @brief Parse TCP_TABLE_OWNER_PID_LISTENER records with network-order ports. */
        internal static bool OwnsPort(byte[] table, int pid, int port, bool loopback) {
            if (table == null || table.Length < 4) return false;
            int count = BitConverter.ToInt32(table, 0);
            if (count < 0 || count > (table.Length - 4) / 24) return false;
            bool found = false;
            for (int i = 0; i < count; i++) {
                int offset = 4 + i * 24;
                int local = table[offset + 8] * 256 + table[offset + 9];
                uint ip = BitConverter.ToUInt32(table, offset + 4);
                if (local != port) continue;
                // Reject ambiguous ownership, even if one row belongs to our child.
                if (found || BitConverter.ToInt32(table, offset + 20) != pid ||
                    ip != (loopback ? 0x0100007fu : 0u)) return false;
                found = true;
            }
            return found;
        }

        /** @brief Read the host's local listeners without making requests to other machines. */
        private static bool Ready(Process process, bool local) {
            if (process == null || process.HasExited) return false;
            uint bytes = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref bytes, false, 2, 3, 0);
            if (bytes < 4 || bytes > 16777216) return false;
            IntPtr buffer = Marshal.AllocHGlobal((int)bytes);
            try {
                if (GetExtendedTcpTable(buffer, ref bytes, false, 2, 3, 0) != 0) return false;
                var data = new byte[bytes];
                Marshal.Copy(buffer, data, 0, (int)bytes);
                return OwnsPort(data, process.Id, HostConfig.Port + 1, local) &&
                    OwnsPort(data, process.Id, HostConfig.Port, local);
            } finally { Marshal.FreeHGlobal(buffer); }
        }

        /** @brief Match the exact installed path before adopting a process that restarted itself. */
        internal bool FindRunning() {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return false;
            if (host != null && !host.HasExited) return true;
            if (host != null) { host.Dispose(); host = null; }
            foreach (var candidate in Process.GetProcessesByName("sunshine")) {
                try {
                    if (String.Equals(paths.Exe, candidate.MainModule.FileName, StringComparison.OrdinalIgnoreCase)
                        && Ready(candidate, false)) {
                        host = candidate;
                        return true;
                    }
                } catch (Win32Exception) { /* Another user's process is outside our scope. */ }
                  catch (InvalidOperationException) { /* Process exited during enumeration. */ }
                finally { if (candidate != host) candidate.Dispose(); }
            }
            return false;
        }

        /** @brief Recheck socket ownership even when we still have a live process handle. */
        internal bool DashboardReady() {
            return FindRunning() && Ready(host, false);
        }

        /** @brief Launch a hidden console so Sunshine can restart itself using its own API. */
        private Process Launch(string args) {
            paths.VerifyBinary();
            var info = new ProcessStartInfo(paths.Exe, args) {
                WorkingDirectory = paths.Home,
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            Process process = Process.Start(info);
            if (process == null) throw new InvalidOperationException("Windows could not start Sunshine.");
            return process;
        }

        /** @brief Fail closed if either listener is missing or on the wrong interface. */
        private static void WaitReady(Process process, bool local, CancellationToken token) {
            Stopwatch watch = Stopwatch.StartNew();
            while (watch.Elapsed < TimeSpan.FromSeconds(60)) {
                token.ThrowIfCancellationRequested();
                if (process.HasExited) throw new InvalidOperationException("Sunshine exited during startup. Check sunshine.log in the config folder.");
                if (Ready(process, local)) return;
                token.WaitHandle.WaitOne(250);
            }
            throw new TimeoutException("Sunshine did not open its expected ports. Check the log, your displays and other streaming apps.");
        }

        /** @brief Prefer the host's SIGINT handler. Forced cleanup is limited to the temporary loopback probe. */
        private static void Shutdown(Process process, bool ownProbe) {
            if (process == null || process.HasExited) return;
            bool sent = false;
            if (AttachConsole((uint)process.Id)) {
                try {
                    uint[] ids = new uint[3];
                    uint count = GetConsoleProcessList(ids, 3);
                    uint self;
                    using (Process current = Process.GetCurrentProcess()) self = (uint)current.Id;
                    if (count == 2 && Array.IndexOf(ids, self) >= 0 && Array.IndexOf(ids, (uint)process.Id) >= 0 &&
                        SetConsoleCtrlHandler(IntPtr.Zero, true)) {
                        sent = GenerateConsoleCtrlEvent(0, 0);
                        if (sent) process.WaitForExit(9000);
                    }
                } finally {
                    FreeConsole();
                    SetConsoleCtrlHandler(IntPtr.Zero, false);
                }
            }
            if (!process.HasExited && ownProbe) {
                process.Kill();
                process.WaitForExit(5000);
            }
            if (!process.HasExited)
                throw new InvalidOperationException("Quit Sunshine using its tray menu to finish stopping the host.");
        }

        /** @brief Open a fixed local HTTPS page using the user's default browser. */
        internal static void Browse(bool welcome) {
            Process.Start(new ProcessStartInfo(HostConfig.Dashboard + (welcome ? "welcome" : "")) { UseShellExecute = true });
        }

        /** @brief During first run the native setup page listens only on 127.0.0.1.
         * The launcher never handles a plaintext password or accepts a network-supplied display identifier.
         */
        private void Bootstrap(bool virtualScreen, bool account, Action<string> status, CancellationToken token) {
            status(virtualScreen ? "Finding Suncat Panel in Sunshine…" : "Starting local setup…");
            using (Process probe = Launch(HostConfig.LaunchArguments(true, false))) {
                try {
                    WaitReady(probe, true, token);
                    if (virtualScreen) {
                        string id = null;
                        for (int i = 0; i < 24 && id == null; i++) {
                            token.ThrowIfCancellationRequested();
                            try { id = HostConfig.FindMonitor(HostConfig.ReadShared(paths.Log)); }
                            catch (IOException) { /* Wait for Sunshine's asynchronous log sink. */ }
                            if (id == null) token.WaitHandle.WaitOne(200);
                        }
                        if (id == null)
                            throw new InvalidOperationException("Suncat Panel was not found. Close other virtual display apps or start with your existing screen.");
                        if (!File.Exists(paths.HeadlessConfig)) {
                            Package.Atomic(paths.HeadlessConfig, Package.Utf8.GetBytes(HostConfig.Headless(id)));
                        } else {
                            string previous = File.ReadAllText(paths.HeadlessConfig);
                            if (!System.Text.RegularExpressions.Regex.IsMatch(previous,
                                @"(?im)^\s*output_name\s*=\s*" + System.Text.RegularExpressions.Regex.Escape(id) + @"\s*$"))
                                throw new InvalidOperationException("The virtual display ID changed. Back up and move headless.conf to rebuild its settings.");
                        }
                    }
                    if (!account) {
                        status("Create the dashboard login in your browser. Check that the address is 127.0.0.1:48190.");
                        if (!Ready(probe, true)) throw new InvalidOperationException("Local setup is no longer available. Start Suncat again.");
                        Browse(true);
                        while (!HostConfig.HasAccount(paths.State)) {
                            token.ThrowIfCancellationRequested();
                            if (probe.HasExited) throw new InvalidOperationException("Local setup ended before an account was saved.");
                            token.WaitHandle.WaitOne(500);
                        }
                        token.WaitHandle.WaitOne(1000); // Allow the native response and state write to complete.
                    }
                } finally { Shutdown(probe, true); }
            }
        }

        /** @brief Start a signed-in user's host and separate its display profile from other installations. */
        internal void Start(bool virtualScreen, string lan, Action<string> status, CancellationToken token) {
            if (FindRunning()) return;
            HostConfig.CheckPorts();
            HostConfig.CheckProfile(paths.DesktopConfig);
            bool account = HostConfig.HasAccount(paths.State);
            if (virtualScreen) {
                status("Adding a temporary Suncat Panel…");
                display = new DisplayLease();
                token.WaitHandle.WaitOne(2200);
            }
            try {
                if (virtualScreen || !account) {
                    Bootstrap(virtualScreen, account, status, token);
                    paths.InstallWeb(lan, false);
                }
                token.ThrowIfCancellationRequested();
                if (!HostConfig.HasAccount(paths.State))
                    throw new InvalidOperationException("No dashboard account was found. Reopen Suncat to finish setup.");
                status("Opening the Moonlight host…");
                if (virtualScreen) HostConfig.CheckProfile(paths.HeadlessConfig);
                host = Launch(HostConfig.LaunchArguments(false, virtualScreen));
                // Once the real host is launched, closing the launcher must not interrupt a game.
                WaitReady(host, false, CancellationToken.None);
            } catch {
                if (host == null || host.HasExited) Release();
                throw;
            }
        }

        /** @brief A user's explicit stop request targets only our host's dedicated console. */
        internal void Stop() {
            Shutdown(host, false);
            Release();
        }

        /** @brief Remove only the managed monitor. */
        internal void Release() {
            if (display != null) { display.Dispose(); display = null; }
        }

        /** @brief The streaming host remains a native user process when the launcher closes. */
        public void Dispose() {
            Release();
            if (host != null) host.Dispose();
        }
    }
}
