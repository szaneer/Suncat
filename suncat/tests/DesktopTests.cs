/**
 * @file DesktopTests.cs
 * @brief Offline update, origin, certificate, tray message, and repair regressions. Never run downloaded code.
 */
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Suncat {
    /** @brief All cryptographic fixtures are public. Their keys are unrelated to the release key. */
    internal static partial class Checks {
        private const string PublicPem = "-----BEGIN CERTIFICATE-----\nMIICtzCCAZ+gAwIBAgIBATANBgkqhkiG9w0BAQsFADAeMRwwGgYDVQQDDBNTdW5j\nYXQgdGVzdCBmaXh0dXJlMCAXDTIwMDEwMTAwMDAwMFoYDzIwOTkwMTAxMDAwMDAw\nWjAeMRwwGgYDVQQDDBNTdW5jYXQgdGVzdCBmaXh0dXJlMIIBIjANBgkqhkiG9w0B\nAQEFAAOCAQ8AMIIBCgKCAQEAtoM5K+kZykLLBCEmKdhFVhevicgDzL5TstR6UcvX\nbUZPenYG/LQmYCfn04eHYuWkPmGns1LOOCdLDfNbdcCdOL6Z4byH8YbDLA7JKl80\nhkqfGZuRlsb5NVQb35LrFcjCYp50IyPdhILPVaXmQE6SQyhnfKzaP96Iqt/nA1j/\nicLHYK+ZNuwcPlFS7BchWDc6GHEpslLsGLb3cGMGCHQPXlryjNzzY/c/IAY3qr/6\nyzwEGcUBVGcMCWjHB9JjdNpDU1ZuBsMvZOSx5Ro3ltLIqvxM/oUzBbYUhTbRrVzH\n66AMlEJNubpbUrRfmEpAypX+qmsVOEMAgrzMlzGEmS4I0wIDAQABMA0GCSqGSIb3\nDQEBCwUAA4IBAQCkLXLeMoe6BIOdM++0VmwmDWiNJlgXN0wUCGMnbD5PqoKOdhMG\nw8mJJ6ws9jICJLgSUz2JCV4lpVwpyz5eto4yHHabnTiMQASVMPfhKDP6/94bfxyk\nHLzC1t+kWeCB9MkHJujTIsrhJ/Xx7AEidRoou6uxKPzNnM22ljF9aWymuOC/2w2U\nwsNUiQQYM4VEiMZcHXnD4KhLZslo3DK4SYmfeFHk93i/kyAuvmaw0hDG9gnSgdKE\ngZAGSdmh8D3FPy5nzjap2VsV2C40QHwHrhzJSmDfM0C4F9FNVm5NzkqruE7O4roe\nr+MOpyvbJWz/LZERTdaYVt0srdmJkSMveieO\n-----END CERTIFICATE-----\n"; ///< Public test certificate valid 2020–2099.
        private const string Modulus = "vTkCe3zSWtVcL+p7pa0Vz8xV62IPS7V7v4RaJw444s39+dWY1rN5dZpkuVkS8P3nWDsd7azIDtbv3ZlAN7tZ8KRUtOI20tEnrhmSY1JHngTGHNWU5eFL3mv0uraMlnkAszEsnkM9iccmsMFyfze+it0zp4T9tAMtV4hRFP6hVjhnQh4s7X9vk5Mgk0GQRievOEtpFTPdrgnAwDUg4/9SQjzoJEyWWyfHCSCwTVWC88A3YugpsDdR3idpq500DMZGuXnvF+IAYv1Izgw3oYuBctB3o3CHOeBskAfpI4ymF1K0MMXSQ/6kx3VxXmGGqBu6lUJy5T2n8+jhlVVKW2pMUHv4o2KqhgZJpz3nDLdtizsI0v5GnRUmIRfh/2a644G+JzpiSlZ5pqWMbxVD5OPXHyDkn5tBhm4QRwTkkruQeuyhDugEdVPAs+7GbB8RVftyxbON1ykP9zwKo+eHhfPnASi+EBIeREsLNSvbgQlr681y7CmCGBGaw383hpeE5vVz"; ///< Test-only signing public key.
        private const string FirstRecord = "suncat-windows-x64-v1\n1.0.0\n18\nba881d225f314bd20d4555a0b1dcd89665a9188fc4701e7733f799c1b9dd6212\naaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\nlqhuMk9pIljYhxkSERem6upM/WKUPS2Y4W/yB6gq73OQr1eLof6DHYsPLtlbPezXT4v+bI1SAd3TQWRhJOJcQJwCFuJDeXxmPMXqqIVH03RGZmKaxy/Bkux+n8n1E9CF5br9IdI4yUBE4tJcCzQ8VHYTbEgBTjg5L6h9qA+ol5muO1/8g56CGUv/2F71LGcuHZihLSjP41Jv3UIV4vDOztDSANFy8EBfp8ptDZ/kFcaqjNVVfFbhbTaq5cbt26GwLUQoSrVbCKErBmlaRic1N85ULYN/k14fjHQBLvC6DLrUmkZN4eZZ3Vg9FSImvVpNGMZDUR2WJLTtH7EzD/4MHDQ8w0KI1K9WB10JcepzOeWIv7TQEe48Ee0M4EIqQlS6YRFP+BktFoewBAH7SstnHAwpaj10yeKySzRiv3YtvcE8rn/f8uzIrMwAoFvN3wvAigEgvxTns+LmWF5aR9kMp/6VR3rM8i/K8xoFT0xbpqNTJmluqfOFtjPB1I8SJr0B\n"; ///< Signed test record for version 1.0.0.
        private const string NextRecord = "suncat-windows-x64-v1\n1.0.1\n18\n6f8b0f767fe35f64a1e92a4be3786c50618c237b29d386a30c40e44d43eea45b\naaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\nkHvvP5YUpImLUaaMT658B7cnbifBwZZ82qc2u2c+O6vLTj1/r9DJtKZOlgs5qTHinRpmXYFjSY2XcWQL2ISEIKPU/m7VjXA99np3JJzi7Zwq6gy7CdFFreDh3rFDtjt5voorsVwurEBP7rS6emoyMq5rS1auk/fxtjn4+c+XP2hYpuT1bA7xayjq0XmvfMHLRv2QtMbFN5T62jiqU/sXyB2tiwMJK1ygW3QX+KC3Q/xgx5o0IO7EvJLX0oEaJtgFpe/Rb+IHklF9IIP90ls+UJPQ31jeE1qhuOKiV1fVehXzJBynFpObmg2tDsF9Mnp6WR0iko0PMPQihlSouwhp2NZZZvYV0vXdk8V5dA5R+YH9dp83mJudo/MSg6rWnc1/wvN638YJW56iwIeLRHVGsyJoT4xDGwD1vvPfpsPyu2VK7Dbs8uvCEe5xLVKzzYvK1MivC+8nk5316R0bzwUNgslm0Rx1RgwY6MUkNzRPAEqB2PVhGGP1fFONIsj2xTxS\n"; ///< Signed test record for version 1.0.1.

        /** @brief Exercise a production record and image without accessing the network or running it. */
        private static void SignedDelivery(string record, string executable) {
            var release = Release.Verify(File.ReadAllBytes(record), Release.PublicKey());
            using (var file = File.OpenRead(executable)) release.Check(file);
            Require(release.Number == Release.Running, "signed release number");
            Console.WriteLine("Verified signed Suncat " + release.Number + " and downloaded image.");
        }

        /** @brief Only the local fixture server may be used to prove real TLS acceptance and rejection. */
        private static void LocalTls(string cert, int port) {
            var pin = new DashboardPin(File.ReadAllText(cert), () => true);
            using (var client = new TcpClient(AddressFamily.InterNetwork)) {
                client.SendTimeout = client.ReceiveTimeout = 5000;
                client.Connect(IPAddress.Loopback, port);
                pin.Handshake(client.GetStream());
            }
            Console.WriteLine("Accepted exact loopback certificate.");
        }

        /** @brief Replay the documented navigation failure before the Basic authentication prompt and final success. */
        private static void LoginSequence(DashboardPin pin) {
            var flow = new DashboardNavigation();
            Require(!flow.Waiting && flow.Complete(false, 0, false, true), "certificate decision precedes challenge");
            Require(!flow.Waiting, "no retry during certificate check");
            Require(flow.Complete(false, 401, true, false) && flow.Waiting, "initial 401 keeps login open");
            Require(flow.Complete(false, 0, false, true) && flow.Waiting, "interrupted login allows retry");
            Require(flow.Complete(false, 401, false, false) && flow.Waiting, "repeated 401 keeps login open");
            Require(flow.Complete(true, 200, false, false) && !flow.Waiting, "successful document clears retry");
            Require(flow.Complete(false, 0, true, false) && flow.Waiting, "runtime challenge without HTTP code");
            Require(!flow.Complete(false, 403, false, false), "permission refusal is terminal");
            Require(!new DashboardNavigation().Complete(false, 0, false, false), "unreachable is terminal");
            Require(!new DashboardNavigation().Complete(false, 407, false, false), "proxy challenge is terminal");
            string prompt = "Basic realm=\"Sunshine Gamestream Host\", charset=\"UTF-8\"";
            Require(DashboardNavigation.MayPrompt(pin, HostConfig.Dashboard, prompt), "pinned Sunshine login");
            Require(DashboardNavigation.MayPrompt(pin, "https://127.0.0.1:48190", "basic"), "authority without root slash");
            Require(DashboardNavigation.MayPrompt(pin, HostConfig.Dashboard + "pin", prompt), "pinned pairing login");
            foreach (var challenge in new string[] { null, "", "basicx", "NTLM", "Bearer test", "Digest realm=\"Sunshine\"" })
                Require(!DashboardNavigation.MayPrompt(pin, HostConfig.Dashboard, challenge), "unsupported auth method");
            foreach (var uri in new string[] { null, "", "https://127.0.0.1:48190.invalid", "https://127.0.0.1:48190@evil.invalid/",
                "http://127.0.0.1:48190", "https://localhost:48190/", "https://127.0.0.1:48189/", "https://[::1]:48190/" })
                Require(!DashboardNavigation.MayPrompt(pin, uri, prompt), "untrusted login origin");
        }

        /** @brief Match the pinned certificate, expected origin, exact process, and valid dates together. */
        private static void WindowTrust(string root) {
            bool owner = true;
            var pin = new DashboardPin(PublicPem, () => owner);
            const string admin = HostConfig.Dashboard;
            LoginSequence(pin);
            Require(pin.Matches(admin, PublicPem.Replace("\n", "\r\n")), "match public leaf");
            Require(pin.Allows(admin + "welcome") && pin.Allows(admin + "pin?id=2"), "private dashboard");
            Require(!pin.Matches(admin, "garbage") && !pin.Matches(admin, PublicPem + PublicPem), "malformed or chained PEM");
            var der = DashboardPin.Decode(PublicPem);
            der[der.Length - 1] ^= 1;
            Require(!pin.Matches(admin, "-----BEGIN CERTIFICATE-----\n" + Convert.ToBase64String(der) +
                "\n-----END CERTIFICATE-----"), "different certificate with same key");
            Require(!pin.ValidAt(new DateTime(2010, 1, 1)) && !pin.ValidAt(new DateTime(2101, 1, 1)), "certificate time bounds");
            owner = false;
            Require(!pin.Matches(admin, PublicPem), "wrong server process");
            Require(!DashboardNavigation.MayPrompt(pin, admin, "Basic"), "no login after process changes");
            owner = true;
            foreach (var uri in new string[] { "https://127.0.0.1/", "http://127.0.0.1:48190/", "https://localhost:48190/",
                "https://127.0.0.1:48189/", "https://127.0.0.1:48190@x/", "https://127.0.0.1.invalid:48190/",
                "https://user@127.0.0.1:48190/", "file:///tmp/file", "data:text/html,Hello", "https://[::1]:48190/", "", null })
                Require(!pin.Matches(uri, PublicPem), "reject non-dashboard origins");
            foreach (var bad in new[] { null, "", PublicPem + "object", new String('a', 16385),
                "-----BEGIN CERTIFICATE-----!-----END CERTIFICATE-----" })
                Reject<InvalidDataException>(() => DashboardPin.Decode(bad), "invalid public PEM");
            var package = new Package(root);
            string location = DashboardRuntime.Extract(package);
            Require(Directory.GetFiles(location).Length == 4 && File.Exists(Path.Combine(location, "LICENSE.txt")), "pinned viewer components");
            string loader = Path.Combine(location, "WebView2Loader.dll");
            var original = File.ReadAllBytes(loader);
            File.WriteAllText(loader, "damaged");
            Require(DashboardRuntime.Extract(package) == location && File.ReadAllBytes(loader).SequenceEqual(original), "restore runtime integrity");
            string id = new string('d', 32);
            string message = "pair|" + id + "|100.66.12.1|MacBook";
            var valid = PairAlert.Read(message);
            Require(valid.Id == id && valid.Caption.Contains("MacBook") && !valid.Caption.Contains(id), "specific request without ID in toast");
            Require(PairAlert.Read(message + "\nForgeries").Caption.StartsWith("Moonlight device"), "untrusted text");
            foreach (string bad in new[] { message + "|command", message.Replace("100.66.12.1", "localhost"), message.Replace(id, "abc"),
                message.Replace("pair|", "accept|"), null, "", new string('f', 300) })
                Require(PairAlert.Read(bad) == null, "reject invalid tray messages");
        }

        /** @brief Authenticate metadata, stage a file, defer live updates, exercise failed boot and promote a successful version. */
        private static void UpdateTests(string root) {
            var key = Convert.FromBase64String(Modulus);
            var bytes = Encoding.ASCII.GetBytes(FirstRecord);
            var first = Release.Verify(bytes, key);
            var next = Release.Verify(Encoding.ASCII.GetBytes(NextRecord), key);
            var original = new Version(0,2,0);
            Require(!Release.PublicKey().SequenceEqual(key), "isolate the test signer");
            Reject<InvalidDataException>(() => Release.Verify(bytes, Release.PublicKey()), "reject unrelated signing key");
            foreach (var bad in new [] { FirstRecord.Replace("1.0.0", "1.0.1"), FirstRecord.Replace("1.0.0", "01.0.0"),
                FirstRecord.Replace("1.0.0", "a/../../file"), FirstRecord.Replace("windows", "other"), FirstRecord.Replace("\n", "\r\n"),
                FirstRecord.TrimEnd(), FirstRecord + "extra\n", new String('x', 2100), FirstRecord.Replace("\n18\n", "\n99999999\n") })
                Reject<InvalidDataException>(() => Release.Verify(Encoding.ASCII.GetBytes(bad), key), "reject altered or malformed release");
            Require(Release.Allowed(Release.Latest) && Release.Allowed(first.Url), "fixed release authorities");
            foreach (var bad in new[] { "http://example.com/", Release.Channel + "../1.0.0/Suncat.exe",
                Release.Channel + "1.0.0/other.exe", first.Url + "?other", first.Url + "/extra", Release.Channel + "1.0.0.0/Suncat.exe" })
                Require(!Release.Allowed(bad), "invalid package URL");
            Require(Package.AllowedDownload(Release.Latest, new Uri(Release.Latest)) &&
                !Package.AllowedDownload(first.Url, new Uri(next.Url)), "no redirect between versions");
            var paths = new Package(Path.Combine(root, "updates-test"));
            var store = new UpdateStore(paths, key);
            store.CheckOnOpen = false;
            Require(!store.CheckOnOpen, "manual only");
            store.CheckOnOpen = true;
            Require(store.CheckOnOpen && store.Waiting() == null, "notify on open");
            string target = null;
            Action<string> start = file => target = file;
            Action<string, string> accept = (file, url) => Require(File.Exists(file) && Release.Allowed(url), "Windows attachment review");
            using (var data = new MemoryStream(Encoding.ASCII.GetBytes("verified preview A")))
            using (var data2 = new MemoryStream(Encoding.ASCII.GetBytes("verified preview B"))) {
                Reject<InvalidDataException>(() => store.Stage(first, data2, original, accept), "mismatched image");
                Reject<InvalidDataException>(() => first.Check(new MemoryStream()), "truncated image");
                Reject<IOException>(() => store.Stage(first, data, original, (p, u) => { throw new IOException(); }), "Windows denied download");
                Reject<InvalidDataException>(() => store.Stage(first, data, original, (p, u) => File.AppendAllText(p, "changed")), "Windows changed image");
                Require(store.Waiting() == null, "failed checks did not stage anything");
                store.Stage(first, data, original, accept);
                Require(store.Waiting() == first.Number && store.Highest(original) == first.Number, "verified file staged");
                Reject<InvalidOperationException>(() => store.Stage(first, data, original, accept), "no replay");
                Require(!store.Redirect(original, "base", () => true, start) && target == null, "never start over active stream");
                Require(store.Redirect(original, "base", () => false, start) && target.EndsWith("Suncat.exe"), "try once on next open");
                Require(!store.Redirect(original, "base", () => false, start) && store.Notice.Contains("working version"), "failed boot rollback");
                store.Stage(first, data, original, accept);
                Require(!store.Redirect(original, "base", () => false, f => { throw new IOException(); }), "blocked process start");
                store.Stage(first, data, original, accept);
                Require(store.Redirect(original, "base", () => false, start), "retry after explicit consent");
                var child = new UpdateStore(paths, key);
                Require(!child.Redirect(first.Number, target, () => false, start), "staged image does not loop");
                child.Acknowledge();
                string good = target;
                Require(store.Highest(original) == first.Number && store.Waiting() == null, "successful first window committed");
                Require(!store.CanStage(first, original), "healthy active copy cannot be replayed");
                Require(store.Redirect(original, "base", () => false, start) && target == good, "stable bootstrap launches active image");
                store.Stage(next, data2, first.Number, accept);
                Require(store.Redirect(original, "base", () => false, start) && target != good, "newer approved update");
                Require(store.Redirect(original, "base", () => false, start) && target == good, "recover previous working release");
                store.Stage(next, data2, first.Number, accept);
                File.WriteAllText(Path.Combine(paths.Root, "updates", "1.0.1", "Suncat.exe"), "malformed");
                Require(store.Redirect(original, "base", () => false, start) && target == good, "recheck pending bytes before launch");
                File.WriteAllText(good, "tampered");
                target = null;
                Require(!store.Redirect(original, "base", () => false, start) && target == null, "never launch altered image");
                Require(store.CanStage(first, original), "repair exact signed release");
                Reject<IOException>(() => store.Stage(first, data, original, (p, u) => { throw new IOException(); }), "OS blocked repair");
                Require(store.CanStage(first, original) && File.ReadAllText(good) == "tampered", "blocked repair did not publish a launcher");
                store.Stage(first, data, original, accept);
                Require(store.Redirect(original, "base", () => false, start) && target == good, "repaired image is verified before launch");
                Require(!child.Redirect(first.Number, target, () => false, start), "repaired launcher opens");
                child.Acknowledge();
                string folder = Path.Combine(paths.Root, "updates");
                File.WriteAllText(Path.Combine(folder, "pending.txt"), "damaged");
                File.WriteAllText(Path.Combine(folder, "starting.txt"), new String('x', Release.Limit + 1));
                target = null;
                Require(store.Redirect(original, "base", () => false, start) && target == good, "damaged records leave active image usable");
                Require(store.Waiting() == null && Directory.GetFiles(folder, "*.invalid").Length == 2, "invalid records isolated");
                File.WriteAllText(Path.Combine(folder, "active.txt"), "damaged");
                target = null;
                Require(!store.Redirect(original, "base", () => false, start) && target == null && store.CanStage(first, original),
                        "original launcher remains usable after active pointer corruption");
            }
        }

        /** @brief Repair missing and modified host files without a reset, display change, or user data deletion. */
        private static void RepairTests(Package paths, string archive) {
            string config = File.ReadAllText(paths.DesktopConfig);
            string state = File.ReadAllText(paths.State);
            string personal = Path.Combine(paths.Config, "keep.txt");
            File.WriteAllText(personal, "keep this user's file");
            File.Delete(Path.Combine(paths.Home, "zlib1.dll"));
            paths.Prepare(Path.GetDirectoryName(archive), "", message => {}, CancellationToken.None, true);
            paths.VerifyBinary();
            Require(File.ReadAllText(paths.DesktopConfig) == config && File.ReadAllText(paths.State) == state &&
                File.ReadAllText(personal) == "keep this user's file", "repair preserves credentials, pairings and settings");
            paths.InstallWeb("192.168.1.9", false, false, true);
            string dashboard = File.ReadAllText(Path.Combine(paths.Web, "index.html"));
            Require(dashboard.Contains("suncat-local-only") && !dashboard.Contains("192.168.1.9"), "dashboard only has no LAN address");
            var access = new Access();
            var live = new VpnStatus { TailIp = "100.90.1.8" };
            Require(access.PairingHints(live).Contains("suncat-detected-tail") && !access.Any, "direct route suggestion is not approval");
            access.Deck = "100.64.1.6";
            Require(!access.PairingHints(live).Contains("suncat-detected-tail"), "no duplicate enabled route");
        }
    }
}
