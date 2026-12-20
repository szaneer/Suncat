/**
 * @file HostConfig.cs
 * @brief Minimal native configuration and conservative readiness checks for a portable host.
 */
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Suncat {
    /** @brief Keep access policy and headless settings separate from the user's existing Apollo host. */
    internal static class HostConfig {
        internal const string Dashboard = "https://127.0.0.1:48190/"; ///< Only the dashboard on this PC.
        internal const string Monitor = "Suncat Panel"; ///< EDID name, limited to 13 ASCII characters.
        internal const int Port = 48189; ///< Separate GameStream base port for side-by-side use.

        /** @brief Sunshine reuses this command line on a native restart, including after an advanced save. */
        internal static string LaunchArguments(bool probe, bool headless) {
            const string security = "port=48189 address_family=ipv4 origin_web_ui_allowed=pc upnp=disabled " +
                "lan_encryption_mode=2 wan_encryption_mode=2 install_steam_audio_drivers=disabled";
            if (probe) return security + " bind_address=127.0.0.1 system_tray=disabled dd_configuration_option=disabled";
            return (headless ? "\"config\\headless.conf\" " : "") + security;
        }

        /** @brief Default to the native encoder probe and a single low-latency NVENC pass. */
        internal static string Defaults() {
            return String.Join("\r\n", new string[] {
                "sunshine_name = Suncat",
                "port = 48189",
                "origin_web_ui_allowed = pc",
                "address_family = ipv4",
                "upnp = disabled",
                "lan_encryption_mode = 2",
                "wan_encryption_mode = 2",
                "install_steam_audio_drivers = disabled",
                "nvenc_preset = 1",
                "nvenc_twopass = disabled",
                "dd_configuration_option = disabled",
                ""
            });
        }

        /** @brief Only a native display identifier may be interpolated into a headless profile. */
        internal static string Headless(string id) {
            Guid guid;
            if (!Guid.TryParseExact(id, "B", out guid) || guid == Guid.Empty)
                throw new ArgumentException("The virtual display did not report a valid identifier.");
            return Defaults().Replace("dd_configuration_option = disabled", String.Join("\r\n", new string[] {
                "output_name = " + guid.ToString("B"),
                "dd_configuration_option = ensure_primary",
                "dd_resolution_option = auto",
                "dd_refresh_rate_option = auto",
                "dd_hdr_option = auto",
                "dd_config_revert_on_disconnect = enabled",
                "dd_config_revert_delay = 3000"
            }));
        }

        /** @brief Read only enough of a host log for startup and display identification. */
        internal static string ReadShared(string file, int maxBytes = 2097152) {
            using (FileStream input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader reader = new StreamReader(input, Package.Utf8, true)) {
                char[] buffer = new char[(int)Math.Min(input.Length, maxBytes)];
                return new String(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length));
            }
        }

        /** @brief Check only the presence of complete credentials written by Sunshine's own setup page. */
        internal static bool HasAccount(string state) {
            try {
                if (!File.Exists(state)) return false;
                var json = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(ReadShared(state));
                if (json == null) return false;
                return new string[] { "username", "password", "salt" }
                    .All(k => json.ContainsKey(k) && !String.IsNullOrEmpty(json[k] as string));
            } catch (IOException) { return false; }
              catch (ArgumentException) { return false; }
              catch (InvalidOperationException) { return false; }
        }

        /** @brief Read the latest native display probe. Never guess or substitute a physical monitor. */
        internal static string FindMonitor(string log) {
            const string marker = "Currently available display devices:";
            int index = log.LastIndexOf(marker, StringComparison.Ordinal);
            if (index < 0) return null;
            string data = log.Substring(index + marker.Length).TrimStart(new char[0]);
            var next = Regex.Match(data, @"\r?\n\[\d{4}-\d\d-\d\d ");
            if (next.Success) data = data.Substring(0, next.Index);
            if (!data.TrimEnd(new char[0]).EndsWith("]", StringComparison.Ordinal)) return null;
            try {
                var records = new JavaScriptSerializer().Deserialize<Dictionary<string, object>[]>(data);
                string result = null;
                if (records == null) return null;
                foreach (var record in records) {
                    if (record == null || !record.ContainsKey("friendly_name") || !record.ContainsKey("device_id")) continue;
                    string name = record["friendly_name"] as string;
                    if (name == null || !String.Equals(name.Trim(), Monitor, StringComparison.Ordinal)) continue;
                    Guid id;
                    if (result != null || !Guid.TryParseExact(record["device_id"] as string, "B", out id)
                        || id == Guid.Empty) return null;
                    result = id.ToString("B");
                }
                return result;
            } catch (ArgumentException) { return null; }
              catch (InvalidOperationException) { return null; }
        }

        /** @brief Reject incompatible advanced settings instead of silently broadening network access. */
        internal static void CheckProfile(string path) {
            var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in File.ReadAllLines(path)) {
                string[] pair = line.Split(new char[] { '#' }, 2)[0].Split(new char[] { '=' }, 2);
                if (pair.Length < 2) continue;
                string key = pair[0].Trim();
                if (options.ContainsKey(key)) throw new InvalidDataException("Duplicate option in " + Path.GetFileName(path));
                options[key] = pair[1].Trim();
            }
            var expected = new Dictionary<string, string> {
                { "port", "48189" }, { "origin_web_ui_allowed", "pc" },
                { "lan_encryption_mode", "2" }, { "wan_encryption_mode", "2" }
            };
            foreach (var entry in expected) {
                string configured;
                if (!options.TryGetValue(entry.Key, out configured) || configured != entry.Value)
                    throw new InvalidDataException("Restore " + entry.Key + " = " + entry.Value + " in " + Path.GetFileName(path) + " first.");
            }
            // Previous native saves can omit safe defaults. Command-line overrides still apply.
            foreach (var entry in new Dictionary<string, string> {
                { "upnp", "disabled" }, { "address_family", "ipv4" }, { "install_steam_audio_drivers", "disabled" }
            }) {
                string configured;
                if (options.TryGetValue(entry.Key, out configured) && configured != entry.Value)
                    throw new InvalidDataException("Restore " + entry.Key + " = " + entry.Value + " in " + Path.GetFileName(path) + " first.");
            }
            foreach (string key in new string[] { "credentials_file", "file_state", "log_path", "bind_address", "csrf_allowed_origins" })
                if (options.ContainsKey(key) && !String.IsNullOrEmpty(options[key]))
                    throw new InvalidDataException("Remove the custom " + key + " from " + Path.GetFileName(path) + " for managed startup.");
        }

        /** @brief Recognize a canonical IPv4 string, never markup, a partial address or a DNS name. */
        internal static bool Address(string value, bool tailnet) {
            IPAddress address;
            if (!IPAddress.TryParse(value, out address) || address.AddressFamily != AddressFamily.InterNetwork ||
                address.ToString() != value) return false;
            byte[] ip = address.GetAddressBytes();
            if (tailnet) return ip[0] == 100 && ip[1] >= 64 && ip[1] <= 127;
            return ip[0] == 10 || (ip[0] == 172 && ip[1] >= 16 && ip[1] <= 31)
                || (ip[0] == 192 && ip[1] == 168);
        }

        /** @brief Allow only private IPv4 addresses in local address hints. */
        internal static bool ValidateLan(string address) { return Address(address, false); }

        /** @brief Pick an active Ethernet adapter with a gateway, falling back to wireless LAN. */
        internal static string Lan() {
            try {
                var adapters = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                        !n.Description.StartsWith("WireGuard Tunnel", StringComparison.OrdinalIgnoreCase) &&
                        !String.Equals(n.Name, "Tailscale", StringComparison.OrdinalIgnoreCase) &&
                        (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                        n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet || n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211))
                    .OrderBy(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? 1 : 0);
                foreach (var adapter in adapters) {
                    var info = adapter.GetIPProperties();
                    if (!info.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork)) continue;
                    foreach (var ip in info.UnicastAddresses)
                        if (ValidateLan(ip.Address.ToString())) return ip.Address.ToString();
                }
            } catch (NetworkInformationException) { }
            return "";
        }

        /** @brief Check the documented local TCP and UDP ports without probing other network devices. */
        internal static void CheckPorts() {
            var network = IPGlobalProperties.GetIPGlobalProperties();
            if (network.GetActiveTcpListeners().Any(p => new int[] { 48184, 48189, 48190, 48210 }.Contains(p.Port))
                || network.GetActiveUdpListeners().Any(p => new int[] { 48198, 48199, 48200 }.Contains(p.Port)))
                throw new InvalidOperationException("Another app is using a Suncat port. Close the other host and try again.");
        }
    }
}
