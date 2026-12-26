/**
 * @file Package.cs
 * @brief Stage a pinned upstream host and a local, embedded UI under the signed-in user.
 * No system service, driver download or installation of additional runtimes is required.
 */
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Suncat {
    /** @brief All mutable state belongs to a single per-user installation. */
    internal sealed class Package {
        internal const string Version = "2026.914.233613"; ///< Official stable Sunshine version.
        internal const string Archive = "Sunshine-Windows-AMD64-lite.zip"; ///< x64 portable release asset.
        internal const string Source = "https://github.com/SunshineStream/Sunshine/releases/download/v" + Version + "/" + Archive; ///< Upstream URL.
        internal const string ArchiveDigest = "233008e46f4c0e501a586cbfd6c4fd4a4c0d414a0b5fc7f13c070eb92ec3824b"; ///< Published asset digest.
        internal const string BinaryDigest = "a8ddf74e93297529ca5aa9c59234a7043b94587e8d11ea24c521fa69d6f59fd3"; ///< Executable from this asset.
        internal const string LibraryDigest = "11cd91171765cd65f1c3362e3df67e5f5a618a6b88c8cdec899b802eaf1c7b0d"; ///< Official zlib binary.
        internal const long ArchiveBytes = 38060196; ///< Also cap downloads without Content-Length.
        internal static readonly Encoding Utf8 = new UTF8Encoding(false); ///< BOM-free native config files.
        internal readonly string Root; ///< Per-user private directory.
        internal readonly string Home; ///< Directory containing the stock host binary.
        internal readonly string Config; ///< Local credentials, logs, paired devices and settings.
        internal readonly string Exe; ///< Full executable path.
        internal readonly string Web; ///< Absolute path to the stock web content.
        internal readonly string DesktopConfig; ///< Physical monitor profile.
        internal readonly string HeadlessConfig; ///< Virtual monitor profile.
        internal readonly string State; ///< Sunshine manages the contents of this file.
        internal readonly string Log; ///< Used for host readiness and display discovery.
        internal readonly string Certificate; ///< Only Sunshine's public certificate is read by Suncat.

        /** @brief Always use the same per-account location, including after launcher updates. */
        internal static Package Current() {
            return new Package(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Suncat"));
        }

        /** @brief Resolve a fixed, versioned host home without depending on the current directory. */
        internal Package(string root) {
            Root = Path.GetFullPath(root);
            Home = Path.Combine(Root, "host-" + Version, "Sunshine");
            Exe = Path.Combine(Home, "sunshine.exe");
            Config = Path.Combine(Home, "config");
            Web = Path.Combine(Home, "assets", "web");
            DesktopConfig = Path.Combine(Config, "sunshine.conf");
            HeadlessConfig = Path.Combine(Config, "headless.conf");
            State = Path.Combine(Config, "sunshine_state.json");
            Log = Path.Combine(Config, "sunshine.log");
            Certificate = Path.Combine(Config, "credentials", "cacert.pem");
        }

        /** @brief Compute the standard SHA-256 digest, with the stream returned to the beginning. */
        internal static string Digest(Stream input) {
            input.Position = 0;
            using (SHA256 sha = SHA256.Create()) {
                string result = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
                input.Position = 0;
                return result;
            }
        }

        /** @brief Never execute a locally substituted host. */
        internal void VerifyBinary() {
            string library = Path.Combine(Home, "zlib1.dll");
            CheckPath(Root, Exe);
            CheckPath(Root, library);
            using (var dll = File.OpenRead(library))
                if (Digest(dll) != LibraryDigest) throw new InvalidDataException("Sunshine's zlib library changed. Repair the installation.");
            using (FileStream file = File.OpenRead(Exe)) {
                if (Digest(file) != BinaryDigest)
                    throw new InvalidDataException("Sunshine has changed. Preserve the config folder and repair the installation before launching.");
            }
        }

        /** @brief Check directory components inside our private root. Never extract through a link. */
        internal static void CheckPath(string root, string path) {
            // .NET Framework implements TrimEnd(char[]) but not Mono's TrimEnd(char).
            string baseDir = Path.GetFullPath(root).TrimEnd(new char[] { Path.DirectorySeparatorChar });
            string cursor = Path.GetFullPath(path);
            if (!cursor.StartsWith(baseDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                && !cursor.Equals(baseDir, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid path outside the application directory.");
            while (!String.IsNullOrEmpty(cursor)) {
                if ((File.Exists(cursor) || Directory.Exists(cursor)) &&
                    (File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("A linked path was found in the installation directory.");
                if (cursor.Equals(baseDir, StringComparison.OrdinalIgnoreCase)) return;
                cursor = Path.GetDirectoryName(cursor);
            }
            throw new InvalidDataException("Invalid parent directory.");
        }

        /** @brief Resolve a validated path from an archive entry, accepting only relative components. */
        internal static string SafePath(string root, string name) {
            string[] parts = name.Replace('\\', '/').Split(new char[] { '/' });
            if (name.Length == 0 || Path.IsPathRooted(name) || name.Contains(":"))
                throw new InvalidDataException("Invalid package filename.");
            string path = Path.GetFullPath(root);
            foreach (string part in parts) {
                if (part.Length == 0 || part.EndsWith(" ", StringComparison.Ordinal) ||
                    part.EndsWith(".", StringComparison.Ordinal) ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new InvalidDataException("Invalid component in package filename.");
                path = Path.Combine(path, part);
            }
            CheckPath(root, path);
            return path;
        }

        /** @brief Write fully before replacing only a known application-owned file. */
        internal static void Atomic(string path, byte[] bytes) {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    output.Write(bytes, 0, bytes.Length);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            } finally {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        /** @brief Extract only a verified archive into an empty, random staging folder. */
        internal void InstallArchive(Stream stream, bool repair = false) {
            if (stream.Length != ArchiveBytes || Digest(stream) != ArchiveDigest)
                throw new InvalidDataException("Sunshine failed verification. Remove any local ZIP and try again.");
            Directory.CreateDirectory(Root);
            CheckPath(Root, Root);
            string stage = Path.Combine(Root, ".install-" + Guid.NewGuid().ToString("N"));
            string target = Path.GetDirectoryName(Home);
            Directory.CreateDirectory(stage);
            try {
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, true)) {
                    foreach (ZipArchiveEntry item in zip.Entries) {
                        if (item.Name == "") continue;
                        if (!item.FullName.StartsWith("Sunshine/", StringComparison.Ordinal))
                            throw new InvalidDataException("Unexpected upstream file.");
                        // Do not install service scripts, helper executables or the old web bundles.
                        if (item.FullName.StartsWith("Sunshine/scripts/", StringComparison.Ordinal)
                            || item.FullName.StartsWith("Sunshine/tools/", StringComparison.Ordinal)) continue;
                        if (item.FullName.StartsWith("Sunshine/assets/web/", StringComparison.Ordinal)
                            && !item.FullName.StartsWith("Sunshine/assets/web/assets/locale/", StringComparison.Ordinal)
                            && !item.FullName.StartsWith("Sunshine/assets/web/images/", StringComparison.Ordinal)) continue;
                        string dest = SafePath(stage, item.FullName);
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        using (Stream data = item.Open())
                        using (var file = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            data.CopyTo(file);
                    }
                }
                using (var exe = File.OpenRead(Path.Combine(stage, "Sunshine", "sunshine.exe")))
                    if (Digest(exe) != BinaryDigest) throw new InvalidDataException("Unexpected Sunshine executable.");
                if (Directory.Exists(target) && repair) {
                    RestoreFiles(stage, target);
                    return;
                }
                if (Directory.Exists(target))
                    throw new InvalidDataException("An existing installation is missing its executable. Back up config and move the old host folder before retrying.");
                Directory.Move(stage, target);
            } finally {
                // This is the newly created scratch directory, never a user's host or config folder.
                if (Directory.Exists(stage)) Directory.Delete(stage, true);
            }
        }

        /** @brief Repair only the files distributed in the pinned archive. Never move or delete config. */
        private void RestoreFiles(string stage, string target) {
            string[] files = Directory.GetFiles(stage, "*", SearchOption.AllDirectories);
            foreach (string file in files) {
                string dest = SafePath(target, file.Substring(stage.Length + 1));
                CheckPath(Root, dest);
                if (dest.StartsWith(Config + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || Directory.Exists(dest))
                    throw new InvalidDataException("The host files conflict with an existing folder. No settings were changed.");
            }
            foreach (string file in files) {
                string dest = SafePath(target, file.Substring(stage.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                Atomic(dest, File.ReadAllBytes(file));
            }
        }

        /** @brief Install the offline console in place. Only an authenticated page can expose a LAN hint. */
        internal void InstallWeb(string address, bool onboarding, bool hintsOnly = false, bool localOnly = false) {
            var access = Access.Read(this);
            var adapters = VpnStatus.Adapters();
            string hints = localOnly ? "" : access.Meta(adapters) + access.PairingHints(adapters);
            if (!localOnly && Environment.OSVersion.Platform == PlatformID.Win32NT &&
                System.Windows.Forms.SystemInformation.TerminalServerSession)
                hints += "<meta name=\"suncat-remote-desktop\" content=\"1\">";
            string local = !localOnly && HostConfig.ValidateLan(address) ? address : "";
            using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("suncat.zip"))
            using (var zip = new ZipArchive(input, ZipArchiveMode.Read)) {
                // Publish each HTML entry point only after all its versioned assets are in place.
                foreach (ZipArchiveEntry item in zip.Entries.OrderBy(i => i.FullName.EndsWith(".html", StringComparison.Ordinal))) {
                    if (item.Name == "") continue;
                    if (hintsOnly && item.FullName != "index.html" && item.FullName != "pin.html" && item.FullName != "clients.html") continue;
                    bool notice = item.FullName.StartsWith("notices/", StringComparison.Ordinal);
                    string path = SafePath(notice ? Root : Web, item.FullName);
                    CheckPath(Root, path);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using (var buffer = new MemoryStream()) {
                        using (Stream data = item.Open()) data.CopyTo(buffer);
                        byte[] bytes = buffer.ToArray();
                        if (item.FullName.EndsWith(".html", StringComparison.Ordinal)) {
                            string text = Utf8.GetString(bytes).Replace("</head>", "<meta name=\"suncat-managed\" content=\"1\"></head>");
                            if (localOnly) text = text.Replace("</head>", "<meta name=\"suncat-local-only\" content=\"1\"></head>");
                            if (item.FullName != "welcome.html") {
                                if (text.Contains("name=\"suncat-address\""))
                                    text = text.Replace("</head>", hints + "</head>");
                                text = text.Replace("name=\"suncat-address\" content=\"\"",
                                    "name=\"suncat-address\" content=\"" + local + "\"");
                            } else if (onboarding) {
                                text = text.Replace("</head>", "<meta name=\"suncat-setup\" content=\"local\"></head>");
                            }
                            bytes = Utf8.GetBytes(text);
                        }
                        Atomic(path, bytes);
                    }
                }
            }
        }

        /** @brief Accept only the reviewed vendor endpoints and GitHub's signed release CDN. */
        internal static bool AllowedDownload(string source, Uri target) {
            if (target == null || !target.IsAbsoluteUri || target.Scheme != Uri.UriSchemeHttps ||
                !target.IsDefaultPort || target.UserInfo.Length != 0) return false;
            if (source == Source)
                return target.AbsoluteUri == Source || target.IdnHost == "release-assets.githubusercontent.com";
            if (Release.Allowed(source)) return target.AbsoluteUri == source;
            return (source == VpnInstaller.Tailscale.Source || source == VpnInstaller.WireGuard.Source) &&
                target.AbsoluteUri == source;
        }

        /** @brief Stream a fixed, product-owned HTTPS download with an exact length and cancellation deadline. */
        internal static async Task Fetch(string url, long length, Stream data, Action<int> report, CancellationToken cancel) {
            bool manifest = url == Release.Latest;
            if (manifest && length != Release.Limit) throw new ArgumentException("Invalid manifest size.");
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            using (var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })) {
                deadline.CancelAfter(manifest ? TimeSpan.FromSeconds(15) : TimeSpan.FromMinutes(10));
                var current = new Uri(url);
                for (int redirects = 0; redirects <= 5; redirects++) {
                    if (!AllowedDownload(url, current))
                        throw new InvalidDataException("The download moved to an unrecognized address. Check for a Suncat update.");
                    http.DefaultRequestHeaders.UserAgent.Clear();
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("Suncat/" + Program.Release);
                    using (var result = await http.GetAsync(current, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false)) {
                        if ((int)result.StatusCode >= 300 && (int)result.StatusCode < 400 && result.Headers.Location != null) {
                            current = new Uri(current, result.Headers.Location);
                            continue;
                        }
                        result.EnsureSuccessStatusCode();
                        if (manifest ? result.Content.Headers.ContentLength > length : (result.Content.Headers.ContentLength ?? length) != length)
                            throw new InvalidDataException("The download size differs from the verified release.");
                        byte[] buffer = new byte[65536];
                        int last = -1;
                        using (Stream remote = await result.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using (deadline.Token.Register(remote.Dispose)) {
                            int count;
                            while ((count = await remote.ReadAsync(buffer, 0, buffer.Length, deadline.Token).ConfigureAwait(false)) > 0) {
                                deadline.Token.ThrowIfCancellationRequested();
                                if (data.Length + count > length)
                                    throw new InvalidDataException("The download exceeds the verified size.");
                                data.Write(buffer, 0, count);
                                int percent = (int)(100 * data.Length / length);
                                if (percent != last) report(last = percent);
                            }
                        }
                        if ((!manifest && data.Length != length) || data.Length == 0) throw new InvalidDataException("The download is incomplete.");
                        return;
                    }
                }
                throw new InvalidDataException("Too many download redirects.");
            }
        }

        /** @brief Download the upstream host into a bounded buffer. Check the digest before extraction. */
        internal static async Task<MemoryStream> Download(Action<int> report, CancellationToken cancel) {
            var data = new MemoryStream((int)ArchiveBytes);
            try {
                await Fetch(Source, ArchiveBytes, data, report, cancel).ConfigureAwait(false);
                data.Position = 0;
                return data;
            } catch (OperationCanceledException) {
                data.Dispose();
                if (cancel.IsCancellationRequested) throw;
                throw new TimeoutException("Download timed out. Check your connection or use the verified ZIP beside Suncat.exe.");
            } catch {
                data.Dispose();
                cancel.ThrowIfCancellationRequested();
                throw;
            }
        }

        /** @brief Preserve existing configs and prefer a matching ZIP next to the launcher when offline. */
        internal void Prepare(string adjacent, string address, Action<string> status, CancellationToken cancel,
                              bool repair = false, bool localOnly = false) {
            Directory.CreateDirectory(Root);
            CheckPath(Root, Exe);
            if (repair) HostConfig.CheckPorts();
            if (!File.Exists(Exe) || repair) {
                string local = Path.Combine(adjacent, Archive);
                bool offline = File.Exists(local);
                status(offline ? "Checking local Sunshine package…" : "Connecting to the Sunshine release…");
                using (Stream zip = offline ? (Stream)File.OpenRead(local) :
                       Download(n => status("Downloading Sunshine   " + n + "%"), cancel).GetAwaiter().GetResult()) {
                    cancel.ThrowIfCancellationRequested();
                    status("Verifying and extracting Sunshine…");
                    if (repair) HostConfig.CheckPorts();
                    InstallArchive(zip, repair);
                }
            }
            VerifyBinary();
            CheckPath(Root, DesktopConfig);
            CheckPath(Root, HeadlessConfig);
            CheckPath(Root, State);
            CheckPath(Root, Log);
            CheckPath(Root, Certificate);
            CheckPath(Root, Path.Combine(Config, "credentials", "cakey.pem"));
            Directory.CreateDirectory(Config);
            if (!File.Exists(DesktopConfig)) Atomic(DesktopConfig, Utf8.GetBytes(HostConfig.Defaults()));
            InstallWeb(address, !HostConfig.HasAccount(State), false, localOnly);
        }
    }
}
