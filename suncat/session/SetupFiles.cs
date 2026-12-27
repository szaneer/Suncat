/**
 * @file SetupFiles.cs
 * @brief Fixed, user-initiated Windows downloads for the optional display and gamepad tools.
 */
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Suncat {
    /** @brief Each source, size and digest is pinned. No caller-supplied path, arguments or installer URL. */
    internal sealed class SetupFile {
        internal static readonly SetupFile Controller = new SetupFile("ViGEmBus 1.22.0", "ViGEmBus_1.22.0_x64_x86_arm64.exe",
            "https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/", 6278576,
            "89220a7865076b342892f98865f3499fb7c4cfd673159e89d352c360fd014c6a", "Nefarius Software Solutions e.U.");
        internal static readonly SetupFile Display = new SetupFile("Virtual Driver Control 2.0.1", "VirtualDriverControl-2.0.1-x64.exe",
            "https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/download/26.12.3/", 111205792,
            "875b905fdc1b4b589f99bf96cdfa31cb3b813e7755738645326cee80e275f1cc", "SignPath Foundation");
        internal readonly string Name, FileName, Source, Digest, Company; ///< Immutable metadata and UI labels.
        internal readonly long Bytes; ///< Maximum and exact size for the signed package.

        /** @brief Bind the reviewed release coordinates. */
        private SetupFile(string name, string file, string root, long bytes, string sha, string company) {
            Name = name; FileName = file; Source = root + file; Bytes = bytes; Digest = sha; Company = company;
        }

        /** @brief Permit only the fixed GitHub release and a single TLS hop to GitHub's asset CDN. */
        internal bool Allowed(Uri destination, int hop) {
            if (destination == null || !destination.IsAbsoluteUri || destination.Scheme != Uri.UriSchemeHttps ||
                !destination.IsDefaultPort || destination.UserInfo.Length != 0 || destination.Fragment.Length != 0) return false;
            if (hop == 0) return destination.AbsoluteUri == Source;
            return hop == 1 && destination.IdnHost == "release-assets.githubusercontent.com" &&
                destination.AbsolutePath.StartsWith("/github-production-release-asset/", StringComparison.Ordinal);
        }

        /** @brief Reject a missing, truncated, extended or substituted executable. */
        internal bool Matches(Stream file) {
            return file != null && file.Length == Bytes && Package.Digest(file) == Digest;
        }

        /** @brief Bound both buffered and chunked downloads. Never execute downloaded content on this thread. */
        internal async Task Fetch(HttpClient client, Stream output, Action<int> progress, CancellationToken token) {
            Uri url = new Uri(Source);
            for (int hop = 0; hop <= 1; ++hop) {
                if (!Allowed(url, hop)) break;
                using (var result = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false)) {
                    if ((result.StatusCode == HttpStatusCode.Found || result.StatusCode == HttpStatusCode.SeeOther) &&
                        result.Headers.Location != null) {
                        url = result.Headers.Location;
                        continue;
                    }
                    if (result.StatusCode != HttpStatusCode.OK || (result.Content.Headers.ContentLength ?? Bytes) != Bytes)
                        throw new InvalidDataException("The vendor package is unavailable or its size changed.");
                    using (var input = await result.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (token.Register(input.Dispose)) {
                        int count, last = -1;
                        var buffer = new byte[65536];
                        while ((count = await input.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false)) != 0) {
                            if (output.Length + count > Bytes) throw new InvalidDataException("Oversized package.");
                            output.Write(buffer, 0, count);
                            int percent = (int)(100 * output.Length / Bytes);
                            if (percent != last) progress(last = percent);
                        }
                    }
                    if (output.Length != Bytes) throw new InvalidDataException("The download ended early.");
                    return;
                }
            }
            throw new InvalidDataException("The vendor download moved unexpectedly. No installer was opened.");
        }

        /** @brief Apply Windows attachment policy and verify a read-locked file before opening its normal UI. */
        internal async Task Open(Package paths, Action<int> progress, CancellationToken token) {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT || !Environment.Is64BitProcess)
                throw new PlatformNotSupportedException("Windows 11 x64 is required.");
            Directory.CreateDirectory(paths.Root);
            Package.CheckPath(paths.Root, paths.Root);
            string name = "session-setup-" + Guid.NewGuid().ToString("N");
            string folder = Package.SafePath(paths.Root, name);
            string file = Package.SafePath(paths.Root, name + "/" + FileName);
            Directory.CreateDirectory(folder);
            Package.CheckPath(paths.Root, folder);
            bool launched = false;
            try {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (var linked = CancellationTokenSource.CreateLinkedTokenSource(token))
                using (var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }))
                using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("Suncat-Session/1.0");
                    linked.CancelAfter(TimeSpan.FromMinutes(8));
                    await Fetch(client, output, progress, linked.Token);
                }
                token.ThrowIfCancellationRequested();
                Package.CheckPath(paths.Root, file);
                using (var input = File.OpenRead(file)) {
                    if (!Matches(input)) throw new InvalidDataException("The vendor package did not match this build.");
                }
                WindowsDownload.Review(file, Source);
                Package.CheckPath(paths.Root, file);
                using (var input = File.OpenRead(file)) {
                    if (!Matches(input)) throw new InvalidDataException("The file changed after Windows reviewed it.");
                    await Task.Run(() => Publisher.Verify(file), token);
                    token.ThrowIfCancellationRequested();
                    Package.CheckPath(paths.Root, file);
                    HostConfig.CheckPorts();
                    if (!SessionState.Launcher() || (this == Controller ? DeviceNode.Present(true) :
                        (DeviceNode.Present(false) || DisplayLease.Find() != null)))
                        throw new InvalidDataException("The launcher or installed drivers changed. Refresh before continuing.");
                    using (var app = Process.Start(new ProcessStartInfo(file) {
                        WorkingDirectory = folder, UseShellExecute = true
                    })) {
                        if (app == null) throw new InvalidOperationException("Windows could not start the vendor installer.");
                        launched = true;
                    }
                }
            } finally {
                // Never delete files while a setup program, portable application or its child may still need them.
                if (!launched) {
                    try {
                        Package.CheckPath(paths.Root, file);
                        File.Delete(file);
                        Directory.Delete(folder);
                    } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }
        }
    }
}
