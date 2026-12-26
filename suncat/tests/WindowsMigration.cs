/**
 * @file WindowsMigration.cs
 * @brief Run pinned Windows launchers' package routines in a disposable, offline Mono container.
 * No application entry point runs. No existing host profile is opened.
 */
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;

namespace Suncat.Tests {
    /** @brief Check first upgrade, old launcher fallback, direct install and repeat startup using release bytes. */
    internal static class WindowsMigration {
        private const BindingFlags Internal = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic;
        private const string Archive = "Sunshine-Windows-AMD64-lite.zip"; ///< Original unmodified host archive.
        private const string BaseHash = "1e3666b7cd95395949c2a93e68e4229e97d3df8b27f0a3c2cae3499ae85c1864"; ///< 0.1.2
        private const string FirstHash = "d311199242024f9bb96e3e9853a23a666a5c05c3074aab0d9e851f922cd46c7f"; ///< 0.2.0
        private const string NextHash = "8bbcd5d9f1271baf1fdb9fc6038087396f1b3ebbaa6878b644df651bb3cb90b4"; ///< 0.2.1
        private const string LoginHash = "0f9d0153918f297fb20c7f4fbe61a5af13c9ab74d550d5b52630d9f54553f27a"; ///< 0.2.2

        /** @brief Fail immediately on a mismatch. Never log file contents. */
        private static void Check(bool valid, string message) {
            if (!valid) throw new InvalidDataException(message);
        }

        /** @brief Load exactly the reviewed release from the bytes just hashed, never by path. */
        private static Assembly Load(string file, string expected) {
            byte[] image = File.ReadAllBytes(file);
            using (var hash = SHA256.Create()) {
                string digest = BitConverter.ToString(hash.ComputeHash(image)).Replace("-", "").ToLowerInvariant();
                Check(digest == expected, "A launcher did not match the pinned release.");
            }
            return Assembly.Load(image);
        }

        /** @brief Run the exact installed version's Setup/Prepare logic with a private path and a local ZIP. */
        private static void Prepare(Assembly version, string root, string archive, bool firstRun) {
            Type type = version.GetType("Suncat.Package", true);
            object package = type.GetConstructor(Internal, null, new[] { typeof(string) }, null).Invoke(new object[] { root });
            MethodInfo prepare = type.GetMethod("Prepare", Internal);
            Action<string> status = s => Check(firstRun && !s.Contains("Connecting") && !s.Contains("Downloading"),
                "A subsequent launch tried to replace Sunshine.");
            var args = new List<object> { archive, "192.168.1.30", status, CancellationToken.None };
            foreach (var parameter in prepare.GetParameters().Skip(4)) {
                Check(parameter.HasDefaultValue && parameter.ParameterType == typeof(bool), "Unexpected Prepare signature.");
                args.Add(parameter.DefaultValue);
            }
            prepare.Invoke(package, args.ToArray());
            string web = (string)type.GetField("Web", Internal).GetValue(package);
            bool onboarding = File.ReadAllText(Path.Combine(web, "welcome.html")).Contains("name=\"suncat-setup\"");
            Check(firstRun == onboarding, "An established account was sent back to setup.");
            Type policy = version.GetType("Suncat.HostConfig", true);
            if (firstRun) return;
            foreach (var name in new[] { "DesktopConfig", "HeadlessConfig" })
                policy.GetMethod("CheckProfile", Internal).Invoke(null, new[] { type.GetField(name, Internal).GetValue(package) });
            Type access = version.GetType("Suncat.Access", true);
            object network = access.GetMethod("Read", Internal).Invoke(null, new[] { package });
            Check((bool)access.GetField("Ethernet", Internal).GetValue(network), "Lost private Ethernet selection.");
            Check((string)access.GetField("Deck", Internal).GetValue(network) == "100.70.0.11", "Lost selected peer.");
            if (access.GetField("Second", Internal) != null)
                Check((string)access.GetField("Second", Internal).GetValue(network) == "100.70.0.12", "Lost second peer.");
        }

        /** @brief Synthetic host files include disabled access, custom apps, settings and a private identity placeholder. */
        private static void Populate(string root, Assembly original) {
            string home = Path.Combine(root, "host-2026.914.233613", "Sunshine");
            string config = Path.Combine(home, "config");
            string credentials = Path.Combine(config, "credentials");
            Directory.CreateDirectory(credentials);
            var policy = original.GetType("Suncat.HostConfig", true);
            string headless = (string)policy.GetMethod("Headless", Internal)
                .Invoke(null, new object[] { "{9525ff77-00cc-48fe-8a00-2ee19770c6db}" });
            File.WriteAllText(Path.Combine(config, "headless.conf"), headless + "max_bitrate = 32000\r\n");
            File.AppendAllText(Path.Combine(config, "sunshine.conf"), "max_bitrate = 24000\r\n# local preference\r\n");
            File.WriteAllText(Path.Combine(root, "network.txt"), "LAN\r\n100.70.0.11\r\n\r\n\r\n\r\n100.70.0.12");
            File.WriteAllText(Path.Combine(config, "sunshine_state.json"),
                "{\"username\":\"fixture\",\"password\":\"sample\",\"salt\":\"sample\",\"root\":{\"uniqueid\":\"test-only\"," +
                "\"named_devices\":[{\"name\":\"Laptop\",\"cert\":\"sample-1\"},{\"name\":\"Handheld\",\"cert\":\"sample-2\"}," +
                "{\"name\":\"Lab\",\"cert\":\"sample-3\",\"enabled\":false}]}}");
            File.WriteAllText(Path.Combine(config, "apps.json"), "{\"apps\":[{\"name\":\"Custom desktop\"}]}");
            File.WriteAllText(Path.Combine(credentials, "cacert.pem"), "test certificate placeholder");
            File.WriteAllText(Path.Combine(credentials, "cakey.pem"), "test key placeholder");
            File.WriteAllText(Path.Combine(config, "sunshine.log"), "previous session");
        }

        /** @brief Compare complete config entries, network selections, the host binary and the stock app catalog. */
        private static Dictionary<string, string> Snapshot(string root) {
            string home = Path.Combine(root, "host-2026.914.233613", "Sunshine");
            var paths = Directory.GetFiles(Path.Combine(home, "config"), "*", SearchOption.AllDirectories)
                .Concat(new[] { Path.Combine(root, "network.txt"), Path.Combine(home, "sunshine.exe"),
                    Path.Combine(home, "assets", "apps.json") });
            var files = new Dictionary<string, string>();
            using (var hash = SHA256.Create())
                foreach (string path in paths)
                    using (var input = File.OpenRead(path)) files[path] = BitConverter.ToString(hash.ComputeHash(input));
            return files;
        }

        /** @brief Install once, then alternate released dashboards while enforcing exact data preservation. */
        private static void Exercise(string archive, Assembly original, Assembly first, Assembly next, Assembly login) {
            string root = Path.Combine(Path.GetTempPath(), "Suncat-migration-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try {
                Prepare(original, root, archive, true);
                Populate(root, original);
                var baseline = Snapshot(root);
                var dashboards = new Dictionary<Assembly, string>();
                var sequence = new[] { original, first, login, login, first, next, login, original, login, next, next, original };
                foreach (var version in sequence) {
                    Prepare(version, root, Path.Combine(root, "no-download"), false);
                    var after = Snapshot(root);
                    Check(baseline.Count == after.Count && baseline.All(kv => after.ContainsKey(kv.Key) && after[kv.Key] == kv.Value),
                        "The profile or Sunshine changed during an upgrade or rollback.");
                    string web = Path.Combine(root, "host-2026.914.233613", "Sunshine", "assets", "web");
                    string entry = File.ReadAllText(Path.Combine(web, "index.html"));
                    if (dashboards.ContainsKey(version)) Check(dashboards[version] == entry, "Rollback did not restore the entry page.");
                    dashboards[version] = entry;
                }
                Check(dashboards[next] == dashboards[login], "The launcher-only hotfix changed the web entry page.");
                Check(dashboards.Values.Distinct().Count() == 3, "An earlier dashboard was not restored.");
                Console.WriteLine("First setup, " + sequence.Length + " reopens, upgrades and rollbacks passed. " + baseline.Count +
                    " host and account files were identical. No network, GUI, firewall operations or running host.");
            } finally { Directory.Delete(root, true); }
        }

        /** @brief Refuse a native host, networked machine, missing archive or unexpected binary before testing. */
        public static void Main(string[] args) {
            Check(args.Length == 5, "Expected 0.1.2, 0.2.0, 0.2.1, 0.2.2 and the upstream Sunshine ZIP.");
            Check(Environment.OSVersion.Platform == PlatformID.Unix && File.Exists("/.dockerenv") &&
                Directory.GetDirectories("/sys/class/net").Select(Path.GetFileName).SequenceEqual(new[] { "lo" }),
                "Use an isolated Linux Docker fixture with --network none.");
            Check(File.Exists(args[4]) && Path.GetFileName(args[4]) == Archive, "Supply the exact Windows lite ZIP.");
            Exercise(Path.GetDirectoryName(Path.GetFullPath(args[4])), Load(args[0], BaseHash), Load(args[1], FirstHash),
                Load(args[2], NextHash), Load(args[3], LoginHash));
        }
    }
}
