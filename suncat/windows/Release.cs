/**
 * @file Release.cs
 * @brief Strict, signed update records. A release can name only a version, size, hash and source commit.
 */
using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Suncat {
    /** @brief One immutable Windows launcher, authorized by the project's offline release signature. */
    internal sealed class Release {
        internal const string Channel = "https://raw.githubusercontent.com/szaneer/Suncat/suncat-releases/windows-x64/"; ///< No configurable origin.
        internal const string Latest = Channel + "stable.txt"; ///< Bounded, signed metadata.
        internal const int Limit = 2048; ///< Never buffer an unbounded remote manifest.
        internal const int MaxSize = 16777216; ///< Maximum launcher size in bytes.
        private const string Product = "suncat-windows-x64-v1"; ///< Separate signature domain for this specific format.
        private const string Parts = @"(?:0|[1-9][0-9]{0,4})(?:\.(?:0|[1-9][0-9]{0,4})){2}"; ///< Canonical semver core.
        internal static readonly Version Running = new Version(Program.Release); ///< This process, independent of file name.
        internal readonly Version Number; ///< Only strictly newer builds can be downloaded.
        internal readonly int Size; ///< Exact byte count.
        internal readonly string Sha256, Source; ///< Binds the bytes and source commit.
        private readonly byte[] record; ///< Exact signed bytes, reverified at launch.
        internal string Url { get { return Channel + Number + "/Suncat.exe"; } } ///< Never trust a URI from metadata.
        internal byte[] Record { get { return (byte[])record.Clone(); } } ///< No mutable reference escapes.

        /** @brief Construct only after signature and canonical encoding checks. */
        private Release(Version version, int length, string sha, string commit, byte[] signed) {
            Number = version;
            Size = length;
            Sha256 = sha;
            Source = commit;
            record = (byte[])signed.Clone();
        }

        /** @brief Only this build's embedded RSA public modulus is used by the production launcher. */
        internal static byte[] PublicKey() {
            using (var file = Assembly.GetExecutingAssembly().GetManifestResourceStream("update-key.txt"))
            using (var reader = new StreamReader(file, Encoding.ASCII))
                return Convert.FromBase64String(reader.ReadToEnd().Trim());
        }

        /** @brief Only the stable pointer and fixed versioned launcher paths qualify as release downloads. */
        internal static bool Allowed(string value) {
            return value == Latest || (value != null && value.StartsWith(Channel, StringComparison.Ordinal) &&
                Regex.IsMatch(value.Substring(Channel.Length), @"\A" + Parts + @"/Suncat\.exe\z", RegexOptions.CultureInvariant));
        }

        /** @brief Validate ASCII, length, version, SHA-256, Git object name and RSA-3072/SHA-256 signature. */
        internal static Release Verify(byte[] data, byte[] modulus) {
            const string message = "Suncat couldn’t verify the release signature. Your installed version is unchanged.";
            if (data == null || data.Length > Limit || modulus == null || modulus.Length != 384)
                throw new InvalidDataException(message);
            foreach (byte b in data) if (b != 10 && (b < 32 || b > 126)) throw new InvalidDataException(message);
            string[] line = Encoding.ASCII.GetString(data).Split(new char[] { '\n' });
            int size;
            Version version;
            if (line.Length != 7 || line[0] != Product || !Regex.IsMatch(line[1], @"\A" + Parts + @"\z") ||
                !Version.TryParse(line[1], out version) || version.Major > 65534 || version.Minor > 65534 || version.Build > 65534 ||
                !Int32.TryParse(line[2], NumberStyles.None, CultureInfo.InvariantCulture, out size) || size <= 0 || size > MaxSize ||
                line[2] != size.ToString(CultureInfo.InvariantCulture) || !Regex.IsMatch(line[3], @"\A[0-9a-f]{64}\z") ||
                !Regex.IsMatch(line[4], @"\A[0-9a-f]{40}\z") || !Regex.IsMatch(line[5], @"\A[A-Za-z0-9+/]{512}\z") || line[6] != "")
                throw new InvalidDataException(message);
            byte[] signature = Convert.FromBase64String(line[5]);
            try {
                using (var rsa = RSA.Create()) {
                    rsa.ImportParameters(new RSAParameters { Modulus = modulus, Exponent = new byte[] { 1, 0, 1 } });
                    if (!rsa.VerifyData(data, 0, data.Length - line[5].Length - 1, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                        throw new InvalidDataException(message);
                }
            } catch (CryptographicException) { throw new InvalidDataException(message); }
            return new Release(version, size, line[3], line[4], data);
        }

        /** @brief Verify again immediately before the OS opens the image. */
        internal void Check(Stream file) {
            if (file.Length != Size || Package.Digest(file) != Sha256)
                throw new InvalidDataException("The update file failed verification. Reopen Suncat and check for updates again.");
        }

        /** @brief A normal check fetches only the tiny signed manifest, never executable content. */
        internal static async Task<Release> CheckOnline(CancellationToken token) {
            using (var data = new MemoryStream()) {
                await Package.Fetch(Latest, Limit, data, percent => {}, token).ConfigureAwait(false);
                return Verify(data.ToArray(), PublicKey());
            }
        }
    }
}
