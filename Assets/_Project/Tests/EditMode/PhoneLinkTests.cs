using System;
using System.Net;
using System.Text;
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
    }
}

