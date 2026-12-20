/**
 * @file PanelTests.cs
 * @brief Offline checks for Windows path matching, delayed monitor arrival and headless recovery.
 * No driver access, browser, actual displays or user settings are needed.
 */
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;

namespace Suncat {
    /** @brief Synthetic device IDs and reports exercise the same parser and policy as the launcher. */
    internal static partial class Checks {
        private const long Adapter = 0x1234567812345678; ///< Different upper and lower words are tested.
        private const string Source = @"\\.\DISPLAY12"; ///< Current Suncat GDI source.
        private const string PanelId = "{62c4d6a5-f4c6-521b-b4c5-c628ab2c52db}"; ///< Arbitrary Sunshine device ID.
        private const string OtherId = "{f00d7ba5-8c49-527b-8185-b7b00f987007}"; ///< Unrelated display.

        /** @brief Construct a 72-byte DISPLAYCONFIG_PATH_INFO with a distinct source adapter. */
        private static byte[] RouteBytes(long adapter, uint target, uint source, bool active = true, bool available = true) {
            var path = new byte[72];
            BitConverter.GetBytes(91L).CopyTo(path, 0);
            BitConverter.GetBytes(source).CopyTo(path, 8);
            BitConverter.GetBytes(adapter).CopyTo(path, 20);
            BitConverter.GetBytes(target).CopyTo(path, 28);
            path[60] = (byte)(available ? 1 : 0);
            path[68] = (byte)(active ? 9 : 8);
            return path;
        }

        /** @brief Exercise driver response decoding and the source path lookup without P/Invoke. */
        private static void PanelPathTests() {
            var reply = new byte[12];
            BitConverter.GetBytes(Adapter).CopyTo(reply, 0);
            var target = new DisplayTarget(reply);
            Reject<InvalidDataException>(() => new DisplayTarget(null), "no target reply");
            Reject<InvalidDataException>(() => new DisplayTarget(new byte[11]), "short target reply");
            var mine = RouteBytes(Adapter, 0, 6);
            var other = RouteBytes(0x12345678L, 0, 7);
            var inactive = RouteBytes(Adapter, 0, 8, false);
            var clone = RouteBytes(Adapter, 2, 6);
            var rows = other.Concat(inactive).Concat(mine).Concat(clone).ToArray();
            Func<long, uint, string> lookup = (adapter, source) => adapter == 91 && source == 6 ? Source : "";
            Require(target.Match(rows, 1, lookup).State == PanelState.Pending, "same target on another adapter ignored");
            Require(target.Match(rows, 2, lookup).State == PanelState.Inactive, "inactive target has no GDI source");
            var active = target.Match(rows, 3, lookup);
            Require(active.State == PanelState.Active && active.Source == Source, "both adapter words and source ID");
            Require(target.Match(rows, 4, lookup).State == PanelState.Shared, "duplicated desktop rejected");
            Require(target.Match(mine.Concat(mine).ToArray(), 2, lookup).State == PanelState.Shared, "two active paths");
            Require(target.Match(rows, 5, lookup).State == PanelState.Unavailable, "count bound");
            Require(target.Match(null, 0, lookup).State == PanelState.Unavailable, "null paths");
            Require(target.Match(RouteBytes(Adapter, 0, 6, true, false), 1, lookup).State == PanelState.Pending, "disconnected target");
            BitConverter.GetBytes(1234u).CopyTo(reply, 8);
            Require(new DisplayTarget(reply).Match(mine, 1, lookup).State == PanelState.Pending, "target ID mismatch");
            Require(new DisplayTarget(reply).Match(RouteBytes(Adapter, 1234, 6), 1, lookup).Source == Source, "nonzero target");
            byte[] request = DisplayTarget.SourceRequest(Adapter, 6);
            Require(request.Length == 84 && BitConverter.ToUInt32(request, 0) == 1 &&
                BitConverter.ToUInt32(request, 4) == 84 && BitConverter.ToInt64(request, 8) == Adapter &&
                BitConverter.ToUInt32(request,16) == 6 && request.Skip(20).All(c => c == 0), "Windows source query layout");
            foreach (string bad in new[] { null, "", "DISPLAY1", @"\\.\DISPLAY", Source + "x", Source + "\n", Source + "\0" })
                Require(new PanelRoute(PanelState.Active, bad).Source.Length == 0, "canonical display names only");
            Require(new PanelRoute(PanelState.Inactive, Source).Source.Length == 0, "no source on disabled outputs");
            var pending = new PanelRoute(PanelState.Pending);
            Require(!pending.Stable(pending) && !active.Stable(pending) && active.Stable(active), "stability criteria");
            int samples = 0;
            var arrived = DisplayTarget.WaitForArrival(() => ++samples < 3 ? pending : active, CancellationToken.None);
            Require(arrived.Source == Source && samples == 4, "wait for two matching samples after delayed publication");
            var denied = new PanelRoute(PanelState.Denied);
            Require(DisplayTarget.WaitForArrival(() => denied, CancellationToken.None) == denied, "denied access stops polling");
            Reject<OperationCanceledException>(() => DisplayTarget.WaitForArrival(() => active, new CancellationToken(true)), "cancel display wait");
            Require(DisplayTarget.AccessHelp(true).Contains("Remote Desktop") && DisplayTarget.AccessHelp(false).Contains("Unlock"), "access recovery");
            Require(DisplayTarget.ForSession(pending, true).State == PanelState.Denied &&
                DisplayTarget.ForSession(pending, false) == pending && DisplayTarget.ForSession(active, true) == active,
                "distinguish a remote-only adapter without blocking an accessible panel");
            Require(PanelReport.Read(null, denied).Error.StartsWith("H01"), "access error before report parsing");
        }

        /** @brief Build a realistic display record containing escaped characters and optional EDID. */
        private static string Device(string id, string name, string gdi, long serial = -1) {
            return new JavaScriptSerializer().Serialize(new {
                device_id = id, friendly_name = name, display_name = gdi,
                edid = serial < 0 ? null : new { manufacturer_id = "SMK", product_code = "D1CE", serial_number = serial },
                info = new { primary = false, origin_point = new { x = -1280, y = 0 }, hdr_state = "Disabled",
                    resolution = new { width = 1280, height = 800 }, extra = new[] {1,2} }
            });
        }

        /** @brief Confirm that stale, ambiguous, absent and malformed monitor reports never select another screen. */
        private static void PanelTests() {
            PanelPathTests();
            const string prefix = "[2026-12-19 15:10:20.123]: Info: " + PanelReport.Marker + "\r\n  ";
            const long serial = 1442766845;
            var active = new PanelRoute(PanelState.Active, Source);
            var inactive = new PanelRoute(PanelState.Inactive);
            string renamed = Device(PanelId, "SudoMakerVDD", Source, serial);
            string noName = Device(PanelId, "", Source, serial);
            string noEdid = Device(PanelId, null, Source);
            string other = Device(OtherId, "Apollo ] \\ \" [", @"\\.\DISPLAY3", 42);
            string sameLabel = Device(OtherId, "Suncat Panel", @"\\.\DISPLAY3", 42);
            string current = prefix + "[\r\n" + other + ",\r\n" + renamed + "\r\n]";
            string off = prefix + "[" + Device(PanelId, "", "", serial) + "]";
            Require(PanelReport.Read(current, active).Id == PanelId, "renamed panel beside another virtual display");
            Require(PanelReport.Read(current + "\r\nunrelated text [and more]", active).Id == PanelId, "log content after array");
            Require(PanelReport.Read(prefix + "[" + sameLabel + "," + noName + "]", active).Id == PanelId, "trusted identity outranks a label");
            Require(PanelReport.Read(prefix + "[" + noEdid + "]", active).Id == PanelId, "exact live source without EDID");
            Require(PanelReport.Read(off, inactive).Id == PanelId, "EDID identifies disabled panel");
            Require(PanelReport.Read(off, new PanelRoute(PanelState.Unavailable)).Id == PanelId, "exact EDID when GDI unavailable");
            Require(PanelReport.Read(off, new PanelRoute(PanelState.Pending)).Error == PanelReport.Missing, "lost target");
            Require(PanelReport.Read(current, new PanelRoute(PanelState.Shared)).Error == PanelReport.Shared, "no clone fallback");
            Require(PanelReport.Read(prefix + "[" + sameLabel + "]", active).Error == PanelReport.Unmatched, "same name alone is unsafe");
            Require(PanelReport.Read(prefix + "[" + Device(PanelId, "Suncat Panel", Source, 13) + "]", active).Error == PanelReport.Conflict,
                "GDI name conflicts with EDID");
            Require(PanelReport.Read(current, new PanelRoute(PanelState.Active, @"\\.\DISPLAY4")).Error == PanelReport.Conflict,
                "stale source name");
            Require(PanelReport.Read(prefix + "[" + renamed + "," + noName + "]", active).Error == PanelReport.Conflict, "duplicate ID");
            Require(PanelReport.Read(prefix + "[" + renamed + "," + Device(OtherId, "", "", serial) + "]", active).Error == PanelReport.Conflict,
                "duplicate serial");
            Require(PanelReport.Read(current + "\n" + prefix + "[]", active).Id == null, "ignore earlier enumeration");
            Require(PanelReport.Read(current + "\nInfo: Sunshine version: example", active).Id == null, "ignore preceding launch");
            foreach (string invalid in new[] { null, "", prefix + "x", prefix + "[", prefix + "[null]", prefix + "[invalid]",
                prefix + "[{}]", current.Replace(PanelId, "invalid"), current.Replace(PanelId, Guid.Empty.ToString("B")),
                off.Replace("SMK","ABC"), off.Replace("D1CE","0000"), off.Replace("1442766845","0"),
                off.Replace("serial_number","serial"), off.Replace("1442766845","true") })
                Require(PanelReport.Read(invalid, inactive).Id == null, "malformed or conflicting report");
            int reads = 0;
            var filled = PanelReport.WaitForReport(() => {
                if (++reads == 1) throw new IOException();
                return reads == 2 ? prefix + "[" : current;
            }, () => active, CancellationToken.None);
            Require(filled.Id == PanelId && reads == 3, "pending file and partially written report");
            int launches = 0;
            string id = PanelReport.Resolve(pass => {
                launches++;
                return PanelReport.Read(pass == 0 ? prefix + "[" + other + "]" : current, active);
            }, CancellationToken.None);
            Require(id == PanelId && launches == 2, "new probe corrects an early snapshot");
            launches = 0;
            Reject<InvalidOperationException>(() => PanelReport.Resolve(pass => {
                launches++;
                return PanelReport.Read(prefix + "[]", active);
            }, CancellationToken.None), "absent display");
            Require(launches == 2, "at most one new enumeration");
            launches = 0;
            Reject<InvalidOperationException>(() => PanelReport.Resolve(pass => {
                launches++;
                return PanelReport.Read(current, new PanelRoute(PanelState.Shared));
            }, CancellationToken.None), "shared route cannot stream");
            Require(launches == 1, "do not retry conflicting evidence");
            Reject<OperationCanceledException>(() => PanelReport.Resolve(pass => filled, new CancellationToken(true)), "cancel before probe");
        }

        /** @brief A changed OS ID can update a generated file without discarding custom settings. */
        private static void PanelProfileTests(Package package) {
            HostConfig.SavePanel(package, OtherId);
            Require(File.ReadAllText(package.HeadlessConfig) == HostConfig.Headless(OtherId), "write headless profile");
            HostConfig.SavePanel(package, PanelId);
            Require(File.ReadAllText(package.HeadlessConfig) == HostConfig.Headless(PanelId), "refresh generated panel ID");
            string custom = HostConfig.Headless(PanelId) + "max_bitrate = 19000\r\n";
            File.WriteAllText(package.HeadlessConfig, custom);
            HostConfig.SavePanel(package, PanelId);
            Reject<InvalidOperationException>(() => HostConfig.SavePanel(package, OtherId), "preserve edited headless profile");
            Require(File.ReadAllText(package.HeadlessConfig) == custom, "custom profile unchanged");
            File.WriteAllText(package.HeadlessConfig, HostConfig.Defaults());
            Reject<InvalidOperationException>(() => HostConfig.SavePanel(package, PanelId), "profile missing output");
            File.WriteAllText(package.HeadlessConfig, custom + "output_name = " + OtherId);
            Reject<InvalidDataException>(() => HostConfig.SavePanel(package, PanelId), "duplicate output rejected");
        }
    }
}
