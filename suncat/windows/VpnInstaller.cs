/**
 * @file VpnInstaller.cs
 * @brief Interactive setup of the official, signed x64 Windows networking clients.
 *
 * The exact MSIs are pinned to Microsoft winget manifests. Only an explicit
 * local install action can start Windows Installer. No account login, tunnel
 * secret, shell command, service parameter or MSI path comes from the web UI.
 */
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Threading;

namespace Suncat {
    /** @brief Fixed, trusted vendor programs. Never resolve a CLI from the working directory or PATH. */
    internal sealed class VpnInstaller {
        internal static readonly VpnInstaller Tailscale = new VpnInstaller(
            "Tailscale", "1.106.6", "tailscale-ipn.exe",
            "https://pkgs.tailscale.com/stable/tailscale-setup-1.106.6-amd64.msi", 171610112,
            "9b7bef47bc3b6eb717118fc591413321eb0737c59b801c5347ec71dd25cab38b");
        internal static readonly VpnInstaller WireGuard = new VpnInstaller(
            "WireGuard", "1.1.1", "wireguard.exe",
            "https://download.wireguard.com/windows-client/wireguard-amd64-1.1.1.msi", 3293184,
            "7bfed60ad61b785c914b38b61555a975488e1d3ec472dbfb2fcdf498fca75242");
        internal readonly string Name, Version, Application, Source, Digest; ///< Pinned vendor, UI and package information.
        internal readonly long Bytes; ///< Exact maximum for this release.
        private static readonly string Programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles); ///< Native x64 programs.

        /** @brief Only the two reviewed download recipes can be constructed. */
        private VpnInstaller(string name, string version, string application, string source, long length, string hash) {
            Name = name; Version = version; Application = application;
            Source = source; Bytes = length; Digest = hash;
        }

        /** @brief Resolve one executable within the system-managed vendor directory. */
        private string ProgramPath(string file) {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT || String.IsNullOrWhiteSpace(Programs)) return null;
            string path = Path.Combine(Programs, Name, file);
            if (!File.Exists(path)) return null;
            Package.CheckPath(Programs, path);
            return path;
        }

        /** @brief Find the vendor's supported UI without changing an existing installation. */
        internal string App { get { return ProgramPath(Application); } }

        /** @brief Locate the Tailscale CLI for status only. No WireGuard configuration is ever read. */
        internal static string StatusTool { get { return Tailscale.ProgramPath("tailscale.exe"); } }

        /** @brief Verify the original release independently of Windows publisher policy. */
        internal bool Matches(Stream file) {
            return file.Length == Bytes && Package.Digest(file) == Digest;
        }

        /** @brief Show native, interactive Windows Installer. Never use quiet flags or request a reboot. */
        internal static string Arguments(string file) {
            if (String.IsNullOrWhiteSpace(file) || file.IndexOfAny(new char[] { '\0','\r','\n','"' }) >= 0 ||
                !file.EndsWith(".msi", StringComparison.OrdinalIgnoreCase) || !Path.IsPathRooted(file))
                throw new ArgumentException("Invalid Windows Installer path.");
            return "/i \"" + file + "\" /norestart";
        }

        /** @brief Require both a pinned package and a valid Windows Authenticode chain with revocation checking. */
        internal void Install(Package package, Action<string> status, CancellationToken token) {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT || !Environment.Is64BitProcess)
                throw new PlatformNotSupportedException("These installers require x64 Windows.");
            if (App != null) throw new InvalidOperationException(Name + " is already installed. Refresh to use it.");
            Directory.CreateDirectory(package.Root);
            Package.CheckPath(package.Root, package.Root);
            string folder = Path.Combine(package.Root, "setup-" + Guid.NewGuid().ToString("N"));
            string file = Package.SafePath(package.Root, Path.GetFileName(folder) + "/" + Name + "-" + Version + ".msi");
            Directory.CreateDirectory(folder);
            try {
                using (FileStream output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                    Package.Fetch(Source, Bytes, output, n => status("Downloading " + Name + "   " + n + "%"), token)
                        .GetAwaiter().GetResult();
                }
                status("Checking the package and Windows signature…");
                Package.CheckPath(package.Root, file);
                using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) {
                    if (!Matches(input)) throw new InvalidDataException(Name + " failed SHA-256 verification. No installer was started.");
                    Publisher.Verify(file);
                    token.ThrowIfCancellationRequested();
                    if (App != null) return;
                    status("Continue in Windows Installer. Check the publisher first.");
                    var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), Arguments(file)) {
                        UseShellExecute = true, WorkingDirectory = Environment.SystemDirectory
                    };
                    using (Process app = Process.Start(info)) {
                        if (app == null) throw new InvalidOperationException("Could not start Windows Installer.");
                        app.WaitForExit();
                        if (app.ExitCode == 1602) throw new OperationCanceledException();
                        if (app.ExitCode == 3010) throw new InvalidOperationException("Installation finished. Restart Windows when you are ready.");
                        if (app.ExitCode != 0) throw new InvalidOperationException(Name + " installation exited with Windows code " + app.ExitCode + ".");
                    }
                }
            } finally {
                // Only our named temporary file and its now-empty directory. Never recurse through user files.
                try {
                    Package.CheckPath(package.Root, file);
                    if (File.Exists(file)) File.Delete(file);
                    if (Directory.Exists(folder)) Directory.Delete(folder, false);
                } catch (IOException) { /* Windows Installer may still own a handle. */ }
                  catch (UnauthorizedAccessException) { /* Leave the signed package in the private folder. */ }
            }
        }

        /** @brief Match the legal publisher of the installed, signed PE as well as the fixed program path. */
        internal void VerifyApp(string path) {
            Publisher.Verify(path);
            using (var signer = new X509Certificate2(X509Certificate.CreateFromSignedFile(path))) {
                string expected = this == Tailscale ? "Tailscale Inc." : "WireGuard LLC";
                if (signer.GetNameInfo(X509NameType.SimpleName, false) != expected)
                    throw new InvalidDataException("Unexpected " + Name + " publisher. Open the official app directly.");
            }
        }

        /** @brief Open the vendor UI for account sign-in or tunnel import, outside of Suncat. */
        internal void Open() {
            string path = App;
            if (path == null) throw new InvalidOperationException(Name + " was not found. Refresh and try again.");
            VerifyApp(path);
            var start = new ProcessStartInfo(path) {
                UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path)
            };
            using (Process app = Process.Start(start)) { }
        }
    }

    /** @brief Use the system trust provider with the Windows Authenticode policy. */
    internal static class Publisher {
        /** @brief WINTRUST_FILE_INFO passed by pointer for the selected file. */
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct FileInfo {
            internal uint Size; ///< Structure size on the installed platform.
            [MarshalAs(UnmanagedType.LPWStr)] internal string Path; ///< Absolute file path.
            internal IntPtr File, Subject; ///< Optional native handles.
        }

        /** @brief WINTRUST_DATA with no custom trust callback, certificate or password. */
        [StructLayout(LayoutKind.Sequential)]
        private struct Trust {
            internal uint Size; ///< Total structure length.
            internal IntPtr Policy, Client; ///< Default callbacks.
            internal uint Ui, Revocation, Kind; ///< No UI, check chain, use file.
            internal IntPtr Info; ///< FileInfo pointer.
            internal uint StateAction; ///< No provider state retained.
            internal IntPtr State, Url; ///< Unused.
            internal uint Flags, Context; ///< Native policy flags.
            internal IntPtr Signature; ///< Use the default Authenticode signature.
        }

        /** @brief WinVerifyTrust succeeds only on an exact zero result. */
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("wintrust.dll", ExactSpelling = true)]
        private static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref Trust trust);

        /** @brief Reject missing, revoked and untrusted signatures without a bypass. */
        internal static void Verify(string path) {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) throw new PlatformNotSupportedException();
            var policy = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            var file = new FileInfo { Size = (uint)Marshal.SizeOf(typeof(FileInfo)), Path = path };
            IntPtr ptr = Marshal.AllocHGlobal((int)file.Size);
            try {
                Marshal.StructureToPtr(file, ptr, false);
                try {
                    var trust = new Trust {
                        Size = (uint)Marshal.SizeOf(typeof(Trust)), Ui = 2, Revocation = 1, Kind = 1, Info = ptr, Flags = 0x80
                    };
                    if (WinVerifyTrust(new IntPtr(-1), ref policy, ref trust) != 0)
                        throw new InvalidDataException("Windows could not verify the publisher. Check your connection and update the official app.");
                } finally { Marshal.DestroyStructure(ptr, typeof(FileInfo)); }
            } finally { Marshal.FreeHGlobal(ptr); }
        }
    }
}
