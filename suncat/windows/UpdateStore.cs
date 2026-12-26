/**
 * @file UpdateStore.cs
 * @brief Store only verified launchers under this user's account. Leave the original executable untouched.
 */
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Suncat {
    /** @brief Use Windows Attachment Services for the same source and antivirus checks as a downloaded file. */
    internal static class WindowsDownload {
        /** @brief Documented IAttachmentExecute vtable through Save. No automatic Execute method. */
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("73DB1241-1E85-4581-8E4F-A81E1D0F8C57")]
        private interface IAttachment {
            void SetClientTitle([MarshalAs(UnmanagedType.LPWStr)] string value); ///< Optional UI title.
            void SetClientGuid(ref Guid value); ///< Caller identity.
            void SetLocalPath([MarshalAs(UnmanagedType.LPWStr)] string path); ///< Already downloaded file.
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name); ///< Optional display name.
            void SetSource([MarshalAs(UnmanagedType.LPWStr)] string source); ///< Remote origin.
            void SetReferrer([MarshalAs(UnmanagedType.LPWStr)] string url); ///< Optional referrer.
            void CheckPolicy(); ///< Check attachment policy.
            void Prompt(IntPtr parent, int prompt, out int result); ///< Optional OS prompt.
            void Save(); ///< Apply the OS attachment policy and mark the download.
        }

        /** @brief A policy failure or modified file must not produce a pending update. */
        internal static void Review(string path, string url) {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            Guid clsid = new Guid("4125DD96-E03A-4103-8F70-E0597D803B9C");
            var attachment = (IAttachment)Activator.CreateInstance(Type.GetTypeFromCLSID(clsid, true));
            try {
                attachment.SetLocalPath(path);
                attachment.SetSource(url);
                attachment.Save();
            } finally { Marshal.FinalReleaseComObject(attachment); }
        }
    }

    /** @brief A pending release is promoted only after a successful first window. */
    internal sealed class UpdateStore {
        private readonly Package paths; ///< All mutable files stay under LocalAppData.
        private readonly byte[] key; ///< Fixed verification key from the signed-in user's launcher.
        private Release trial; ///< This exact image is awaiting its first successful Show.
        internal string Notice { get; private set; } ///< Explain fallback or a deferred install.
        private const string Pending = "pending.txt", Active = "active.txt", Trying = "starting.txt"; ///< Atomic release records.

        /** @brief Load the compiled-in key, never a file from disk or the network. */
        internal UpdateStore(Package package) : this(package, Release.PublicKey()) { }

        /** @brief Dependency injection for isolated, ephemeral-key tests. */
        internal UpdateStore(Package package, byte[] verifier) { paths = package; key = (byte[])verifier.Clone(); }

        /** @brief Restrict paths to the per-account updates directory. */
        private string Location(string name) { return Package.SafePath(paths.Root, "updates/" + name); }

        /** @brief Updating can be made fully manual. No timer or scheduled task runs after exit. */
        internal bool CheckOnOpen {
            get { return !File.Exists(Location("manual")); }
            set {
                string file = Location("manual");
                if (value) { if (File.Exists(file)) File.Delete(file); }
                else {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    Package.Atomic(file, new byte[0]);
                }
            }
        }

        /** @brief Bound all local metadata just like remote input. */
        private Release Read(string name) {
            string file = Location(name);
            if (!File.Exists(file)) return null;
            using (var input = File.OpenRead(file)) {
                if (input.Length > Release.Limit) throw new InvalidDataException("The local update record is invalid.");
                using (var reader = new BinaryReader(input)) return Release.Verify(reader.ReadBytes((int)input.Length), key);
            }
        }

        /** @brief A broken pointer cannot authorize an executable or make Updates permanently unusable. */
        private Release StartupRecord(string name) {
            try { return Read(name); }
            catch (InvalidDataException) {
                File.Move(Location(name), Location(name + "." + Guid.NewGuid().ToString("N") + ".invalid"));
                Notice = "Suncat set aside a damaged update record. Choose Check now in Updates and repair.";
                return null;
            }
        }

        /** @brief Never accept an older feed entry in place of a newer staged or active release. */
        internal Version Highest(Version running) {
            var latest = running;
            foreach (string file in new string[] { Active, Pending, Trying }) {
                Release saved = Read(file);
                if (saved != null && saved.Number > latest) latest = saved.Number;
            }
            return latest;
        }

        /** @brief An original launcher may reacquire the exact signed release if its active image is damaged. */
        internal bool CanStage(Release candidate, Version running) {
            Version highest = Highest(running);
            if (candidate.Number > highest) return true;
            if (candidate.Number != highest || candidate.Number <= running || Waiting() != null || Read(Trying) != null) return false;
            Release active = Read(Active);
            if (active == null || active.Number != candidate.Number || active.Sha256 != candidate.Sha256) return false;
            string image = Location(active.Number + "/Suncat.exe");
            if (!File.Exists(image)) return true;
            try { using (var file = File.OpenRead(image)) active.Check(file); }
            catch (InvalidDataException) { return true; }
            return false;
        }

        /** @brief Safe UI status, even when a pending record could not be read. */
        internal Version Waiting() {
            var next = Read(Pending);
            return next == null ? null : next.Number;
        }

        /** @brief Stage only after the local user presses Update. No program is started by this method. */
        internal async Task Download(Release release, Action<int> report, CancellationToken cancel) {
            var candidate = Release.Verify(release.Record, key);
            if (!CanStage(candidate, Release.Running)) throw new InvalidOperationException("This update is no longer needed.");
            using (var file = new MemoryStream(candidate.Size)) {
                await Package.Fetch(candidate.Url, candidate.Size, file, report, cancel).ConfigureAwait(false);
                cancel.ThrowIfCancellationRequested();
                Stage(candidate, file, Release.Running, WindowsDownload.Review);
            }
        }

        /** @brief Preserve the old image even if the network fails, OS policy blocks a download or disk fills. */
        internal void Stage(Release release, MemoryStream data, Version running, Action<string, string> review) {
            var candidate = Release.Verify(release.Record, key);
            if (!CanStage(candidate, running)) throw new InvalidOperationException("An older update cannot replace this version.");
            candidate.Check(data);
            string image = Location(candidate.Number + "/Suncat.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(image));
            string staging = Location(candidate.Number + "/download-" + Guid.NewGuid().ToString("N") + ".exe");
            try {
                // A failed attachment review must never repair a previously active image in place.
                Package.Atomic(staging, data.ToArray());
                review(staging, candidate.Url);
                Package.CheckPath(paths.Root, staging);
                using (var check = File.OpenRead(staging)) candidate.Check(check);
                Package.CheckPath(paths.Root, image);
                if (File.Exists(image)) File.Delete(image);
                File.Move(staging, image);
                using (var check = File.OpenRead(image)) {
                    candidate.Check(check);
                    Package.Atomic(Location(Pending), candidate.Record);
                }
            } finally {
                if (File.Exists(staging)) File.Delete(staging);
            }
        }

        /** @brief Keep the image read-locked from the final hash through process creation. */
        private void Launch(Release release, bool first, Action<string> start) {
            string file = Location(release.Number + "/Suncat.exe");
            using (var input = File.OpenRead(file)) {
                release.Check(input);
                if (first) File.Move(Location(Pending), Location(Trying));
                start(file);
            }
        }

        /** @brief Attempt a new version once. After an interrupted startup, reopen the last working version. */
        internal bool Redirect(Version running, string executable, Func<bool> busy, Action<string> start) {
            var active = StartupRecord(Active);
            var attempt = StartupRecord(Trying);
            if (attempt != null) {
                string image = Location(attempt.Number + "/Suncat.exe");
                if (attempt.Number == running && String.Equals(executable, image, StringComparison.OrdinalIgnoreCase)) {
                    using (var file = File.OpenRead(image)) attempt.Check(file);
                    trial = attempt;
                    return false;
                }
                File.Delete(Location(Trying));
                if (active == null || attempt.Number != active.Number)
                    Notice = "The last update did not finish opening. Suncat returned to a working version.";
            }
            var pending = StartupRecord(Pending);
            if (pending != null && pending.Number > running && (active == null || pending.Number > active.Number ||
                (active.Number == pending.Number && active.Sha256 == pending.Sha256))) {
                if (busy()) Notice = "Update ready. Stop the host when you’re done playing, then reopen Suncat.";
                else {
                    try {
                        Launch(pending, true, start);
                        return true;
                    } catch (Exception) {
                        // A corrupt or OS-blocked download is never retried without another explicit Update.
                        File.Delete(Location(Trying));
                        File.Delete(Location(Pending));
                        Notice = "The new launcher couldn’t start. Your previous version is still available.";
                    }
                }
            } else if (pending != null) File.Delete(Location(Pending));
            if (active != null && active.Number > running) {
                try {
                    Launch(active, false, start);
                    return true;
                } catch (Exception) {
                    Notice = "The installed update couldn’t open. Running your original launcher.";
                }
            }
            return false;
        }

        /** @brief The first successful window is the commit point. A crash before this keeps Active intact. */
        internal void Acknowledge() {
            if (trial == null) return;
            Package.Atomic(Location(Active), trial.Record);
            File.Delete(Location(Trying));
            Notice = "Updated to Suncat " + trial.Number + ". Your host settings are unchanged.";
            trial = null;
        }

        /** @brief Avoid a host upgrade even if Windows is still starting the server or renewing a display. */
        internal static bool HostBusy() {
            try { HostConfig.CheckPorts(); return false; }
            catch (Exception) { return true; }
        }

        /** @brief Launch a verified, fixed executable with normal Windows security checks and no arguments. */
        internal static void Start(string file) {
            using (var process = Process.Start(new ProcessStartInfo(file) {
                WorkingDirectory = Path.GetDirectoryName(file), UseShellExecute = true, Verb = "open"
            })) {
                if (process == null) throw new IOException("Windows could not open the verified update.");
            }
        }
    }
}
