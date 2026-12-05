using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using AICompanion.Core;

namespace AICompanion.PhoneLink
{
    /// <summary>Versioned message names shared by the PC server and the Python test client.</summary>
    public static class PhoneLinkProtocol
    {
        public const int Version = 1;
        public const int MaxFrameBytes = 64 * 1024;
        public const string PairRequest = "pair.request";
        public const string PairDecision = "pair.decision";
        public const string PairResult = "pair.result";
        public const string SessionHello = "session.hello";
        public const string SessionChallenge = "session.challenge";
        public const string ChatSend = "chat.send";
        public const string ChatDelta = "chat.delta";
        public const string ChatDone = "chat.done";
        public const string StateSnapshot = "state.snapshot";
        public const string SleepStarted = "sleep.started";
        public const string SleepStopped = "sleep.stopped";
        public const string Error = "error";

        static readonly HashSet<string> Known = new HashSet<string>(StringComparer.Ordinal)
        {
            PairRequest, PairDecision, PairResult, SessionHello, SessionChallenge,
            ChatSend, ChatDelta, ChatDone, StateSnapshot, SleepStarted, SleepStopped, Error
        };

        public static bool IsKnown(string type)
        {
            return !string.IsNullOrEmpty(type) && Known.Contains(type);
        }

        public static string Message(string type, string jsonFields)
        {
            if (!IsKnown(type))
                throw new ArgumentException("Unknown phone-link message type.", "type");
            var fields = string.IsNullOrEmpty(jsonFields) ? string.Empty : "," + jsonFields;
            return "{\"v\":" + Version + ",\"type\":\"" + type + "\"" + fields + "}";
        }

        public static string StringField(string key, string value)
        {
            return "\"" + Escape(key) + "\":\"" + Escape(value ?? string.Empty) + "\"";
        }

        public static string NumberField(string key, long value)
        {
            return "\"" + Escape(key) + "\":" + value.ToString(CultureInfo.InvariantCulture);
        }

        public static string BoolField(string key, bool value)
        {
            return "\"" + Escape(key) + "\":" + (value ? "true" : "false");
        }

        public static bool TryRead(string json, out string type, out Dictionary<string, object> fields)
        {
            type = null;
            fields = null;
            object tree;
            if (!JsonTree.TryParse(json, out tree))
                return false;
            var root = tree as Dictionary<string, object>;
            if (root == null)
                return false;
            if (!JsonTree.TryNumber(root, "v", out var parsedVersion) || (int)parsedVersion != Version)
                return false;
            type = JsonTree.String(root, "type");
            fields = root;
            return IsKnown(type);
        }

        static string Escape(string value)
        {
            var builder = new StringBuilder(value.Length + 2);
            foreach (var c in value)
            {
                switch (c)
                {
                    case '\\': builder.Append("\\\\"); break;
                    case '"': builder.Append("\\\""); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default: builder.Append(c); break;
                }
            }
            return builder.ToString();
        }
    }

    public static class PhoneLinkPrivateAddress
    {
        public static bool IsPrivate(IPAddress address)
        {
            if (address == null || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
                return false;
            var b = address.GetAddressBytes();
            if (b[0] == 10)
                return true;
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                return true;
            return b[0] == 192 && b[1] == 168;
        }

        public static bool IsLoopback(IPAddress address)
        {
            return address != null && IPAddress.IsLoopback(address);
        }

        public static bool IsAllowedPeer(IPAddress address, bool allowLoopback = false)
        {
            return IsPrivate(address) || (allowLoopback && IsLoopback(address));
        }
    }

    public sealed class PhoneLinkSessionKeys
    {
        public byte[] PhoneToPcEncryption { get; set; }
        public byte[] PhoneToPcAuthentication { get; set; }
        public byte[] PcToPhoneEncryption { get; set; }
        public byte[] PcToPhoneAuthentication { get; set; }

        public byte[] ForEncryption(byte direction)
        {
            return direction == PhoneLinkCipher.PhoneToPc ? PhoneToPcEncryption : PcToPhoneEncryption;
        }

        public byte[] ForAuthentication(byte direction)
        {
            return direction == PhoneLinkCipher.PhoneToPc ? PhoneToPcAuthentication : PcToPhoneAuthentication;
        }
    }

    public readonly struct PhoneLinkFrame
    {
        public readonly byte Type;
        public readonly byte Direction;
        public readonly ulong Sequence;
        public readonly byte[] Payload;

        public PhoneLinkFrame(byte type, byte direction, ulong sequence, byte[] payload)
        {
            Type = type;
            Direction = direction;
            Sequence = sequence;
            Payload = payload ?? Array.Empty<byte>();
        }
    }

    /// <summary>
    /// AES-256-CBC + HMAC-SHA256, encrypt-then-MAC. Encryption and MAC keys are separate
    /// per direction; every header field is included in the MAC. A fresh random IV is
    /// generated for each frame. Sequence checks live in the connection so a previous
    /// session cannot be replayed as a whole.
    /// </summary>
    public static class PhoneLinkCipher
    {
        public const byte PhoneToPc = 1;
        public const byte PcToPhone = 2;
        const int MacBytes = 32;
        const int IvBytes = 16;
        const int HeaderBytes = 3 + 8 + IvBytes;

        public static PhoneLinkSessionKeys DerivePairingKeys(byte[] secret)
        {
            return DeriveKeys(secret, Array.Empty<byte>(), Array.Empty<byte>(), "pair");
        }

        public static PhoneLinkSessionKeys DeriveSessionKeys(byte[] deviceKey, byte[] clientNonce, byte[] serverNonce)
        {
            if (clientNonce == null || clientNonce.Length != 32 || serverNonce == null || serverNonce.Length != 32)
                throw new ArgumentException("Both session nonces must be 32 bytes.");
            return DeriveKeys(deviceKey, clientNonce, serverNonce, "session");
        }

        static PhoneLinkSessionKeys DeriveKeys(byte[] master, byte[] clientNonce, byte[] serverNonce, string scope)
        {
            if (master == null || master.Length != 32)
                throw new ArgumentException("A 256-bit master key is required.", "master");
            return new PhoneLinkSessionKeys
            {
                PhoneToPcEncryption = Kdf(master, scope + "-phone-pc-enc", clientNonce, serverNonce),
                PhoneToPcAuthentication = Kdf(master, scope + "-phone-pc-mac", clientNonce, serverNonce),
                PcToPhoneEncryption = Kdf(master, scope + "-pc-phone-enc", clientNonce, serverNonce),
                PcToPhoneAuthentication = Kdf(master, scope + "-pc-phone-mac", clientNonce, serverNonce)
            };
        }

        static byte[] Kdf(byte[] master, string label, byte[] clientNonce, byte[] serverNonce)
        {
            using (var hmac = new HMACSHA256(master))
            {
                var labelBytes = Encoding.UTF8.GetBytes(label);
                var input = new byte[labelBytes.Length + 1 + clientNonce.Length + serverNonce.Length];
                Buffer.BlockCopy(labelBytes, 0, input, 0, labelBytes.Length);
                input[labelBytes.Length] = 0;
                Buffer.BlockCopy(clientNonce, 0, input, labelBytes.Length + 1, clientNonce.Length);
                Buffer.BlockCopy(serverNonce, 0, input, labelBytes.Length + 1 + clientNonce.Length, serverNonce.Length);
                return hmac.ComputeHash(input);
            }
        }

        public static byte[] Seal(byte[] encryptionKey, byte[] authenticationKey,
                                  byte type, byte direction, ulong sequence, byte[] payload)
        {
            if (encryptionKey == null || encryptionKey.Length != 32)
                throw new ArgumentException("A 256-bit encryption key is required.", "encryptionKey");
            if (authenticationKey == null || authenticationKey.Length != 32)
                throw new ArgumentException("A 256-bit authentication key is required.", "authenticationKey");
            payload = payload ?? Array.Empty<byte>();
            if (payload.Length > PhoneLinkProtocol.MaxFrameBytes)
                throw new ArgumentException("Frame is too large.", "payload");

            var iv = new byte[IvBytes];
            using (var rng = RandomNumberGenerator.Create())
                rng.GetBytes(iv);

            byte[] cipher;
            using (var aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = encryptionKey;
                aes.IV = iv;
                using (var encryptor = aes.CreateEncryptor())
                    cipher = encryptor.TransformFinalBlock(payload, 0, payload.Length);
            }

            var frame = new byte[HeaderBytes + cipher.Length + MacBytes];
            frame[0] = PhoneLinkProtocol.Version;
            frame[1] = type;
            frame[2] = direction;
            WriteU64(sequence, frame, 3);
            Buffer.BlockCopy(iv, 0, frame, 11, IvBytes);
            Buffer.BlockCopy(cipher, 0, frame, HeaderBytes, cipher.Length);
            using (var hmac = new HMACSHA256(authenticationKey))
            {
                var mac = hmac.ComputeHash(frame, 0, HeaderBytes + cipher.Length);
                Buffer.BlockCopy(mac, 0, frame, HeaderBytes + cipher.Length, MacBytes);
            }
            return frame;
        }

        public static bool TryOpen(byte[] encryptionKey, byte[] authenticationKey,
                                   byte expectedDirection, byte[] frame, out PhoneLinkFrame result)
        {
            result = default;
            if (encryptionKey == null || authenticationKey == null || frame == null)
                return false;
            if (frame.Length < HeaderBytes + MacBytes || frame.Length > PhoneLinkProtocol.MaxFrameBytes + HeaderBytes + MacBytes)
                return false;
            if (frame[0] != PhoneLinkProtocol.Version || frame[2] != expectedDirection)
                return false;

            var cipherLength = frame.Length - HeaderBytes - MacBytes;
            if (cipherLength % 16 != 0)
                return false;

            using (var hmac = new HMACSHA256(authenticationKey))
            {
                var expected = hmac.ComputeHash(frame, 0, HeaderBytes + cipherLength);
                var offset = HeaderBytes + cipherLength;
                if (!FixedEquals(expected, frame, offset, MacBytes))
                    return false;
            }

            var iv = new byte[IvBytes];
            Buffer.BlockCopy(frame, 11, iv, 0, IvBytes);
            var cipher = new byte[cipherLength];
            Buffer.BlockCopy(frame, HeaderBytes, cipher, 0, cipherLength);
            byte[] plain;
            try
            {
                using (var aes = Aes.Create())
                {
                    aes.KeySize = 256;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;
                    aes.Key = encryptionKey;
                    aes.IV = iv;
                    using (var decryptor = aes.CreateDecryptor())
                        plain = decryptor.TransformFinalBlock(cipher, 0, cipher.Length);
                }
            }
            catch (CryptographicException)
            {
                return false;
            }
            result = new PhoneLinkFrame(frame[1], frame[2], ReadU64(frame, 3), plain);
            return true;
        }

        static void WriteU64(ulong value, byte[] target, int offset)
        {
            for (var i = 7; i >= 0; i--)
            {
                target[offset + i] = (byte)(value & 0xFF);
                value >>= 8;
            }
        }

        static ulong ReadU64(byte[] source, int offset)
        {
            ulong value = 0;
            for (var i = 0; i < 8; i++)
                value = (value << 8) | source[offset + i];
            return value;
        }

        static bool FixedEquals(byte[] expected, byte[] actual, int offset, int length)
        {
            var diff = 0;
            for (var i = 0; i < length; i++)
                diff |= expected[i] ^ actual[offset + i];
            return diff == 0;
        }
    }

    public sealed class PhoneLinkPairingOffer
    {
        public byte[] Secret { get; private set; }
        public DateTime ExpiresAtUtc { get; private set; }
        public bool Used { get; private set; }

        public PhoneLinkPairingOffer(byte[] secret, DateTime expiresAtUtc)
        {
            if (secret == null || secret.Length != 32)
                throw new ArgumentException("A 32-byte secret is required.", "secret");
            Secret = secret;
            ExpiresAtUtc = expiresAtUtc;
        }

        public static PhoneLinkPairingOffer Create(DateTime nowUtc, TimeSpan ttl)
        {
            var secret = new byte[32];
            using (var rng = RandomNumberGenerator.Create())
                rng.GetBytes(secret);
            return new PhoneLinkPairingOffer(secret, nowUtc + ttl);
        }

        public bool IsLive(DateTime nowUtc)
        {
            return !Used && nowUtc < ExpiresAtUtc;
        }

        public bool TryConsume(DateTime nowUtc, byte[] presented)
        {
            if (!IsLive(nowUtc) || presented == null || presented.Length != 32)
                return false;
            var diff = 0;
            for (var i = 0; i < 32; i++)
                diff |= Secret[i] ^ presented[i];
            if (diff != 0)
                return false;
            Used = true;
            return true;
        }

        public string Payload(string host, int port)
        {
            return "happi://pair?v=1&host=" + Uri.EscapeDataString(host) +
                   "&port=" + port.ToString(CultureInfo.InvariantCulture) +
                   "&secret=" + Base64Url(Secret);
        }

        public static string Base64Url(byte[] data)
        {
            return Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        public static byte[] FromBase64Url(string text)
        {
            if (string.IsNullOrEmpty(text))
                return null;
            var padded = text.Replace('-', '+').Replace('_', '/');
            while (padded.Length % 4 != 0)
                padded += "=";
            try { return Convert.FromBase64String(padded); }
            catch (FormatException) { return null; }
        }
    }

    public sealed class PairedPhone
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public byte[] Key { get; set; }
    }

    public sealed class PairedPhoneStore
    {
        readonly string _path;
        readonly byte[] _key;

        public PairedPhoneStore(string path)
        {
            _path = path;
            _key = InstallKeyFile.ForPath(path);
        }

        public List<PairedPhone> Load()
        {
            var result = new List<PairedPhone>();
            if (string.IsNullOrEmpty(_path) || !File.Exists(_path) || _key == null)
                return result;
            try
            {
                var envelope = File.ReadAllBytes(_path);
                byte[] plain;
                if (!LocalAesGcm.TryOpen(_key, Encoding.UTF8.GetBytes("phone-link-devices"), envelope, out plain))
                    return result;
                var text = Encoding.UTF8.GetString(plain);
                object tree;
                if (!JsonTree.TryParse(text, out tree))
                    return result;
                var root = tree as Dictionary<string, object>;
                var devices = root != null ? JsonTree.Get(root, "devices") as List<object> : null;
                if (devices == null)
                    return result;
                foreach (var item in devices)
                {
                    var device = item as Dictionary<string, object>;
                    if (device == null)
                        continue;
                    var id = JsonTree.String(device, "id");
                    var name = JsonTree.String(device, "name");
                    var key = PhoneLinkPairingOffer.FromBase64Url(JsonTree.String(device, "key"));
                    if (!string.IsNullOrEmpty(id) && key != null && key.Length == 32)
                        result.Add(new PairedPhone { Id = id, Name = name, Key = key });
                }
            }
            catch (Exception)
            {
            }
            return result;
        }

        public void Save(List<PairedPhone> devices)
        {
            if (string.IsNullOrEmpty(_path) || _key == null)
                return;
            var builder = new StringBuilder("{\"devices\":[");
            for (var i = 0; i < devices.Count; i++)
            {
                if (i > 0) builder.Append(',');
                builder.Append('{');
                builder.Append(PhoneLinkProtocol.StringField("id", devices[i].Id)).Append(',');
                builder.Append(PhoneLinkProtocol.StringField("name", devices[i].Name)).Append(',');
                builder.Append(PhoneLinkProtocol.StringField("key", PhoneLinkPairingOffer.Base64Url(devices[i].Key)));
                builder.Append('}');
            }
            builder.Append("]}");
            var envelope = LocalAesGcm.Seal(_key, null, Encoding.UTF8.GetBytes("phone-link-devices"),
                Encoding.UTF8.GetBytes(builder.ToString()));
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllBytes(_path, envelope);
        }
    }

    /// <summary>
    /// QA-only launch flags. A release player must ignore these even when the arguments
    /// are present, so the pairing secret cannot be written to disk in a Steam build.
    /// </summary>
    public static class PhoneLinkDevFlags
    {
        public const string AutoAllow = "--phone-link-auto-allow";
        public const string Enable = "--phone-link-enable";
        public const string PairFilePrefix = "--phone-link-pair-file=";

        public static bool Has(string[] args, string flag, bool development)
        {
            if (!development || args == null || string.IsNullOrEmpty(flag))
                return false;
            for (var i = 0; i < args.Length; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        public static string Value(string[] args, string prefix, bool development)
        {
            if (!development || args == null || string.IsNullOrEmpty(prefix))
                return null;
            for (var i = 0; i < args.Length; i++)
                if (args[i] != null && args[i].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return args[i].Substring(prefix.Length);
            return null;
        }
    }
    public static class PhoneLinkContentPolicy
    {
        static readonly string[] AdultMarkers =
        {
            "18+", "[adult]", "explicit", "nsfw", "intimate scene", "sex scene"
        };

        /// <summary>True only when the text is safe to mirror to a paired phone.</summary>
        public static bool IsAllowed(string text, bool adultGateOpen)
        {
            if (string.IsNullOrWhiteSpace(text))
                return false;
            if (adultGateOpen)
                return false;
            var lower = text.ToLowerInvariant();
            foreach (var marker in AdultMarkers)
                if (lower.Contains(marker))
                    return false;
            return true;
        }
    }

    public sealed class PhoneLinkSequence
    {
        ulong _last = ulong.MaxValue;

        public bool TryAccept(ulong sequence)
        {
            if (_last == ulong.MaxValue)
            {
                if (sequence != 0)
                    return false;
            }
            else if (sequence != _last + 1)
            {
                return false;
            }
            _last = sequence;
            return true;
        }
    }
    public static class PhoneLinkLimits
    {
        public const int MaxFrameBytes = PhoneLinkProtocol.MaxFrameBytes;
        public const int MaxConnections = 2;
        public const int HandshakeTimeoutSeconds = 5;
        public const int IdleTimeoutSeconds = 60;
        public const int PairingTtlSeconds = 120;
        public const int MaxFailuresPerAddress = 5;
        public const int FailureBackoffSeconds = 30;
    }
}
