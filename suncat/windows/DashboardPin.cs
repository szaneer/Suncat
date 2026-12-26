/**
 * @file DashboardPin.cs
 * @brief Authenticate just the local Sunshine dashboard without modifying a system trust store.
 */
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Suncat {
    /** @brief Bind one window to a specific process and a single, time-valid public certificate. */
    internal sealed class DashboardPin {
        internal const string Mismatch = "Couldn’t verify this PC’s dashboard. Close it and reopen Suncat. Check the PC clock if this continues."; ///< Safe failure copy.
        private readonly byte[] expected; ///< Exact DER from the public part of this installation's pairing identity.
        private readonly DateTime first, last; ///< X.509 validity bounds in UTC.
        private readonly Func<bool> ownsPorts; ///< Original process must still own both IPv4 listeners.

        /** @brief Load one certificate only. Never open the private key or import a PFX. */
        internal DashboardPin(string pem, Func<bool> owner) {
            expected = Decode(pem);
            if (X509Certificate2.GetCertContentType(expected) != X509ContentType.Cert)
                throw new InvalidDataException(Mismatch);
            using (var certificate = new X509Certificate2(expected)) {
                if (!certificate.RawData.SequenceEqual(expected)) throw new InvalidDataException(Mismatch);
                first = certificate.NotBefore.ToUniversalTime();
                last = certificate.NotAfter.ToUniversalTime();
            }
            ownsPorts = owner;
        }

        /** @brief Reject trailing objects, chains and non-canonical base64 instead of guessing a leaf. */
        internal static byte[] Decode(string pem) {
            const string start = "-----BEGIN CERTIFICATE-----", end = "-----END CERTIFICATE-----";
            if (String.IsNullOrEmpty(pem) || pem.Length > 16384) throw new InvalidDataException(Mismatch);
            string text = pem.Trim();
            if (!text.StartsWith(start, StringComparison.Ordinal) || !text.EndsWith(end, StringComparison.Ordinal) ||
                text.Length <= start.Length + end.Length) throw new InvalidDataException(Mismatch);
            string content = text.Substring(start.Length, text.Length - start.Length - end.Length).Replace("\r", "").Replace("\n", "");
            try {
                byte[] der = Convert.FromBase64String(content);
                if (der.Length == 0 || Convert.ToBase64String(der) != content) throw new InvalidDataException(Mismatch);
                return der;
            } catch (FormatException) { throw new InvalidDataException(Mismatch); }
        }

        /** @brief No host aliases, embedded credentials, alternative ports or non-HTTPS navigations. */
        internal static bool Local(string value) {
            Uri target;
            return value != null && value.StartsWith(HostConfig.Dashboard, StringComparison.Ordinal) &&
                Uri.TryCreate(value, UriKind.Absolute, out target) && target.Scheme == Uri.UriSchemeHttps &&
                target.Host == "127.0.0.1" && target.Port == HostConfig.Port + 1 && target.UserInfo.Length == 0;
        }

        /** @brief Check a WebView request even if the runtime cached a previous decision. */
        internal bool Allows(string uri) {
            try { return Local(uri) && ValidAt(DateTime.UtcNow) && ownsPorts(); }
            catch (InvalidOperationException) { return false; }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }

        /** @brief Never suppress an expired or future certificate. */
        internal bool ValidAt(DateTime now) { return now >= first && now <= last; }

        /** @brief Require exact equality for the certificate supplied by WebView2. */
        internal bool Matches(string uri, string pem) {
            if (!Allows(uri)) return false;
            try { return expected.SequenceEqual(Decode(pem)); }
            catch (InvalidDataException) { return false; }
        }

        /** @brief An independent TLS handshake pins the leaf even when the OS would otherwise trust it. */
        internal void Handshake(Stream transport) {
            using (var ssl = new SslStream(transport, false, (sender, certificate, chain, errors) =>
                    certificate != null && (errors & SslPolicyErrors.RemoteCertificateNotAvailable) == 0 &&
                    ValidAt(DateTime.UtcNow) && expected.SequenceEqual(certificate.GetRawCertData()))) {
                ssl.AuthenticateAsClient("127.0.0.1", new X509CertificateCollection(), SslProtocols.Tls12, false);
                if (!ssl.IsEncrypted || !ssl.IsAuthenticated || !Allows(HostConfig.Dashboard))
                    throw new AuthenticationException(Mismatch);
            }
        }

        /** @brief Validate the binary and its public certificate before opening any page or auth prompt. */
        internal static DashboardPin Verify(Package paths, Func<bool> owner) {
            paths.VerifyBinary();
            string path = paths.Certificate;
            Package.CheckPath(paths.Root, path);
            try {
                if (!File.Exists(path) || new FileInfo(path).Length > 16384) throw new InvalidDataException(Mismatch);
                var pin = new DashboardPin(File.ReadAllText(path), owner);
                if (!pin.Allows(HostConfig.Dashboard)) throw new AuthenticationException(Mismatch);
                using (var client = new TcpClient(AddressFamily.InterNetwork)) {
                    client.ReceiveTimeout = client.SendTimeout = 5000;
                    client.Connect(IPAddress.Loopback, HostConfig.Port + 1);
                    pin.Handshake(client.GetStream());
                }
                return pin;
            } catch (CryptographicException) { throw new InvalidDataException(Mismatch); }
              catch (AuthenticationException) { throw new InvalidDataException(Mismatch); }
              catch (SocketException) { throw new IOException("The dashboard is offline. Reopen it from Suncat when the host is ready."); }
        }
    }
}
