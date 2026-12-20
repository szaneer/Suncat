/**
 * @file AccessWindow.cs
 * @brief Select the exact scope for optional Suncat Windows Firewall rules.
 */
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Suncat {
    /** @brief Persist only the operator's own firewall selections on the gaming PC. */
    internal sealed class Access {
        internal bool Ethernet; ///< Allow the private, wired LAN.
        internal string Deck = ""; ///< One explicitly selected tailnet address, if any.

        /** @brief Load local preferences as a UI hint. The rules are managed by Windows. */
        internal static Access Read(Package package) {
            var access = new Access();
            string file = Path.Combine(package.Root, "network.txt");
            if (File.Exists(file)) {
                Package.CheckPath(package.Root, file);
                string[] lines = File.ReadAllLines(file);
                if (lines.Length >= 1) access.Ethernet = lines[0] == "LAN";
                if (lines.Length >= 2 && HostConfig.Address(lines[1], true)) access.Deck = lines[1];
            }
            return access;
        }

        /** @brief Record the selections after Windows has applied the rule set. */
        internal void Write(Package package) {
            string file = Path.Combine(package.Root, "network.txt");
            Package.CheckPath(package.Root, file);
            Package.Atomic(file, Package.Utf8.GetBytes((Ethernet ? "LAN" : "OFF") + "\r\n" + Deck));
        }

        /** @brief Compact, human-readable preview of the chosen policy. */
        internal string Summary {
            get {
                if (Ethernet && Deck.Length > 0) return "Private Ethernet and one Tailscale device";
                if (Ethernet) return "Private Ethernet · local subnet only";
                if (Deck.Length > 0) return "One Tailscale device · " + Deck;
                return "No Suncat firewall rules selected";
            }
        }
    }

    /** @brief Collect optional local or remote access without requesting credentials. */
    internal sealed class AccessWindow : Surface {
        private readonly CheckBox lan, peer; ///< Independent opt-ins.
        private readonly TextBox address; ///< Narrow tailnet rule destination.
        private readonly Label error; ///< Inline validation.
        internal Access Selected; ///< Committed only when the user chooses to continue.

        /** @brief Describe scope and consequences before invoking the Windows elevation prompt. */
        internal AccessWindow(Access current, bool installed) : base(494, 502, "Suncat · Network access") {
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            Caption("Network access", 26, 22, 444, 42, 26, Ink, true);
            Caption("Only the streaming ports are included. The dashboard stays on this PC. These choices replace Suncat’s own firewall rules.", 27, 70, 440, 60, 14, Muted);
            lan = Toggle("Home network", 29, 136, 428);
            lan.Checked = current.Ethernet;
            Caption("Local subnet on a private Ethernet connection.", 70, 168, 394, 36, 14, Muted);
            peer = Toggle("One device over Tailscale", 29, 213, 428);
            peer.Checked = current.Deck.Length > 0;
            Caption("Enter the Tailscale IPv4 address assigned to the Deck.", 70, 247, 389, 42, 14, Muted);
            address = new TextBox { Bounds = new Rectangle(73, 292, 378, 30), Font = Face(17, false),
                BackColor = Raised, ForeColor = Ink, AccessibleName = "Steam Deck Tailscale IPv4", BorderStyle = BorderStyle.FixedSingle,
                MaxLength = 15, Text = current.Deck, Enabled = peer.Checked };
            Controls.Add(address);
            peer.CheckedChanged += delegate { address.Enabled = peer.Checked; if (address.Enabled) address.Focus(); };
            error = Caption("Clear both choices to remove these rules. Windows will ask for administrator approval when you apply changes.", 28, 348, 440, 70, 14, Muted);
            CancelButton = ActionButton("Cancel", 23, 426, 160, 49, delegate { DialogResult = DialogResult.Cancel; });
            AcceptButton = ActionButton(installed ? "Apply changes" : "Use these settings", 193, 426, 275, 49, Submit, true);
            ResumeLayout();
        }

        /** @brief Validate the dedicated Tailscale IPv4 and return explicit selections. */
        private void Submit(object sender, EventArgs args) {
            string ip = address.Text.Trim();
            if (peer.Checked && !HostConfig.Address(ip, true)) {
                error.ForeColor = Warn;
                error.Text = "Use the Deck’s Tailscale IPv4 in the range 100.64.0.0 to 100.127.255.255.";
                address.Focus();
                return;
            }
            Selected = new Access { Ethernet = lan.Checked, Deck = peer.Checked ? ip : "" };
            DialogResult = DialogResult.OK;
        }
    }
}
