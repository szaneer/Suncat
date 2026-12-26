/**
 * @file Upgrade.cs
 * @brief Verify a pinned 0.2.x updater and a new signed release as a pair, in a private fixture.
 * Calls the pinned old updater's library code in memory. Never launches either application.
 */
using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace Suncat {
    /** @brief Exercise real forward compatibility without installing or modifying a user profile. */
    internal static partial class Checks {
        private const string OriginalDigest = "d311199242024f9bb96e3e9853a23a666a5c05c3074aab0d9e851f922cd46c7f"; ///< 0.2.0
        private const string SignalDigest = "8bbcd5d9f1271baf1fdb9fc6038087396f1b3ebbaa6878b644df651bb3cb90b4"; ///< 0.2.1
        private const BindingFlags Internal = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        /**
         * @brief Exercise an actual older update window on a private Xvfb display before or after staging.
         * @param store Updater instance backed by a disposable fixture profile.
         * @param verified Older launcher's own verified record.
         * @param previous Release identifier of the running window.
         * @param version Expected target release.
         * @param staged True if the signed image is already saved for the next launch.
         */
        private static void UpgradeWindow(object store, object verified, Version previous, Version version, bool staged) {
            Type type = store.GetType().Assembly.GetType("Suncat.UpdateWindow", true);
            var signature = new[] { store.GetType(), verified.GetType(), typeof(string), typeof(bool), typeof(bool) };
            using (var window = (Form)type.GetConstructor(Internal, null, signature, null)
                    .Invoke(new object[] { store, null, null, true, true })) {
                window.Show();
                Application.DoEvents();
                Func<string, Control> field = name => (Control)type.GetField(name, Internal).GetValue(window);
                Require(!field("download").Enabled, "no download before verification or after staging");
                type.GetMethod("CheckedOnOpen", Internal).Invoke(window, new object[] { verified, null });
                Application.DoEvents();
                Require(field("check").Enabled && !field("repair").Enabled, "live host can check but cannot repair");
                Require(field("version").Text.Contains(previous.ToString()), "window shows existing version");
                Require(field("summary").Text == "Suncat " + version + (staged ? " is ready" : " is available"),
                    "offer matches the release state");
                Require(field("download").Enabled == !staged, "download requires an available update");
                if (!staged) Require(field("download").Text == "Update to " + version, "verified version on button");
                else Require(field("detail").Text.Contains("Stop the host"), "explain how to apply the update");
                using (var shot = new Bitmap(window.ClientSize.Width, window.ClientSize.Height)) {
                    using (var graphics = Graphics.FromImage(shot))
                        graphics.CopyFromScreen(window.PointToScreen(Point.Empty), Point.Empty, window.ClientSize);
                    shot.Save("update-" + previous + (staged ? "-ready.png" : "-offer.png"), System.Drawing.Imaging.ImageFormat.Png);
                }
            }
        }

        /** @brief Load only the pinned bootstrapper. Verify incoming bytes with both release keys. */
        private static void UpgradeFromOriginal(string original, string record, string executable, bool preview) {
            if (Environment.OSVersion.Platform != PlatformID.Unix)
                throw new PlatformNotSupportedException("Run in the isolated Mono test container.");
            if (preview) {
                if (!File.Exists("/.dockerenv") || Directory.GetDirectories("/sys/class/net").Length != 1 ||
                    !Directory.Exists("/sys/class/net/lo") || String.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
                    throw new PlatformNotSupportedException("Use a network-isolated test container with a dedicated Xvfb.");
                Application.EnableVisualStyles();
            }
            SignedDelivery(record, executable);
            var candidate = Release.Verify(File.ReadAllBytes(record), Release.PublicKey());
            byte[] oldBytes = File.ReadAllBytes(original);
            string digest;
            using (var files = new MemoryStream(oldBytes)) digest = Package.Digest(files);
            Require(digest == OriginalDigest || digest == SignalDigest, "exact 0.2.0 or 0.2.1 bootstrapper");
            var previous = digest == OriginalDigest ? new Version(0, 2, 0) : new Version(0, 2, 1);
            Require(candidate.Number > previous, "forward upgrade");
            Assembly old = Assembly.Load(oldBytes);
            Type release = old.GetType("Suncat.Release", true), update = old.GetType("Suncat.UpdateStore", true);
            Type package = old.GetType("Suncat.Package", true);
            var key = (byte[])release.GetMethod("PublicKey", Internal).Invoke(null, null);
            object verified = release.GetMethod("Verify", Internal).Invoke(null, new object[] { candidate.Record, key });
            string root = Path.Combine(Path.GetTempPath(), "Suncat-upgrade-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try {
                object folder = package.GetConstructor(Internal, null, new Type[] { typeof(string) }, null)
                    .Invoke(new object[] { root });
                object bootstrap = update.GetConstructor(Internal, null, new Type[] { package }, null)
                    .Invoke(new object[] { folder });
                if (preview) UpgradeWindow(bootstrap, verified, previous, candidate.Number, false);
                int reviews = 0;
                Action<string, string> review = (image, url) => {
                    Require(url == candidate.Url && File.Exists(image), "staged path and URL");
                    using (var stream = File.OpenRead(image)) candidate.Check(stream);
                    reviews++;
                };
                using (var data = new MemoryStream(File.ReadAllBytes(executable)))
                    update.GetMethod("Stage", Internal).Invoke(bootstrap, new object[] { verified, data, previous, review });
                Require(reviews == 1, "one review");
                if (preview) UpgradeWindow(bootstrap, verified, previous, candidate.Number, true);
                string requested = null;
                Action<string> open = image => requested = image;
                Func<bool, bool> redirect = busy => (bool)update.GetMethod("Redirect", Internal).Invoke(bootstrap,
                    new object[] { previous, original, (Func<bool>)(() => busy), open });
                Require(!redirect(true) && requested == null, "defer while streaming");
                Require(redirect(false) && requested != null, "one idle handoff");
                var current = new UpdateStore(new Package(root));
                Require(!current.Redirect(Release.Running, requested, () => false, open), "no recursive redirect");
                current.Acknowledge();
                string installed = requested;
                requested = null;
                Require(redirect(false) && requested == installed, "next launch selects acknowledged update");
                File.WriteAllText(installed, "fixture corruption");
                requested = null;
                Require(!redirect(false) && requested == null, "reopen original on damage");
                Console.WriteLine(previous + " verified and staged " + candidate.Number +
                    ". Busy deferral, handoff, first-window acknowledgement and corruption recovery passed.");
            } finally { Directory.Delete(root, true); }
        }
    }
}
