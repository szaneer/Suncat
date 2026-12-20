/**
 * @file PanelReport.cs
 * @brief Match a fresh Sunshine display enumeration to the live Suncat panel.
 * @see https://github.com/SudoMaker/SudoVDA/blob/a4b09fa2aa731a964d0cb5d139cb1e6240e4da12/Virtual%20Display%20Driver%20(HDR)/SudoVDA/edid.h
 */
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;

namespace Suncat {
    /** @brief A verified Sunshine ID or an actionable, privacy-preserving startup failure. */
    internal sealed class PanelReport {
        internal const string Marker = "Currently available display devices:"; ///< Sunshine's enumeration header.
        internal readonly string Id; ///< Canonical Sunshine device GUID, never the driver's container ID.
        internal readonly string Error; ///< An error code and recovery action without local identifiers.
        internal readonly bool Incomplete; ///< True only while waiting for a complete enumeration.
        internal const string Missing = "H02 · Windows has not registered the panel. Retry or turn off Headless mode to use your current screen.";
        internal const string Shared = "H03 · The panel shares a screen. Choose Extend in Windows Display settings, then retry.";
        internal const string Unreadable = "H04 · Sunshine did not report its displays. Retry from the PC’s main desktop with Headless mode off.";
        internal const string Unmatched = "H05 · No unique panel match. Keep your connection open and try again with Headless mode off.";
        internal const string Conflict = "H06 · Display identities changed or overlapped. Check Windows Display settings and retry.";

        /** @brief Record one result without retaining any monitor names, paths or raw log data. */
        private PanelReport(string error, string id = null, bool incomplete = false) {
            Error = error;
            Id = id;
            Incomplete = incomplete;
        }

        /** @brief Give a newly started Sunshine process time to flush one complete report. */
        internal static PanelReport WaitForReport(Func<string> read, Func<PanelRoute> inspect, CancellationToken token) {
            PanelReport report = null;
            for (int sample = 0; sample < 9; sample++) {
                token.ThrowIfCancellationRequested();
                string log = null;
                try { log = read(); }
                catch (IOException) { /* The new probe may not have opened its log yet. */ }
                report = Read(log, inspect());
                if (!report.Incomplete || sample == 8) break;
                if (token.WaitHandle.WaitOne(150)) token.ThrowIfCancellationRequested();
            }
            return report;
        }

        /** @brief Re-enumerate with one fresh, local-only host after a slow arrival. Never
         * silently retry a clone, an access restriction or an identity conflict.
         */
        internal static string Resolve(Func<int, PanelReport> probe, CancellationToken token) {
            token.ThrowIfCancellationRequested();
            var result = probe(0);
            if (result.Error == Unmatched || result.Error == Missing || result.Error == Unreadable) {
                token.ThrowIfCancellationRequested();
                result = probe(1);
            }
            token.ThrowIfCancellationRequested();
            if (result.Id == null) throw new InvalidOperationException(result.Error);
            return result.Id;
        }

        /** @brief Isolate just the latest JSON array, ignoring brackets in strings and later log lines. */
        internal static string Extract(string log) {
            if (String.IsNullOrEmpty(log)) return null;
            int start = log.LastIndexOf(Marker, StringComparison.Ordinal);
            if (start < 0 || start < log.LastIndexOf("Info: Sunshine version:", StringComparison.Ordinal)) return null;
            start += Marker.Length;
            while (start < log.Length && Char.IsWhiteSpace(log[start])) start++;
            if (start >= log.Length || log[start] != '[') return null;
            int depth = 0;
            bool quoted = false;
            for (int index = start; index < log.Length && index - start < 524288; index++) {
                char value = log[index];
                if (quoted && value == '\\') { index++; continue; }
                if (value == '"') quoted = !quoted;
                if (quoted) continue;
                if (value == '[') depth++;
                if (value == ']' && --depth == 0) return log.Substring(start, index - start + 1);
            }
            return null;
        }

        /** @brief SudoVDA writes MonitorGuid.Data1 as a little-endian EDID serial number.
         * Driver hardware identity can be present even when Windows omits the friendly name.
         */
        internal static bool Ours(IDictionary<string, object> edid) {
            object manufacturer, product, serial;
            if (edid == null || !edid.TryGetValue("manufacturer_id", out manufacturer) ||
                !edid.TryGetValue("product_code", out product) || !edid.TryGetValue("serial_number", out serial))
                return false;
            return String.Equals(manufacturer as string, "SMK", StringComparison.OrdinalIgnoreCase) &&
                String.Equals(product as string, "D1CE", StringComparison.OrdinalIgnoreCase) &&
                (serial is int || serial is long || serial is uint) &&
                Convert.ToInt64(serial) == BitConverter.ToUInt32(DisplayLease.DisplayId.ToByteArray(), 0);
        }

        /** @brief A display label alone is insufficient. Require an exact EDID or exclusive active path.
         * Reject contradictory evidence, duplicate identifiers and cloned desktop sources.
         */
        internal static PanelReport Read(string log, PanelRoute route) {
            if (route.State == PanelState.Denied) return new PanelReport(DisplayTarget.AccessHelp());
            if (route.State == PanelState.Shared) return new PanelReport(Shared);
            if (route.State == PanelState.Pending) return new PanelReport(Missing);
            string block = Extract(log);
            if (block == null) return new PanelReport(Unreadable, null, true);
            object[] devices;
            try {
                devices = new JavaScriptSerializer { MaxJsonLength = 524288, RecursionLimit = 20 }
                    .DeserializeObject(block) as object[];
            } catch (ArgumentException) { return new PanelReport(Unreadable); }
              catch (InvalidOperationException) { return new PanelReport(Unreadable); }
            if (devices == null || devices.Length > 256) return new PanelReport(Unreadable);
            var seen = new HashSet<Guid>();
            string result = null;
            foreach (object item in devices) {
                var record = item as IDictionary<string, object>;
                object rawId, rawName, rawEdid;
                Guid id;
                if (record == null || !record.TryGetValue("device_id", out rawId) ||
                    !Guid.TryParseExact(rawId as string, "B", out id) || id == Guid.Empty)
                    return new PanelReport(Unreadable);
                if (!seen.Add(id)) return new PanelReport(Conflict);
                record.TryGetValue("display_name", out rawName);
                record.TryGetValue("edid", out rawEdid);
                string source = rawName as string;
                bool sameSource = route.Source.Length > 0 && String.Equals(route.Source, source, StringComparison.OrdinalIgnoreCase);
                bool ourEdid = Ours(rawEdid as IDictionary<string, object>);
                if (!ourEdid && !sameSource) continue;
                if (result != null || (sameSource && rawEdid != null && !ourEdid) ||
                    (ourEdid && route.Source.Length > 0 && !String.IsNullOrEmpty(source) && !sameSource))
                    return new PanelReport(Conflict);
                result = id.ToString("B");
            }
            return result == null ? new PanelReport(Unmatched) : new PanelReport(null, result);
        }
    }
}
