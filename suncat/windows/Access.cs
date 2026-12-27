/**
 * @file Access.cs
 * @brief Store the local host access choices and format verified dashboard hints.
 */
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Suncat {
    /** @brief Persist only the operator's firewall selections on the gaming PC. */
    internal sealed class Access {
        internal bool Ethernet; ///< Allow the private, wired LAN.
        internal string Deck = "", Second = ""; ///< One or two explicitly selected Tailscale client addresses.
        internal string WireTunnel = "", WireLocal = "", WirePeer = ""; ///< One active WireGuard interface and peer.
        internal bool Wire { get { return VpnStatus.ValidWire(WireTunnel, WireLocal, WirePeer); } } ///< Complete tunnel.
        internal bool Any { get { return Ethernet || Deck.Length != 0 || Wire; } } ///< Request any inbound rules.

        /** @brief Read both the original two-line format and the optional WireGuard selection. */
        internal static Access Read(Package package) {
            var access = new Access();
            string file = Path.Combine(package.Root, "network.txt");
            if (File.Exists(file)) {
                Package.CheckPath(package.Root, file);
                if (new FileInfo(file).Length > 1024) return access;
                string[] lines = File.ReadAllLines(file);
                if (lines.Length >= 1) access.Ethernet = lines[0] == "LAN";
                if (lines.Length >= 2 && HostConfig.Address(lines[1], true)) access.Deck = lines[1];
                if (lines.Length >= 6 && access.Deck.Length > 0 && HostConfig.Address(lines[5], true) && lines[5] != access.Deck)
                    access.Second = lines[5];
                if (lines.Length >= 5 && VpnStatus.ValidWire(lines[2], lines[3], lines[4])) {
                    access.WireTunnel = lines[2]; access.WireLocal = lines[3]; access.WirePeer = lines[4];
                }
            }
            return access;
        }

        /** @brief Remember only the choices that Windows just applied, never the discovered device list. */
        internal void Write(Package package) {
            string file = Path.Combine(package.Root, "network.txt");
            Package.CheckPath(package.Root, file);
            string saved = (Ethernet ? "LAN" : "OFF") + "\r\n" + Deck;
            if (Wire || Second.Length > 0) saved += "\r\n" + WireTunnel + "\r\n" + WireLocal + "\r\n" + WirePeer;
            if (Second.Length > 0) saved += "\r\n" + Second;
            Package.Atomic(file, Package.Utf8.GetBytes(saved));
        }

        /** @brief Compact preview of the separate network choices. */
        internal string Summary {
            get {
                var labels = new List<string>();
                if (Ethernet) labels.Add("Private Ethernet");
                if (Deck.Length > 0) labels.Add(Second.Length > 0 ? "Tailscale (2 devices)" : "Tailscale");
                if (Wire) labels.Add("WireGuard");
                return Any ? String.Join("  ·  ", labels) : "No Suncat firewall rules selected";
            }
        }

        /** @brief Only trusted host address hints go into authenticated HTML. Never emit aliases or peer identities. */
        internal string Meta(VpnStatus live) {
            string result = "";
            bool tail = Deck.Length != 0 && HostConfig.Address(live.TailIp, true);
            bool wire = Wire && live.Tunnels.Any(t => t.Name == WireTunnel && t.Ip == WireLocal);
            if (tail) result += "<meta name=\"suncat-tail\" content=\"" + live.TailIp + "\">";
            if (wire) result += "<meta name=\"suncat-wire\" content=\"" + WireLocal + "\">";
            if (!Ethernet && (tail || wire))
                result += "<meta name=\"suncat-route\" content=\"" + (tail ? "tail" : "wire") + "\">";
            return result;
        }

        /** @brief A detected direct route is an address hint, never proof or approval of inbound access. */
        internal string PairingHints(VpnStatus live) {
            string hints = Ethernet ? "" : "<meta name=\"suncat-home\" content=\"off\">";
            if (Deck.Length == 0 && HostConfig.Address(live.TailIp, true))
                hints += "<meta name=\"suncat-detected-tail\" content=\"" + live.TailIp + "\">";
            return hints;
        }

        /** @brief Offer a host address only for an opted-in scope and a matching active adapter. */
        internal string Address(string lan, VpnStatus live) {
            if (Ethernet && HostConfig.ValidateLan(lan)) return lan;
            if (Deck.Length != 0 && HostConfig.Address(live.TailIp, true)) return live.TailIp;
            if (Wire && live.Tunnels.Any(t => t.Name == WireTunnel && t.Ip == WireLocal)) return WireLocal;
            return "";
        }
    }
}
