/**
 * @file RouteCheck.cs
 * @brief A foreground, single-device Tailscale path check. Only aggregate round trips leave the parser.
 */
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace Suncat {
    /** @brief Eight ordinary Tailscale discovery pings to the device selected from this account. */
    internal static class RouteCheck {
        private const int Warm = 3, Count = 5; ///< Discard initial relay negotiation.
        private static readonly Regex Reply = new Regex(
            @"\Apong from [^()\r\n]{1,253} \(([0-9.]{7,15})(?:, [0-9]{1,5})?\) via (\S{1,150}) in ([0-9]{1,5}(?:\.[0-9]{1,6})?)(ms|s|µs|us|ns)\z",
            RegexOptions.CultureInvariant); ///< Tailscale's public CLI output format.

        /** @brief Only a literal peer may be added to fixed, time-bounded command arguments. */
        internal static string Arguments(string ip) {
            if (!HostConfig.Address(ip, true)) throw new ArgumentException("Select an online Tailscale device.");
            return "ping --until-direct=false --c " + (Warm + Count).ToString(CultureInfo.InvariantCulture) + " --timeout=2s " + ip;
        }

        /** @brief Distinguish a direct socket address from known relays without displaying endpoints. */
        private static string Route(string via) {
            if (via.StartsWith("DERP(", StringComparison.Ordinal) && via.EndsWith(")", StringComparison.Ordinal)) return "DERP relay";
            if (via.StartsWith("peer-relay(", StringComparison.Ordinal) && via.EndsWith(")", StringComparison.Ordinal)) return "Peer relay";
            int split = via.LastIndexOf(':');
            ushort port;
            IPAddress address;
            if (split <= 0 || !UInt16.TryParse(via.Substring(split + 1), NumberStyles.None, CultureInfo.InvariantCulture, out port) || port == 0)
                return "Unknown path";
            string host = via.Substring(0, split);
            bool ipv6 = host.Length >= 4 && host[0] == '[' && host[host.Length - 1] == ']';
            if (ipv6) host = host.Substring(1, host.Length - 2);
            if (!IPAddress.TryParse(host, out address)) return "Unknown path";
            if (ipv6 ? address.AddressFamily != AddressFamily.InterNetworkV6 :
                address.AddressFamily != AddressFamily.InterNetwork || address.ToString() != host) return "Unknown path";
            return "Direct";
        }

        /** @brief Skip warm-up, count timeouts and decline signed, wrong-device or incomplete measurements. */
        internal static string Summary(string raw, string ip) {
            if (!HostConfig.Address(ip, true) || String.IsNullOrEmpty(raw) || raw.Length > 16384)
                throw new InvalidDataException("No route result. Check the device and try again.");
            var times = new List<double>();
            var paths = new HashSet<string>();
            int seen = 0;
            using (var lines = new StringReader(raw)) {
                string line;
                while ((line = lines.ReadLine()) != null) {
                    if (line == "ping \"" + ip + "\" timed out") { seen++; continue; }
                    if (line.Length > 640) continue;
                    Match reply = Reply.Match(line);
                    if (!reply.Success || reply.Groups[1].Value != ip) continue;
                    if (++seen <= Warm) continue;
                    double delay = Double.Parse(reply.Groups[3].Value, CultureInfo.InvariantCulture);
                    switch (reply.Groups[4].Value) {
                        case "s": delay *= 1000; break;
                        case "µs": case "us": delay *= 0.001; break;
                        case "ns": delay *= 0.000001; break;
                    }
                    if (delay > 10000) throw new InvalidDataException("Unexpected Tailscale response.");
                    times.Add(delay);
                    paths.Add(Route(reply.Groups[2].Value));
                }
            }
            if (seen != Warm + Count || times.Count < 3)
                throw new InvalidDataException("Not enough replies. Check the Deck, its network and Tailscale permissions.");
            string path = paths.Count == 1 ? paths.Single() : "Mixed path";
            times.Sort();
            double median = (times[times.Count / 2] + times[(times.Count - 1) / 2]) / 2;
            return String.Format(CultureInfo.CurrentCulture, "{0}   ·   {1:0.#} ms median   ·   {2:0.#} ms peak   ·   {3}/{4} replies.\r\n",
                path, median, times.Last(), times.Count, Count) +
                (path == "Direct" ? "Network round trip only. Test again while playing." :
                    "Try wired networking and check Tailscale on both ends.");
        }
    }
}
