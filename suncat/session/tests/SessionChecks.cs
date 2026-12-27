/**
 * @file SessionChecks.cs
 * @brief Offline display, session, download and controller fixtures. No transfer or installer can run here.
 */
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Suncat {
    /** @brief Exercise the same policy and parsing functions the release uses. */
    internal static class SessionChecks {
        private static int count; ///< Assertion total.
        private const string Id = "{22ca2c2c-b826-42ca-921f-c9807349ba56}"; ///< Synthetic display.
        private const string LocalId = "{36f51012-8c62-4c3a-a288-a2c8c6b8db65}"; ///< Independent panel.
        private const string Gdi = @"\\.\DISPLAY7"; ///< No raw machine information.
        private const string Other = @"\\.\DISPLAY1"; ///< Simulated local desktop.

        /** @brief Fail at the first broken invariant. */
        private static void Check(bool pass, string reason) {
            if (!pass) throw new Exception(reason);
            ++count;
        }

        /** @brief Reject only expected failure types. */
        private static void Reject<T>(Action action, string reason) where T : Exception {
            try { action(); } catch (T) { ++count; return; }
            throw new Exception(reason);
        }

        /** @brief Generate a topology with an extended desktop and a virtual display. */
        private static Output Panel(string source = Gdi, bool verified = true, bool shared = false) {
            return new Output { Source = source, Virtual = verified, Clone = shared, MonitorPath = "fixture", Target = 0,
                Adapter = 987654321012345L, Width = 2560, Height = 1440, Refresh = 119.88, Color = "HDR active" };
        }

        /** @brief Reproduce the field names and escaping of a single Sunshine enumeration. */
        private static string Report(params string[] fields) {
            var devices = new List<object>();
            for (int i = 0; i < fields.Length; i += 2)
                devices.Add(new { device_id = fields[i], display_name = fields[i + 1], friendly_name = "Virtual Display" });
            return "Info: " + PanelReport.Marker + "\n" + new JavaScriptSerializer().Serialize(devices) + "\n[other]";
        }

        /** @brief A cloned desktop, stale probe or plausible name on another monitor never qualifies. */
        private static void Identity() {
            Check(DeviceNode.IsVirtualId("MttVDD") && DeviceNode.IsVirtualId(@"ROOT\mttvdd"), "signed hardware IDs");
            foreach (string value in new string[] { null, "Virtual Display", "MttVDD ", "ROOT\\MttVDD2", "DISPLAY\\MTT" })
                Check(!DeviceNode.IsVirtualId(value), "unverified hardware");
            Check(!DeviceNode.VirtualParent(""), "missing device path");
            var expected = Panel();
            var local = Panel(Other, false);
            var copy = Panel();
            Check(Screens.OnlyVirtual(new[] { local, expected }) == expected, "one extended virtual display");
            foreach (var items in new[] { new Output[0], new[] { local }, new[] { expected, copy }, new[] { Panel(Gdi, true, true) } })
                Reject<InvalidOperationException>(() => Screens.OnlyVirtual(items), "unsafe topology");
            string good = Report(LocalId, Other, Id.ToUpperInvariant(), Gdi.ToLowerInvariant());
            Check(VirtualProfile.Match(good, expected, copy) == Id, "normalized GUID");
            Check(VirtualProfile.Match(Report(Id, Other) + good, expected, copy) == Id, "last enumeration");
            Check(VirtualProfile.Match(Report(LocalId, "", Id, Gdi), expected, copy) == Id, "inactive unrelated display");
            Reject<InvalidOperationException>(() => VirtualProfile.Match(good, local, local), "physical display");
            Reject<InvalidOperationException>(() => VirtualProfile.Match(good, expected, null), "hot unplug");
            Reject<InvalidOperationException>(() => VirtualProfile.Match(good, null, copy), "no initial output");
            foreach (var altered in new[] { Panel(Gdi, false), Panel(Gdi, true, true), Panel(Other) })
                Reject<InvalidOperationException>(() => VirtualProfile.Match(good, expected, altered), "changed route");
            copy.Adapter++;
            Reject<InvalidOperationException>(() => VirtualProfile.Match(good, expected, copy), "changed adapter");
            copy = Panel(); copy.Target++;
            Reject<InvalidOperationException>(() => VirtualProfile.Match(good, expected, copy), "changed target");
            copy = Panel(); copy.MonitorPath = "another";
            Reject<InvalidOperationException>(() => VirtualProfile.Match(good, expected, copy), "reused output");
            copy = Panel(Gdi + "\n");
            Reject<InvalidOperationException>(() => VirtualProfile.Match(good, copy, copy), "noncanonical source");
            copy = Panel();
            foreach (var conflict in new[] { Report(Id, Other), Report(Id, Other, Id, Gdi), Report(Id, Gdi, LocalId, Gdi) })
                Reject<InvalidOperationException>(() => VirtualProfile.Match(conflict, expected, copy), "ambiguous output");
            foreach (string log in new[] { null, Report(), Report("bad", Gdi), Report(Guid.Empty.ToString("B"), Gdi),
                                           good + "\nInfo: Sunshine version: new", good + PanelReport.Marker + "[" })
                Reject<InvalidDataException>(() => VirtualProfile.Match(log, expected, copy), "stale identity");
            foreach (var bad in new[] { null, Id + " upnp=enabled", Guid.Empty.ToString("B"), Id.Trim('{', '}') })
                Reject<InvalidDataException>(() => VirtualProfile.Arguments(bad, false), "invalid command data");
            string args = VirtualProfile.Arguments(Id, false);
            Check(args.StartsWith(HostConfig.LaunchArguments(false, false) + " ", StringComparison.Ordinal), "launcher defaults");
            foreach (var item in new[] { "dd_configuration_option=ensure_primary", "dd_resolution_option=auto",
                    "dd_refresh_rate_option=auto", "dd_hdr_option=auto", "dd_config_revert_on_disconnect=enabled",
                    "dd_config_revert_delay=3000", "output_name=" + Id, "lan_encryption_mode=2", "wan_encryption_mode=2",
                    "upnp=disabled", "origin_web_ui_allowed=pc" })
                Check(args.Split(' ').Count(x => x == item) == 1, item);
            Check(!args.Contains("gamepad") && !args.Contains("controller="), "no unrequested controller changes");
            Check(VirtualProfile.Arguments(Id, true) == args + " controller=enabled gamepad_driver=vigembus gamepad=x360", "one-session Xbox");
        }

        /** @brief Model SDK structures at byte offsets, with a separate source adapter and a zero target ID. */
        private static void Signals() {
            var req = Screens.Request(15, 36, Int64.MaxValue - 10, 2);
            Check(req.Length == 36 && BitConverter.ToInt32(req, 0) == 15 && BitConverter.ToInt32(req, 4) == 36, "header fields");
            Check(BitConverter.ToInt64(req, 8) == Int64.MaxValue - 10 && BitConverter.ToUInt32(req, 16) == 2, "target fields");
            var paths = new byte[144];
            var modes = new byte[128];
            BitConverter.GetBytes(96845677777L).CopyTo(paths, 72);
            BitConverter.GetBytes(5).CopyTo(paths, 80);
            BitConverter.GetBytes(1).CopyTo(paths, 84);
            BitConverter.GetBytes(197645678777L).CopyTo(paths, 92);
            BitConverter.GetBytes(120000).CopyTo(paths, 120);
            BitConverter.GetBytes(1001).CopyTo(paths, 124);
            BitConverter.GetBytes(1).CopyTo(paths, 132);
            BitConverter.GetBytes(1).CopyTo(paths, 140);
            BitConverter.GetBytes(1).CopyTo(modes, 64);
            BitConverter.GetBytes(5).CopyTo(modes, 68);
            BitConverter.GetBytes(96845677777L).CopyTo(modes, 72);
            BitConverter.GetBytes(2560).CopyTo(modes, 80);
            BitConverter.GetBytes(1440).CopyTo(modes, 84);
            var panel = Screens.Parse(paths, 72, modes, 2);
            Check(panel.Width == 2560 && panel.Height == 1440 && Math.Abs(panel.Refresh - 119.88) < .001, "fractional 120");
            Check(panel.Adapter == 197645678777L && panel.Target == 0, "target independent of source");
            Check(panel.Summary() == "2560 × 1440 · 119.88 Hz · Color unknown", "signal text");
            Check(Screens.Parse(paths, 72, modes, 1) == null && Screens.Parse(paths, 72, modes, 3) == null, "mode count");
            foreach (var offset in new[] { -1, 0, 73, Int32.MaxValue }) Check(Screens.Parse(paths, offset, modes, 2) == null, "offset");
            foreach (var where in new[] { 132, 140, 84 }) {
                var bad = (byte[])paths.Clone(); bad[where] = 0;
                Check(Screens.Parse(bad, 72, modes, 2) == null, "invalid path");
            }
            foreach (var where in new[] { 64, 68, 72, 80, 84 }) {
                var bad = (byte[])modes.Clone(); Array.Clear(bad, where, 4);
                Check(Screens.Parse(paths, 72, bad, 2) == null, "invalid source mode");
            }
            Array.Clear(paths, 124, 4);
            Check(Screens.Parse(paths, 72, modes, 2).Refresh == 0, "zero denominator");
            Check(Screens.Color(51, 2, true) == "HDR active", "HDR current");
            Check(Screens.Color(49, 0, true) == "HDR off", "user preference alone");
            Check(Screens.Color(49, 2, true) != "HDR active", "inactive flag");
            Check(Screens.Color(59, 1, true) == "Wide color", "wide color only");
            Check(Screens.Color(57, 0, true) == "HDR restricted", "policy");
            Check(Screens.Color(0, 0, true) == "SDR" && Screens.Color(3, 0, false) == "Advanced color", "legacy or SDR");
            var rates = new Modes();
            rates.Include(2560, 1440, 120, 32, true);
            rates.Include(3840, 2160, 60, 16, false);
            rates.Include(1920, 1080, 144, 32, false);
            rates.Include(3840, 2160, 30, 32, false);
            Check(!rates.Full120 && !rates.Qhd120 && !rates.FourK60 && !rates.FourK120, "exclude unsuitable modes");
            rates.Include(1920, 1080, 119, 32, false);
            rates.Include(2560, 1440, 120, 32, false);
            rates.Include(3840, 2160, 59, 32, false);
            Check(rates.Full120 && rates.Qhd120 && rates.FourK60 && !rates.FourK120, "advertised modes");
            rates.Include(3840, 2160, 120, 32, false);
            Check(rates.FourK120 && rates.Listed().Contains("4K120"), "opt-in 4K120");
            var state = new SessionState { Console = true, Vdd = true };
            var local = Panel(Other, false);
            var vdd = Panel();
            var list = new List<Output> { local, vdd };
            state.Describe(list, s => rates);
            Check(state.Panel == vdd && state.ScreenText.Contains("119.88") && state.ModeText.Contains("4K120"), "availability vs active");
            state.Describe(list, s => rates, new PanelRoute(PanelState.Active, Other));
            Check(state.Panel == local, "known SudoVDA lease has priority");
            state.Describe(list, s => rates, new PanelRoute(PanelState.Denied));
            Check(state.Panel == null && !state.ScreenText.Contains("119.88"), "never guess another device");
            var changed = Panel();
            changed.Target++;
            state.Describe(list, s => rates, null, changed);
            Check(state.Panel == null && state.ScreenText.Contains("unavailable"), "warn after device removal");
            state.Describe(list, s => rates, null, Panel(Other));
            Check(state.Panel == vdd, "same virtual hardware after renumber");
            Check(MotionWindow.Rate(.9, 2).Contains("Measuring") && MotionWindow.Rate(20, 2398).Contains("119.9"), "measured redraw rate");
            Check(MotionWindow.Phase(0) == 0 && MotionWindow.Phase(1.5) == 1 && MotionWindow.Phase(3) == 0, "smooth motion");
        }

        /** @brief A held input, packet repetition, a disconnect or two unrelated slots cannot pass the test. */
        private static void Controller() {
            var check = new InputCheck();
            Check(!check.Sample(0, true, true), "held at start");
            Check(!check.Sample(0, true, false), "first release");
            Check(!check.Sample(0, true, true), "first press");
            Check(!check.Sample(0, true, true), "repeat ignored");
            Check(!check.Sample(1, true, false) && !check.Sample(1, true, true), "another controller");
            Check(!check.Sample(0, false, false) && !check.Sample(0, true, true), "reset on unplug");
            Check(!check.Sample(0, true, false) && !check.Sample(0, true, true), "retry press one");
            Check(!check.Sample(0, true, false) && check.Sample(0, true, true), "retry press two");
        }

        /** @brief Verify all safety gates without calling any Windows API. */
        private static void Desktop() {
            Check(DesktopSwitch.Allowed(7, 1, 2, 0, true, true), "current foreground RDP");
            Check(!DesktopSwitch.Allowed(0, 1, 2, 0, true, true), "service");
            Check(!DesktopSwitch.Allowed(1, 1, 2, 0, true, true), "already on console");
            Check(!DesktopSwitch.Allowed(7, UInt32.MaxValue, 2, 0, true, true), "console in transition");
            Check(!DesktopSwitch.Allowed(7, 1, 2, 0, false, true), "console occupied");
            Check(!DesktopSwitch.Allowed(7, 1, 2, 0, true, false), "background request");
            foreach (int type in new[] { -1, 0, 1, 3 })
                Check(!DesktopSwitch.Allowed(7, 1, type, 0, true, true), "not RDP");
            foreach (int state in new[] { -1, 1, 2, 3, 4, 5, 6, 7, 8, 9 }) {
                Check(!DesktopSwitch.Allowed(7, 1, 2, state, true, true), "inactive RDP");
                Check(!DesktopSwitch.Local(7, 7, 0, state, true), "inactive local desktop");
            }
            Check(DesktopSwitch.Local(7, 7, 0, 0, true), "interactive console");
            Check(!DesktopSwitch.Local(0, 0, 0, 0, true), "non-interactive");
            Check(!DesktopSwitch.Local(7, 7, 2, 0, true), "remote after transition");
            Check(!DesktopSwitch.Local(7, 7, 0, 0, false), "lock screen");
            Check(!DesktopSwitch.Local(7, 1, 0, 0, true), "another session");
            VirtualProfile.RequireIdleHost(false, true, true);
            Reject<InvalidOperationException>(() => VirtualProfile.RequireIdleHost(true, true, true), "running");
            Reject<InvalidOperationException>(() => VirtualProfile.RequireIdleHost(false, false, true), "unknown launcher");
            Reject<InvalidOperationException>(() => VirtualProfile.RequireIdleHost(false, true, false), "missing setup");
            using (var wrong = new MemoryStream(new byte[1166848])) Check(!SessionState.IsLauncher(wrong), "different version");
            using (var wrong = new MemoryStream()) Check(!SessionState.IsLauncher(wrong), "truncated launcher");
        }

        /** @brief Return test responses entirely in memory. No request reaches the network. */
        private sealed class Stub : HttpMessageHandler {
            internal readonly Queue<HttpResponseMessage> Replies = new Queue<HttpResponseMessage>(); ///< Expected sequence.
            internal readonly List<Uri> Seen = new List<Uri>(); ///< Verify redirect enforcement.

            /** @brief Record each attempted address and serve a single canned response. */
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) {
                token.ThrowIfCancellationRequested();
                Seen.Add(request.RequestUri);
                return Task.FromResult(Replies.Dequeue());
            }
        }

        /** @brief A response without a trusted Content-Length exercises streamed byte limits. */
        private static HttpResponseMessage Data(byte[] body, long declared) {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };
            response.Content.Headers.ContentLength = declared;
            return response;
        }

        /** @brief Prepare one 302 response without following the URL. */
        private static HttpResponseMessage Redirect(string url) {
            var response = new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location = new Uri(url);
            return response;
        }

        /** @brief Reject redirects, wrong lengths, partial data and network failures before opening any file. */
        private static void Downloads() {
            const string cdn = "https://release-assets.githubusercontent.com/github-production-release-asset/123/456?expires=example";
            foreach (var file in new[] { SetupFile.Display, SetupFile.Controller }) {
                Check(file.Allowed(new Uri(file.Source), 0), "fixed initial URL");
                Check(file.Allowed(new Uri(cdn), 1), "fixed destination");
                Check(!file.Allowed(new Uri(cdn), 2) && !file.Allowed(new Uri(cdn), 0), "hop bounds");
                Check(!file.Allowed(new Uri(file.Source + "?substitution"), 0), "initial URL mutation");
                foreach (string url in new[] { cdn.Replace("https", "http"), cdn.Replace(".com/", ".com.example/"),
                        cdn.Replace("https://", "https://other@"), cdn.Replace(".com/", ".com:4433/"), cdn + "#fragment",
                        cdn.Replace("release-asset/", "release-asset2/"), file.Source })
                    Check(!file.Allowed(new Uri(url), 1), "redirect validation");
                Check(!file.Allowed(null, 1) && !file.Allowed(new Uri("next", UriKind.Relative), 1), "relative path");
                using (var wrong = new MemoryStream(new byte[16])) Check(!file.Matches(wrong), "wrong size");
            }
            var target = SetupFile.Controller;
            int size = (int)target.Bytes;
            var handler = new Stub();
            using (var client = new HttpClient(handler))
            using (var output = new MemoryStream()) {
                Action run = () => target.Fetch(client, output, p => {}, CancellationToken.None).GetAwaiter().GetResult();
                handler.Replies.Enqueue(Redirect("https://example.invalid/"));
                Reject<InvalidDataException>(run, "foreign redirect");
                Check(handler.Seen.Count == 1, "no outbound hop");
                handler.Replies.Enqueue(Redirect(cdn));
                handler.Replies.Enqueue(Redirect(cdn));
                Reject<InvalidDataException>(run, "two redirects");
                handler.Replies.Enqueue(new HttpResponseMessage(HttpStatusCode.NotFound));
                Reject<InvalidDataException>(run, "failed response");
                handler.Replies.Enqueue(Data(new byte[1], size + 1));
                Reject<InvalidDataException>(run, "wrong header");
                handler.Replies.Enqueue(Data(new byte[1], size));
                Reject<InvalidDataException>(run, "short stream");
                output.SetLength(0);
                handler.Replies.Enqueue(Data(new byte[size + 1], size));
                Reject<InvalidDataException>(run, "long stream");
                Check(output.Length <= size, "bounded buffer");
                output.SetLength(0);
                handler.Replies.Enqueue(Redirect(cdn));
                handler.Replies.Enqueue(Data(new byte[size], size));
                int last = -1;
                target.Fetch(client, output, p => { if (p <= last || p > 100) throw new Exception("progress"); last = p; },
                    CancellationToken.None).GetAwaiter().GetResult();
                Check(last == 100 && output.Length == size && !target.Matches(output), "same-length substitution");
                using (var cancel = new CancellationTokenSource()) {
                    cancel.Cancel();
                    Reject<OperationCanceledException>(() => target.Fetch(client, output, p => {}, cancel.Token).GetAwaiter().GetResult(), "cancel");
                }
            }
        }

        /** @brief Optionally hash local reference files without invoking any of their code. */
        private static void Packages(string path) {
            using (var stream = File.OpenRead(Path.Combine(path, "Suncat-0.2.2.exe")))
                Check(SessionState.IsLauncher(stream), "0.2.2 digest");
            foreach (var file in new[] { SetupFile.Controller, SetupFile.Display })
                using (var stream = File.OpenRead(Path.Combine(path, file.FileName)))
                    Check(file.Matches(stream), file.Name);
            if (Directory.Exists(Path.Combine(path, "0.2.2"))) {
                Check(SessionState.Bundle(Path.Combine(path, "0.2.2"), false), "verified sibling");
                Check(!SessionState.Bundle(Path.Combine(path, "0.2.0"), false), "wrong sibling");
            }
            Console.WriteLine("All three reference files matched their pinned lengths and SHA-256 hashes.");
        }

        /** @brief Test scenes in the same order as the Linux-only native fixture. */
        private enum NativeScene {
            QhdHdr, Remote, Detached, Locked, Occupied, Denied, Truncated, FullHdSdr, UhdHdr, Legacy
        }

        /** @brief Fail if a query buffer or input desktop handle from the preceding test was leaked. */
        [DllImport("native_fixture.so", ExactSpelling = true)]
        private static extern int FixtureSelect(NativeScene scene);

        /** @brief Bind the read-only methods without changing the production API or calling any transfer code. */
        private static T DesktopReader<T>(string name) where T : class {
            MethodInfo method = typeof(DesktopSwitch).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
            return (T)(object)Delegate.CreateDelegate(typeof(T), method);
        }

        /** @brief Check native state parsing before, during and after a simulated desktop change. */
        private static void DesktopInterop() {
            var query = DesktopReader<Func<uint, int, int>>("Query");
            var console = DesktopReader<Func<uint>>("WTSGetActiveConsoleSessionId");
            var ordinary = DesktopReader<Func<bool>>("OrdinaryDesktop");
            var input = new InputCheck();
            bool connected;
            foreach (NativeScene scene in Enum.GetValues(typeof(NativeScene))) {
                Check(FixtureSelect(scene) == 1, "native release before " + scene);
                uint target = console();
                int protocol = query(7, 16), state = query(7, 8);
                bool active = ordinary();
                int user = target == 1 ? query(target, 5) : -1;
                bool canMove = DesktopSwitch.Allowed(7, target, protocol, state, user == 0, active);
                bool local = DesktopSwitch.Local(7, target, protocol, state, active);
                bool expectedLocal = scene == NativeScene.QhdHdr || scene == NativeScene.FullHdSdr ||
                    scene == NativeScene.UhdHdr || scene == NativeScene.Legacy;
                Check(canMove == (scene == NativeScene.Remote), "move eligibility " + scene);
                Check(local == expectedLocal, "console available " + scene);
                Check(!DesktopSwitch.Allowed(7, target, protocol, state, user == 0, false), "background transfer " + scene);
                if (scene == NativeScene.QhdHdr) {
                    Check(!input.Poll(out connected) && connected, "initial controller released");
                    Check(!input.Poll(out connected) && connected, "one press before disconnect");
                } else if (scene == NativeScene.Denied || scene == NativeScene.Truncated) {
                    Check(!active && user == -1, "ignore uncertain desktop " + scene);
                    if (scene == NativeScene.Truncated) Check(protocol == -1 && state == -1, "short query");
                } else if (scene == NativeScene.Occupied) {
                    Check(user == 1 && protocol == 2 && active, "refuse occupied console");
                } else if (scene == NativeScene.Locked) {
                    Check(!active && target == 7 && state == 0, "lock while WTS active");
                } else if (scene == NativeScene.Detached) {
                    Check(!active && target == UInt32.MaxValue && state == 4, "no connected console");
                    Check(Screens.Active().Count == 0, "display access denied");
                } else if (scene == NativeScene.Remote) {
                    var outputs = Screens.Active();
                    Check(outputs.Single().Summary() == "3840 × 2160 · 32 Hz · SDR", "RDP source rate");
                    Reject<InvalidOperationException>(() => Screens.OnlyVirtual(outputs), "reject RDP as virtual display");
                    Check(!DeviceNode.Present(true), "absent gamepad bus");
                    Check(!input.Poll(out connected) && !connected, "gamepad disconnected");
                } else if (scene == NativeScene.FullHdSdr) {
                    Check(Screens.OnlyVirtual(Screens.Active()).Summary() == "1920 × 1080 · 120 Hz · HDR off",
                        "ten-bit signal and preference without HDR");
                    Check(DeviceNode.Present(true), "gamepad bus returned");
                    for (int poll = 0; poll < 4; poll++)
                        Check(input.Poll(out connected) == (poll == 3) && connected, "require two fresh presses after reconnect");
                } else if (scene == NativeScene.UhdHdr) {
                    Check(Screens.OnlyVirtual(Screens.Active()).Summary() == "3840 × 2160 · 59.94 Hz · HDR active",
                        "fractional UHD signal with active HDR");
                } else if (scene == NativeScene.Legacy) {
                    Check(Screens.OnlyVirtual(Screens.Active()).Color == "Advanced color", "legacy color indication");
                }
            }
            Check(FixtureSelect(NativeScene.QhdHdr) == 1, "native desktop cleanup");
        }

        /** @brief Invoke the production P/Invoke declarations on a Linux-only test library. */
        private static void Interop() {
            if (Environment.OSVersion.Platform != PlatformID.Unix) throw new PlatformNotSupportedException();
            Check(DeviceNode.Present(false), "native display class");
            Check(DeviceNode.Present(true), "native bus service");
            Check(DeviceNode.VirtualParent("fixture"), "native PnP parent");
            var panel = Screens.OnlyVirtual(Screens.Active());
            Check(panel.Adapter == 37 && panel.Target == 4 && panel.MonitorPath == "fixture", "native adapter");
            Check(panel.Source == Gdi && panel.Summary() == "2560 × 1440 · 119.88 Hz · HDR active", "native signal");
            var rates = Modes.Read(panel.Source);
            Check(rates.Qhd120 && rates.FourK60 && !rates.FourK120 && !rates.Full120, "native modes");
            var input = new InputCheck();
            bool connected;
            for (int index = 0; index < 4; index++)
                Check(input.Poll(out connected) == (index == 3) && connected, "native XInput");
            DesktopInterop();
            Console.WriteLine("Verified x64 marshaling with synthetic Windows native data.");
        }

        /** @brief Return only a visible, unambiguous action. */
        private static Button Find(SessionWindow form, string prefix) {
            return form.Controls.OfType<Button>().Single(b => b.Visible && b.Text.StartsWith(prefix, StringComparison.Ordinal));
        }

        /** @brief Save only a synthetic WinForms client area on a private X display. */
        private static void Capture(SessionWindow form, string name) {
            form.Refresh();
            Application.DoEvents();
            foreach (var item in form.Controls.OfType<Control>().Where(c => c.Visible)) {
                Check(form.ClientRectangle.Contains(item.Bounds), "offscreen " + item.Text);
                if (item is Label && item.Text.Length > 0)
                    Check(TextRenderer.MeasureText(item.Text, item.Font, new Size(item.Width, 300), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height <= item.Height + 1, "truncated " + item.Text);
            }
            using (var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height)) {
                using (var graphics = Graphics.FromImage(bitmap)) graphics.CopyFromScreen(form.PointToScreen(Point.Empty), Point.Empty, bitmap.Size);
                bitmap.Save("session-" + name + ".png", System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        /** @brief Inspect UI states without touching WTS, driver APIs, XInput or the host. */
        private static void Forms() {
            if (Environment.OSVersion.Platform != PlatformID.Unix) throw new PlatformNotSupportedException();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var form = new SessionWindow(true)) {
                form.Show();
                Application.DoEvents();
                var state = new SessionState { Running = true, Remote = true };
                var remote = Panel(Other, false);
                remote.Width = 2304; remote.Height = 1426; remote.Color = "SDR"; remote.Refresh = 32;
                state.Describe(new List<Output> { remote }, s => new Modes());
                form.Present(state, false);
                Check(!Find(form, "Move").Enabled && !Find(form, "Display").Enabled && !Find(form, "Xbox").Enabled, "running host protected");
                state.LauncherOpen = true;
                form.Present(state, false);
                Check(Find(form, "Show").Enabled, "restore older launcher");
                Capture(form, "update");
                state.LauncherOpen = false; state.Running = false; state.Bundled = true;
                form.Present(state, false);
                Check(Find(form, "Open Suncat").Enabled, "open included 0.2.2");
                state.Bundled = false;
                state.Verified = true; state.Running = false;
                form.Present(state, false);
                Check(!Find(form, "Move").Enabled && Find(form, "Display").Enabled && Find(form, "Xbox").Enabled, "missing both drivers");
                Capture(form, "setup");
                state.Sudo = true;
                form.Present(state, false);
                Check(Find(form, "Move").Enabled && !form.Controls.OfType<Button>().Any(b => b.Visible && b.Text.StartsWith("Display", StringComparison.Ordinal)), "RDP with SudoVDA");
                Capture(form, "handoff");
                state.Remote = false;
                form.Present(state, false);
                Check(!Find(form, "Waiting").Enabled, "unidentified session");
                state.Console = true; state.Sudo = false; state.Vdd = true; state.Bus = true;
                form.Present(state, false);
                Check(!Find(form, "Start").Enabled, "no active virtual output");
                var rates = new Modes { Full120 = true, Qhd120 = true, FourK60 = true, FourK120 = true };
                state.Describe(new List<Output> { Panel(), Panel(Other, false) }, s => rates);
                form.Present(state, false);
                var xbox = form.Controls.OfType<CheckBox>().Single();
                Check(Find(form, "Start").Enabled && xbox.Enabled && !xbox.Checked, "explicit Xbox opt-in");
                xbox.Checked = true;
                Capture(form, "console");
                state.Running = true;
                form.Present(state, true);
                Check(Find(form, "Stop").Enabled && Find(form, "Test").Enabled && !xbox.Enabled, "owns virtual host");
                Check(Find(form, "Check motion").Enabled, "motion requires a verified panel");
                Capture(form, "stream");
                using (var move = new MotionWindow(state.Panel)) {
                    move.Show();
                    Application.DoEvents();
                    Check(!MotionWindow.Place(move, "nonexistent", false), "no other screen for motion");
                    Check(move.CancelButton != null, "motion cancel");
                    Check(move.Controls.OfType<Label>().Any(l => l.Text.Contains("SDR animation")), "motion signal caveat");
                    move.Close();
                }
                form.Present(state, false);
                Check(!Find(form, "Start").Enabled && !xbox.Checked, "existing host cannot be stopped");
                form.Close();
            }
        }

        /** @brief Basic checks need only the .NET Framework and do not call Windows APIs. */
        [STAThread]
        public static void Main(string[] args) {
            Identity();
            Signals();
            Desktop();
            Controller();
            Downloads();
            for (int i = 0; i < args.Length; i++) {
                if (args[i] == "--packages") Packages(args[++i]);
                else if (args[i] == "--forms") Forms();
                else if (args[i] == "--interop") Interop();
                else throw new ArgumentException("Unsupported option");
            }
            Console.WriteLine("Passed {0} Suncat Session assertions.", count);
        }
    }
}
