using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AICompanion.Core;
using AICompanion.PhoneLink;
using NUnit.Framework;

namespace AICompanion.Tests.EditMode
{
    public class PhoneLinkTests
    {
        static byte[] Bytes(params byte[] values) => values;
        static string Text(byte[] value) => Encoding.UTF8.GetString(value);

        [Test]
        public void Cipher_RoundTripsWithSeparateKeysAndDirections()
        {
            var secret = new byte[32];
            for (var i = 0; i < secret.Length; i++) secret[i] = (byte)i;
            var keys = PhoneLinkCipher.DerivePairingKeys(secret);

            Assert.AreNotEqual(keys.PhoneToPcEncryption, keys.PcToPhoneEncryption);
            Assert.AreNotEqual(keys.PhoneToPcAuthentication, keys.PcToPhoneAuthentication);
            Assert.AreNotEqual(keys.PhoneToPcEncryption, keys.PhoneToPcAuthentication);

            var frame = PhoneLinkCipher.Seal(keys.PhoneToPcEncryption, keys.PhoneToPcAuthentication,
                (byte)1, PhoneLinkCipher.PhoneToPc, 7, Encoding.UTF8.GetBytes("hello phone"));
            Assert.IsTrue(PhoneLinkCipher.TryOpen(keys.PhoneToPcEncryption, keys.PhoneToPcAuthentication,
                PhoneLinkCipher.PhoneToPc, frame, out var opened));
            Assert.AreEqual((byte)1, opened.Type);
            Assert.AreEqual((ulong)7, opened.Sequence);
            Assert.AreEqual("hello phone", Text(opened.Payload));

            Assert.IsFalse(PhoneLinkCipher.TryOpen(keys.PcToPhoneEncryption, keys.PcToPhoneAuthentication,
                PhoneLinkCipher.PhoneToPc, frame, out _));
        }

        [Test]
        public void Cipher_RejectsTamperedHeaderAndBody()
        {
            var keys = PhoneLinkCipher.DerivePairingKeys(new byte[32]);
            var frame = PhoneLinkCipher.Seal(keys.PhoneToPcEncryption, keys.PhoneToPcAuthentication,
                (byte)1, PhoneLinkCipher.PhoneToPc, 1, Encoding.UTF8.GetBytes("secret"));

            var header = (byte[])frame.Clone();
            header[2] = PhoneLinkCipher.PcToPhone;
            Assert.IsFalse(PhoneLinkCipher.TryOpen(keys.PhoneToPcEncryption, keys.PhoneToPcAuthentication,
                PhoneLinkCipher.PhoneToPc, header, out _));

            var body = (byte[])frame.Clone();
            body[body.Length - 40] ^= 1;
            Assert.IsFalse(PhoneLinkCipher.TryOpen(keys.PhoneToPcEncryption, keys.PhoneToPcAuthentication,
                PhoneLinkCipher.PhoneToPc, body, out _));
        }

        [Test]
        public void Cipher_RejectsOversizeFrameBeforeDecrypting()
        {
            var keys = PhoneLinkCipher.DerivePairingKeys(new byte[32]);
            var huge = new byte[PhoneLinkProtocol.MaxFrameBytes + 100];
            Assert.IsFalse(PhoneLinkCipher.TryOpen(keys.PhoneToPcEncryption, keys.PhoneToPcAuthentication,
                PhoneLinkCipher.PhoneToPc, huge, out _));
        }

        [Test]
        public void Cipher_PerSessionNoncesChangeTheKeys()
        {
            var device = new byte[32];
            var clientA = new byte[32];
            var serverA = new byte[32];
            var clientB = new byte[32];
            var serverB = new byte[32];
            clientB[0] = 1;
            serverB[0] = 1;
            var first = PhoneLinkCipher.DeriveSessionKeys(device, clientA, serverA);
            var second = PhoneLinkCipher.DeriveSessionKeys(device, clientB, serverB);
            Assert.AreNotEqual(first.PhoneToPcEncryption, second.PhoneToPcEncryption);
            Assert.AreNotEqual(first.PhoneToPcAuthentication, second.PhoneToPcAuthentication);
        }

        [Test]
        public void Pairing_ExpiresAndCannotBeReused()
        {
            var now = new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc);
            var offer = PhoneLinkPairingOffer.Create(now, TimeSpan.FromMinutes(2));
            Assert.IsTrue(offer.IsLive(now));
            Assert.IsFalse(offer.IsLive(now.AddMinutes(3)));
            Assert.IsFalse(offer.TryConsume(now.AddMinutes(3), offer.Secret));
            Assert.IsTrue(offer.TryConsume(now, offer.Secret));
            Assert.IsFalse(offer.TryConsume(now, offer.Secret));
        }

        [Test]
        public void Pairing_PayloadCarriesHostPortAndOneTimeSecret()
        {
            var offer = PhoneLinkPairingOffer.Create(DateTime.UtcNow, TimeSpan.FromMinutes(2));
            var payload = offer.Payload("192.168.1.20", 47821);
            StringAssert.Contains("host=192.168.1.20", payload);
            StringAssert.Contains("port=47821", payload);
            StringAssert.Contains("secret=", payload);
            Assert.AreEqual(32, PhoneLinkPairingOffer.FromBase64Url(payload.Substring(payload.IndexOf("secret=", StringComparison.Ordinal) + 7)).Length);
        }

        [Test]
        public void PrivateAddress_AcceptsOnlyRfc1918()
        {
            Assert.IsTrue(PhoneLinkPrivateAddress.IsPrivate(IPAddress.Parse("192.168.1.4")));
            Assert.IsTrue(PhoneLinkPrivateAddress.IsPrivate(IPAddress.Parse("10.2.3.4")));
            Assert.IsTrue(PhoneLinkPrivateAddress.IsPrivate(IPAddress.Parse("172.16.5.5")));
            Assert.IsTrue(PhoneLinkPrivateAddress.IsPrivate(IPAddress.Parse("172.31.255.1")));
            Assert.IsFalse(PhoneLinkPrivateAddress.IsPrivate(IPAddress.Parse("172.32.0.1")));
            Assert.IsFalse(PhoneLinkPrivateAddress.IsPrivate(IPAddress.Parse("8.8.8.8")));
            Assert.IsFalse(PhoneLinkPrivateAddress.IsAllowedPeer(IPAddress.Parse("8.8.8.8")));
            Assert.IsFalse(PhoneLinkPrivateAddress.IsAllowedPeer(IPAddress.Loopback));
            Assert.IsTrue(PhoneLinkPrivateAddress.IsAllowedPeer(IPAddress.Loopback, true));
        }

        [Test]
        public void Protocol_RejectsUnknownTypesAndVersions()
        {
            Assert.IsTrue(PhoneLinkProtocol.TryRead("{\"v\":1,\"type\":\"chat.send\",\"text\":\"hi\"}", out var type, out var fields));
            Assert.AreEqual(PhoneLinkProtocol.ChatSend, type);
            Assert.AreEqual("hi", JsonTree.String(fields, "text"));
            Assert.IsFalse(PhoneLinkProtocol.TryRead("{\"v\":2,\"type\":\"chat.send\"}", out _, out _));
            Assert.IsFalse(PhoneLinkProtocol.TryRead("{\"v\":1,\"type\":\"bogus\"}", out _, out _));
        }

        [Test]
        public void ContentPolicy_BlocksAdultGateAndMarkers()
        {
            Assert.IsTrue(PhoneLinkContentPolicy.IsAllowed("I missed you.", false));
            Assert.IsFalse(PhoneLinkContentPolicy.IsAllowed("I missed you.", true));
            Assert.IsFalse(PhoneLinkContentPolicy.IsAllowed("an explicit scene", false));
            Assert.IsFalse(PhoneLinkContentPolicy.IsAllowed("", false));
        }

        [Test]
        public void Sequence_RejectsAReplayedOrSkippedFrame()
        {
            var sequence = new PhoneLinkSequence();
            Assert.IsTrue(sequence.TryAccept(0));
            Assert.IsTrue(sequence.TryAccept(1));
            Assert.IsFalse(sequence.TryAccept(1));
            Assert.IsFalse(sequence.TryAccept(3));
            Assert.IsTrue(sequence.TryAccept(2));
        }

        [Test]
        public void Cipher_RejectsAWholePreviousSession()
        {
            var device = new byte[32];
            var oldClient = new byte[32];
            var oldServer = new byte[32];
            var newClient = new byte[32];
            var newServer = new byte[32];
            newClient[0] = 1;
            newServer[0] = 1;
            var oldKeys = PhoneLinkCipher.DeriveSessionKeys(device, oldClient, oldServer);
            var newKeys = PhoneLinkCipher.DeriveSessionKeys(device, newClient, newServer);
            var oldFrame = PhoneLinkCipher.Seal(oldKeys.PhoneToPcEncryption, oldKeys.PhoneToPcAuthentication,
                (byte)5, PhoneLinkCipher.PhoneToPc, 0, Encoding.UTF8.GetBytes("replay"));
            Assert.IsFalse(PhoneLinkCipher.TryOpen(newKeys.PhoneToPcEncryption, newKeys.PhoneToPcAuthentication,
                PhoneLinkCipher.PhoneToPc, oldFrame, out _));
        }

        [Test]
        public void Pairing_PcCanDenyOrAllow()
        {
            var request = new PhoneLinkPairingRequest("Pixel");
            Assert.IsFalse(request.Decision.IsCompleted);
            request.Resolve(false);
            Assert.IsTrue(request.Decision.IsCompleted);
            Assert.IsFalse(request.Decision.Result);
        }

        [Test]
        public void Pairing_PromptTimesOutAtTheOfferExpiry()
        {
            using (var server = NewServer())
            {
                var offer = server.CreatePairingOffer(DateTime.UtcNow.AddSeconds(-119));
                PhoneLinkPairingRequest captured = null;
                server.ApprovePairing = request =>
                {
                    captured = request;
                    return request.Decision;
                };

                var task = Task.Run(() => TestPhone.TryPair(server.BoundPort, offer.Secret, "Slow phone"));
                Assert.IsTrue(WaitUntil(() => captured != null, 3000));
                Assert.IsTrue(task.Wait(5000));
                Assert.IsNull(task.Result, "the timed-out pairing is denied");
                Assert.IsTrue(captured.Decision.IsCompleted);
                Assert.IsFalse(captured.Decision.Result);
            }
        }

        [Test]
        public void Pairing_ASecondRequestIsRefusedWhileOneIsWaiting()
        {
            using (var server = NewServer())
            {
                var offer = server.CreatePairingOffer(DateTime.UtcNow);
                PhoneLinkPairingRequest first = null;
                var calls = 0;
                var waiting = new ManualResetEventSlim();
                server.ApprovePairing = request =>
                {
                    Interlocked.Increment(ref calls);
                    first = request;
                    waiting.Set();
                    return request.Decision;
                };

                var firstTask = Task.Run(() => TestPhone.TryPair(server.BoundPort, offer.Secret, "First"));
                Assert.IsTrue(waiting.Wait(3000));
                Assert.IsNull(TestPhone.TryPair(server.BoundPort, offer.Secret, "Second"));
                Assert.AreEqual(1, calls, "the second request never reaches the prompt");
                first.Resolve(false);
                Assert.IsTrue(firstTask.Wait(3000));
                Assert.IsNull(firstTask.Result);
            }
        }

        [Test]
        public void Gate_OpeningAfterStart_SendsUnavailableAndNoReplyText()
        {
            using (var server = NewServer(text => Task.FromResult("private reply text")))
            {
                var pair = TestPhone.PairTo(server);
                using (var phone = TestPhone.Open(server.BoundPort, pair.Id, pair.Key))
                {
                    var open = false;
                    server.AdultGateOpen = () => open;
                    open = true;
                    var result = phone.Chat("hi");
                    Assert.AreEqual("unavailable", result.Error);
                    Assert.IsFalse(result.HasText);
                }
            }
        }

        [Test]
        public void Gate_OpeningDuringAReply_DropsTheRest()
        {
            var started = new ManualResetEventSlim();
            var release = new ManualResetEventSlim();
            using (var server = NewServer((text, delta, token) =>
            {
                started.Set();
                release.Wait(5000);
                delta("should not arrive");
                return Task.FromResult("private final text");
            }))
            {
                var pair = TestPhone.PairTo(server);
                using (var phone = TestPhone.Open(server.BoundPort, pair.Id, pair.Key))
                {
                    var open = false;
                    server.AdultGateOpen = () => open;
                    var task = Task.Run(() => phone.Chat("hi"));
                    Assert.IsTrue(started.Wait(3000));
                    open = true;
                    release.Set();
                    var result = task.Result;
                    Assert.IsTrue(result.Done);
                    Assert.IsFalse(result.HasText);
                }
            }
        }

        [Test]
        public void RemoveDevice_ClosesTheLiveSession()
        {
            using (var server = NewServer(text => Task.FromResult("hello")))
            {
                var pair = TestPhone.PairTo(server);
                using (var phone = TestPhone.Open(server.BoundPort, pair.Id, pair.Key))
                {
                    server.RemoveDevice(pair.Id);
                    Assert.IsTrue(phone.WaitClosed(3000), "the live peer is disconnected");
                }
            }
        }

        [Test]
        public void PhoneDeviceFile_IsExcludedFromExportAndRemovedByWipe()
        {
            var root = Path.Combine(Path.GetTempPath(), "HappiPhoneLink-" + Guid.NewGuid().ToString("N"), "ProjectLeia");
            var file = Path.Combine(root, "phone-link", "devices.leia");
            var destination = Path.Combine(Path.GetDirectoryName(root), "export");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllBytes(file, new byte[] { 1, 2, 3 });
                Assert.IsTrue(LocalDataInventory.IsExcluded("phone-link/devices.leia"));

                var exported = LocalDataActions.ExportFolder(root, destination);
                Assert.IsTrue(exported.Ok);
                Assert.IsFalse(File.Exists(Path.Combine(destination, "phone-link", "devices.leia")),
                    "export leaves the device keys out");

                var wiped = LocalDataActions.Wipe(root);
                Assert.IsTrue(wiped.Ok);
                Assert.IsFalse(File.Exists(file), "wipe removes the device keys");
            }
            finally
            {
                try { Directory.Delete(Path.GetDirectoryName(root), true); } catch (Exception) { }
            }
        }

        [Test]
        public void DevFlags_AreIgnoredInAReleaseBuild()
        {
            Assert.IsFalse(PhoneLinkDevFlags.Has(new[] { PhoneLinkDevFlags.AutoAllow }, PhoneLinkDevFlags.AutoAllow, false));
            Assert.IsTrue(PhoneLinkDevFlags.Has(new[] { PhoneLinkDevFlags.AutoAllow }, PhoneLinkDevFlags.AutoAllow, true));
            Assert.IsNull(PhoneLinkDevFlags.Value(new[] { PhoneLinkDevFlags.PairFilePrefix + "x" },
                PhoneLinkDevFlags.PairFilePrefix, false));
            Assert.AreEqual("x", PhoneLinkDevFlags.Value(new[] { PhoneLinkDevFlags.PairFilePrefix + "x" },
                PhoneLinkDevFlags.PairFilePrefix, true));
        }

        static PhoneLinkServer NewServer()
        {
            return NewServer((text, delta, token) => Task.FromResult("reply"));
        }

        static PhoneLinkServer NewServer(Func<string, Task<string>> chat)
        {
            return NewServer((text, delta, token) => chat(text));
        }

        static PhoneLinkServer NewServer(Func<string, Action<string>, CancellationToken, Task<string>> chat)
        {
            var store = Path.Combine(Path.GetTempPath(), "happi-phone-" + Guid.NewGuid().ToString("N"), "devices.leia");
            var server = new PhoneLinkServer(store)
            {
                AllowLoopbackForTests = true,
                ApprovePairing = request => Task.FromResult(true),
                ChatHandler = chat
            };
            server.Start(IPAddress.Loopback, 0);
            return server;
        }

        static bool WaitUntil(Func<bool> condition, int timeoutMs)
        {
            var start = Environment.TickCount;
            while (Environment.TickCount - start < timeoutMs)
            {
                if (condition())
                    return true;
                Thread.Sleep(20);
            }
            return condition();
        }

        sealed class TestPair
        {
            public string Id;
            public byte[] Key;
        }

        sealed class ChatResult
        {
            public bool Done;
            public bool HasText;
            public string Error;
        }

        sealed class TestPhone : IDisposable
        {
            const byte PairRequest = 1;
            const byte PairResult = 2;
            const byte SessionHello = 3;
            const byte SessionChallenge = 4;
            const byte ChatSend = 5;
            const byte ChatDelta = 6;
            const byte ChatDone = 7;
            const byte StateSnapshot = 8;
            const byte ErrorType = 11;

            readonly TcpClient _tcp;
            readonly NetworkStream _stream;
            PhoneLinkSessionKeys _keys;
            ulong _outgoing;
            ulong _incoming;

            TestPhone(TcpClient tcp)
            {
                _tcp = tcp;
                _stream = tcp.GetStream();
                _tcp.ReceiveTimeout = 5000;
            }

            public static TestPair PairTo(PhoneLinkServer server)
            {
                var offer = server.CreatePairingOffer(DateTime.UtcNow);
                return TryPair(server.BoundPort, offer.Secret, "Test phone");
            }

            public static TestPair TryPair(int port, byte[] secret, string name)
            {
                try
                {
                    using (var tcp = new TcpClient())
                    {
                        tcp.Connect(IPAddress.Loopback, port);
                        tcp.ReceiveTimeout = 5000;
                        var stream = tcp.GetStream();
                        var keys = PhoneLinkCipher.DerivePairingKeys(secret);
                        var request = PhoneLinkProtocol.Message(PhoneLinkProtocol.PairRequest,
                            PhoneLinkProtocol.StringField("name", name));
                        WriteFrame(stream, PhoneLinkCipher.Seal(keys.PhoneToPcEncryption, keys.PhoneToPcAuthentication,
                            PairRequest, PhoneLinkCipher.PhoneToPc, 0, Encoding.UTF8.GetBytes(request)));
                        var open = PhoneLinkCipher.TryOpen(keys.PcToPhoneEncryption, keys.PcToPhoneAuthentication,
                            PhoneLinkCipher.PcToPhone, ReadFrame(stream), out var reply);
                        if (!open || reply.Type != PairResult)
                            return null;
                        var fields = Parse(reply);
                        var id = fields != null ? JsonTree.String(fields, "device") : null;
                        var key = fields != null ? PhoneLinkPairingOffer.FromBase64Url(JsonTree.String(fields, "key")) : null;
                        if (string.IsNullOrEmpty(id) || key == null || key.Length != 32)
                            return null;
                        return new TestPair { Id = id, Key = key };
                    }
                }
                catch (Exception)
                {
                    return null;
                }
            }

            public static TestPhone Open(int port, string deviceId, byte[] deviceKey)
            {
                var tcp = new TcpClient();
                tcp.Connect(IPAddress.Loopback, port);
                tcp.ReceiveTimeout = 5000;
                var phone = new TestPhone(tcp);
                var handshake = PhoneLinkCipher.DerivePairingKeys(deviceKey);
                var clientNonce = new byte[32];
                for (var i = 0; i < clientNonce.Length; i++) clientNonce[i] = (byte)(i + 1);
                var hello = PhoneLinkProtocol.Message(PhoneLinkProtocol.SessionHello,
                    PhoneLinkProtocol.StringField("device", deviceId) + "," +
                    PhoneLinkProtocol.StringField("client_nonce", PhoneLinkPairingOffer.Base64Url(clientNonce)));
                phone.Send(handshake, SessionHello, PhoneLinkCipher.PhoneToPc, hello);
                var challenge = phone.Read(handshake, PhoneLinkCipher.PcToPhone);
                if (challenge.Type != SessionChallenge)
                    throw new InvalidDataException("challenge missing");
                var fields = Parse(challenge);
                var serverNonce = fields != null
                    ? PhoneLinkPairingOffer.FromBase64Url(JsonTree.String(fields, "server_nonce"))
                    : null;
                if (serverNonce == null || serverNonce.Length != 32)
                    throw new InvalidDataException("server nonce missing");
                phone._keys = PhoneLinkCipher.DeriveSessionKeys(deviceKey, clientNonce, serverNonce);
                phone._incoming = 0; // the challenge uses its own handshake sequence
                phone._outgoing = 0; // the hello uses its own handshake sequence
                var state = phone.Read(phone._keys, PhoneLinkCipher.PcToPhone);
                if (state.Type != StateSnapshot)
                    throw new InvalidDataException("state snapshot missing");
                return phone;
            }

            public ChatResult Chat(string text)
            {
                var result = new ChatResult();
                Send(_keys, ChatSend, PhoneLinkCipher.PhoneToPc,
                    PhoneLinkProtocol.Message(PhoneLinkProtocol.ChatSend,
                        PhoneLinkProtocol.StringField("text", text)));
                while (true)
                {
                    var frame = Read(_keys, PhoneLinkCipher.PcToPhone);
                    if (frame.Type == ChatDelta)
                    {
                        var delta = Parse(frame);
                        if (delta != null && !string.IsNullOrEmpty(JsonTree.String(delta, "text")))
                            result.HasText = true;
                    }
                    else if (frame.Type == ChatDone)
                    {
                        var done = Parse(frame);
                        if (done != null && !string.IsNullOrEmpty(JsonTree.String(done, "text")))
                            result.HasText = true;
                        result.Done = true;
                        return result;
                    }
                    else if (frame.Type == ErrorType)
                    {
                        var error = Parse(frame);
                        result.Error = error != null ? JsonTree.String(error, "message") : "error";
                        return result;
                    }
                }
            }

            void Send(PhoneLinkSessionKeys keys, byte type, byte direction, string json)
            {
                WriteFrame(_stream, PhoneLinkCipher.Seal(keys.PhoneToPcEncryption, keys.PhoneToPcAuthentication,
                    type, direction, _outgoing++, Encoding.UTF8.GetBytes(json)));
            }

            PhoneLinkFrame Read(PhoneLinkSessionKeys keys, byte direction)
            {
                var frame = ReadFrame(_stream);
                if (!PhoneLinkCipher.TryOpen(keys.PcToPhoneEncryption, keys.PcToPhoneAuthentication,
                        direction, frame, out var opened))
                    throw new InvalidDataException("bad server frame");
                if (opened.Sequence != _incoming++)
                    throw new InvalidDataException("bad server sequence");
                return opened;
            }

            public bool WaitClosed(int timeoutMs)
            {
                try
                {
                    _tcp.Client.ReceiveTimeout = timeoutMs;
                    return _stream.ReadByte() < 0;
                }
                catch (Exception)
                {
                    return true;
                }
            }

            public void Dispose()
            {
                try { _tcp.Close(); } catch (Exception) { }
            }

            static Dictionary<string, object> Parse(PhoneLinkFrame frame)
            {
                object tree;
                if (!JsonTree.TryParse(Encoding.UTF8.GetString(frame.Payload), out tree))
                    return null;
                return tree as Dictionary<string, object>;
            }

            static void WriteFrame(NetworkStream stream, byte[] frame)
            {
                var header = new[]
                {
                    (byte)(frame.Length >> 24), (byte)(frame.Length >> 16),
                    (byte)(frame.Length >> 8), (byte)frame.Length
                };
                stream.Write(header, 0, 4);
                stream.Write(frame, 0, frame.Length);
                stream.Flush();
            }

            static byte[] ReadFrame(NetworkStream stream)
            {
                var header = new byte[4];
                var offset = 0;
                while (offset < 4)
                {
                    var read = stream.Read(header, offset, 4 - offset);
                    if (read <= 0) throw new EndOfStreamException();
                    offset += read;
                }
                var length = (header[0] << 24) | (header[1] << 16) | (header[2] << 8) | header[3];
                if (length <= 0 || length > PhoneLinkLimits.MaxFrameBytes + 128)
                    throw new InvalidDataException("frame length");
                var frame = new byte[length];
                offset = 0;
                while (offset < length)
                {
                    var read = stream.Read(frame, offset, length - offset);
                    if (read <= 0) throw new EndOfStreamException();
                    offset += read;
                }
                return frame;
            }
        }
    }
}

