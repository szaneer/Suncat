/**
 * @file Firewall.cs
 * @brief Optional Windows Defender Firewall rules scoped to the exact Sunshine program.
 */
using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

namespace Suncat {
    /** @brief Keep network policy changes independent of the streaming process. */
    internal static class Firewall {
        /** @brief Emit a literal for a Windows path. Restrict quote-like punctuation PowerShell recognizes. */
        private static string Literal(string value) {
            if (String.IsNullOrWhiteSpace(value) || value.IndexOfAny(new char[] {
                '\r','\n','\0','"','\u2018','\u2019','\u201a','\u201b','\u201c','\u201d','\u201e','\u201f'
            }) >= 0) throw new ArgumentException("Unexpected characters in the Suncat installation path.");
            return "'" + value.Replace("'", "''") + "'";
        }

        /** @brief Generate the entire reviewable rule set from a known path and optional single Tailscale IPv4.
         * No command, host name, port range or script is accepted from the network.
         */
        internal static string Rules(string executable, string userSid, bool lan, string tailnet) {
            if (!Regex.IsMatch(userSid, @"\AS-1-[0-9]+(?:-[0-9]+)+\z"))
                throw new ArgumentException("Cannot identify the Windows account.");
            if (!String.IsNullOrEmpty(tailnet) && !HostConfig.Address(tailnet, true))
                throw new ArgumentException("Use your Deck's exact Tailscale IPv4 address, starting with 100.64 through 100.127.");
            var script = new StringBuilder();
            script.Append("$ErrorActionPreference='Stop'; ");
            script.Append("Import-Module ($PSHOME+'\\Modules\\NetSecurity\\NetSecurity.psd1') -Force; ");
            script.Append("$program=" + Literal(executable) + "; ");
            string stem = "Suncat-" + userSid + "-";
            if (!String.IsNullOrEmpty(tailnet)) {
                // Reject an absent interface before disturbing the previous rules.
                script.Append("Import-Module ($PSHOME+'\\Modules\\NetTCPIP\\NetTCPIP.psd1') -Force; ");
                script.Append("if(-not (Get-NetIPInterface -InterfaceAlias 'Tailscale' -AddressFamily IPv4)) { throw 'Tailscale unavailable' }; ");
            }
            script.Append("function Remove-SuncatStreamingRules { ");
            foreach (string kind in new string[] { "LAN-TCP", "LAN-UDP", "Deck-TCP", "Deck-UDP" }) {
                string name = Literal(stem + kind);
                script.Append("Get-NetFirewallRule -Name " + name + " -ErrorAction SilentlyContinue | Remove-NetFirewallRule; ");
            }
            script.Append("}; Remove-SuncatStreamingRules; ");
            if (!lan && String.IsNullOrEmpty(tailnet)) return script.ToString();
            script.Append("try { ");
            if (lan) Add(script, stem, "LAN", "-Profile Private -InterfaceType Wired -RemoteAddress LocalSubnet");
            if (!String.IsNullOrEmpty(tailnet)) {
                Add(script, stem, "Deck", "-Profile Any -InterfaceAlias 'Tailscale' -RemoteAddress " + Literal(tailnet));
            }
            script.Append("} catch { Remove-SuncatStreamingRules; throw }");
            return script.ToString();
        }

        /** @brief Open precisely the GameStream endpoints. The web dashboard has no inbound rule. */
        private static void Add(StringBuilder ps, string stem, string kind, string scope) {
            foreach (string protocol in new string[] { "TCP", "UDP" }) {
                string ports = protocol == "TCP" ? "48184,48189,48210" : "48198,48199,48200";
                ps.Append("New-NetFirewallRule -Name " + Literal(stem + kind + "-" + protocol));
                ps.Append(" -DisplayName 'Suncat " + kind + " " + protocol + "' -Group 'Suncat'");
                ps.Append(" -Direction Inbound -Action Allow -Program $program -Enabled True ");
                ps.Append(scope + " -Protocol " + protocol + " -LocalPort " + ports + " | Out-Null; ");
            }
        }

        /** @brief Request elevation only for the fixed firewall commands, never for the host or launcher. */
        internal static void Apply(Package package, bool lan, string tailnet) {
            if (lan || !String.IsNullOrEmpty(tailnet)) package.VerifyBinary();
            string script;
            using (var account = WindowsIdentity.GetCurrent())
                script = Rules(package.Exe, account.User.Value, lan, tailnet);
            var ps = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            var info = new ProcessStartInfo(ps, "-NoLogo -NoProfile -NonInteractive -Command \"" + script + "\"") {
                UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.SystemDirectory
            };
            using (Process process = Process.Start(info)) {
                if (process == null) throw new InvalidOperationException("Windows did not start firewall setup.");
                process.WaitForExit();
                if (process.ExitCode != 0)
                    throw new InvalidOperationException("Firewall update failed. Check the Tailscale adapter and the Suncat rules in Windows Defender Firewall before retrying.");
            }
        }
    }
}
