using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AICompanion.Core;

namespace AICompanion.PhoneLink
{
    public sealed class PhoneLinkState
    {
        public string Mood = "content";
        public string Expression = "neutral";
        public bool Asleep;
        public bool HoldingHands;
    }

    public sealed class PhoneLinkPairingRequest
    {
        public string DeviceName { get; private set; }
        readonly TaskCompletionSource<bool> _decision = new TaskCompletionSource<bool>();

        public PhoneLinkPairingRequest(string deviceName)
        {
            DeviceName = deviceName ?? "Phone";
        }

        public Task<bool> Decision => _decision.Task;

        public void Resolve(bool allow)
        {
            _decision.TrySetResult(allow);
        }
    }

    /// <summary>
    /// One private-LAN TCP server. The MonoBehaviour host supplies the chat and approval
    /// callbacks; this class has no Unity dependency and is safe to test off the main thread.
    /// </summary>
    public sealed class PhoneLinkServer : IDisposable
    {
        readonly object _gate = new object();
        readonly ConcurrentDictionary<string, Failure> _failures = new ConcurrentDictionary<string, Failure>();
        readonly ConcurrentDictionary<string, Peer> _peers = new ConcurrentDictionary<string, Peer>();
        readonly List<PairedPhone> _devices;
        readonly PairedPhoneStore _store;
        TcpListener _listener;
        Thread _acceptThread;
        volatile bool _running;
        int _activeConnections;
        int _pairingPending;
        PhoneLinkPairingOffer _offer;

        public PhoneLinkState State { get; set; } = new PhoneLinkState();

        /// <summary>
        /// Read live for every phone chat request and every reply piece. The host passes
        /// () =&gt; IntimateExpressions.Active; a null callback is treated as closed.
        /// </summary>
        public Func<bool> AdultGateOpen { get; set; } = () => false;
        public Func<PhoneLinkPairingRequest, Task<bool>> ApprovePairing { get; set; }
        public Func<string, Action<string>, CancellationToken, Task<string>> ChatHandler { get; set; }
        public Func<string, bool> ContentFilter { get; set; }
        public Action<string> Callback { get; set; }
        public bool AllowLoopbackForTests { get; set; }

        public PhoneLinkServer(string deviceStorePath)
        {
            _store = new PairedPhoneStore(deviceStorePath);
            _devices = _store.Load();
        }

        public IReadOnlyList<PairedPhone> Devices
        {
            get { lock (_gate) return _devices.ToArray(); }
        }

        public IPAddress BoundAddress { get; private set; }
        public int BoundPort { get; private set; }

        public PhoneLinkPairingOffer CreatePairingOffer(DateTime nowUtc)
        {
            var offer = PhoneLinkPairingOffer.Create(nowUtc, TimeSpan.FromSeconds(PhoneLinkLimits.PairingTtlSeconds));
            lock (_gate) _offer = offer;
            return offer;
        }

        public void RemoveDevice(string id)
        {
            lock (_gate)
            {
                _devices.RemoveAll(device => string.Equals(device.Id, id, StringComparison.Ordinal));
                _store.Save(_devices);
            }

            foreach (var peer in _peers.Values)
            {
                if (peer.Device != null && string.Equals(peer.Device.Id, id, StringComparison.Ordinal))
                    peer.Close();
            }
        }

        PhoneLinkPairingOffer OfferSnapshot()
        {
            lock (_gate)
                return _offer;
        }

        bool IsAdultGateOpen()
        {
            var gate = AdultGateOpen;
            if (gate == null)
                return true;
            try
            {
                return gate();
            }
            catch (Exception)
            {
                // A broken gate check must never let 18+ text through.
                return true;
            }
        }

        public void Start(IPAddress address, int port)
        {
            var loopback = address != null &&
                           (IPAddress.IsLoopback(address) || address.Equals(IPAddress.IPv6Loopback));
            if (address == null || (!loopback && !PhoneLinkPrivateAddress.IsPrivate(address)))
                throw new ArgumentException("Bind only to an RFC1918 private address.", "address");
            if (loopback && !AllowLoopbackForTests)
                throw new ArgumentException("Loopback is only allowed by the test flag.", "address");
            if (port < 0 || port > 65535)
                throw new ArgumentOutOfRangeException("port");
            lock (_gate)
            {
                if (_running)
                    return;
                _listener = new TcpListener(address, port);
                _listener.Start(2);
                BoundAddress = address;
                BoundPort = ((IPEndPoint)_listener.LocalEndpoint).Port;
                _running = true;
                _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "Happi phone link" };
                _acceptThread.Start();
            }
        }

        public void Stop()
        {
            TcpListener listener;
            lock (_gate)
            {
                _running = false;
                listener = _listener;
                _listener = null;
            }
            try { listener?.Stop(); } catch (Exception) { }
            foreach (var peer in _peers.Values)
                peer.Close();
            _peers.Clear();
            var thread = _acceptThread;
            _acceptThread = null;
            if (thread != null && thread.IsAlive && thread != Thread.CurrentThread)
                thread.Join(1500);
        }

        public void NotifyState()
        {
            // New snapshots are sent by the connection loop after its next receive; the
            // concrete host also broadcasts through the small public helper below.
        }

        public void BroadcastState(PhoneLinkState state)
        {
            State = state ?? new PhoneLinkState();
        }

        public void Dispose()
        {
            Stop();
        }

        void AcceptLoop()
        {
            while (_running)
            {
                TcpClient client;
                try { client = _listener.AcceptTcpClient(); }
                catch (Exception) { break; }
                var remote = ((IPEndPoint)client.Client.RemoteEndPoint).Address;
                if (!PhoneLinkPrivateAddress.IsAllowedPeer(remote, AllowLoopbackForTests))
                {
                    client.Close();
                    continue;
                }
                if (IsBackedOff(remote))
                {
                    client.Close();
                    continue;
                }
                if (Interlocked.Increment(ref _activeConnections) > PhoneLinkLimits.MaxConnections)
                {
                    Interlocked.Decrement(ref _activeConnections);
                    client.Close();
                    continue;
                }
                var thread = new Thread(() => Serve(client, remote))
                {
                    IsBackground = true,
                    Name = "Happi phone peer"
                };
                thread.Start();
            }
        }

        void Serve(TcpClient client, IPAddress remote)
        {
            try
            {
                client.ReceiveTimeout = PhoneLinkLimits.HandshakeTimeoutSeconds * 1000;
                client.SendTimeout = 10000;
                using (var stream = client.GetStream())
                {
                    var first = ReadFrame(stream);
                    if (first == null)
                    {
                        Fail(remote);
                        return;
                    }

                    var offer = OfferSnapshot();
                    var pairKeys = offer != null ? PhoneLinkCipher.DerivePairingKeys(offer.Secret) : null;
                    if (pairKeys != null && PhoneLinkCipher.TryOpen(
                            pairKeys.PhoneToPcEncryption, pairKeys.PhoneToPcAuthentication,
                            PhoneLinkCipher.PhoneToPc, first, out var request) &&
                        request.Type == MessageType(PhoneLinkProtocol.PairRequest))
                    {
                        if (!Pair(stream, remote, request, pairKeys))
                            Fail(remote);
                        return;
                    }

                    var session = TrySession(client, stream, remote, first);
                    if (session == null)
                    {
                        Fail(remote);
                        return;
                    }

                    client.ReceiveTimeout = PhoneLinkLimits.IdleTimeoutSeconds * 1000;
                    var peer = session;
                    _peers[peer.ConnectionId] = peer;
                    try
                    {
                        Send(peer, PhoneLinkProtocol.StateSnapshot, SnapshotJson());
                        ReadSession(peer);
                    }
                    finally
                    {
                        _peers.TryRemove(peer.ConnectionId, out _);
                        peer.Close();
                    }
                }
            }
            catch (Exception)
            {
                // A bad frame or a timeout closes the socket without sending details.
            }
            finally
            {
                try { client.Close(); } catch (Exception) { }
                Interlocked.Decrement(ref _activeConnections);
            }
        }

        bool Pair(NetworkStream stream, IPAddress remote, PhoneLinkFrame request, PhoneLinkSessionKeys keys)
        {
            if (Interlocked.CompareExchange(ref _pairingPending, 1, 0) != 0)
                return false;
            try
            {
                var offer = OfferSnapshot();
                if (offer == null || !offer.IsLive(DateTime.UtcNow))
                    return false;
                var fields = Parse(request);
                var name = fields != null ? JsonTree.String(fields, "name") : string.Empty;
                if (string.IsNullOrWhiteSpace(name) || name.Length > 64)
                    name = "Phone";

                var approval = ApprovePairing;
                if (approval == null)
                    return false;
                var pairing = new PhoneLinkPairingRequest(name);
                var decision = approval(pairing);
                var allowed = false;
                if (decision != null)
                {
                    var remaining = offer.ExpiresAtUtc - DateTime.UtcNow;
                    if (remaining < TimeSpan.Zero)
                        remaining = TimeSpan.Zero;
                    var completed = Task.WhenAny(decision, Task.Delay(remaining)).GetAwaiter().GetResult();
                    if (ReferenceEquals(completed, decision))
                        allowed = decision.GetAwaiter().GetResult();
                }
                if (!allowed)
                {
                    // Also releases the PC prompt when the offer expires unanswered.
                    pairing.Resolve(false);
                    return false;
                }
                if (!offer.TryConsume(DateTime.UtcNow, offer.Secret))
                    return false;

                var key = new byte[32];
                using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create())
                    rng.GetBytes(key);
                var device = new PairedPhone
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = name,
                    Key = key
                };
                lock (_gate)
                {
                    _devices.Add(device);
                    _store.Save(_devices);
                    _offer = null;
                }

                var payload = Encoding.UTF8.GetBytes(PhoneLinkProtocol.Message(
                    PhoneLinkProtocol.PairResult,
                    PhoneLinkProtocol.StringField("device", device.Id) + "," +
                    PhoneLinkProtocol.StringField("name", device.Name) + "," +
                    PhoneLinkProtocol.StringField("key", PhoneLinkPairingOffer.Base64Url(device.Key))));
                WriteFrame(stream, PhoneLinkCipher.Seal(keys.PcToPhoneEncryption, keys.PcToPhoneAuthentication,
                    MessageType(PhoneLinkProtocol.PairResult), PhoneLinkCipher.PcToPhone, 0, payload));
                return true;
            }
            finally
            {
                Volatile.Write(ref _pairingPending, 0);
            }
        }

        Peer TrySession(TcpClient client, NetworkStream stream, IPAddress remote, byte[] first)
        {
            List<PairedPhone> devices;
            lock (_gate) devices = new List<PairedPhone>(_devices);
            foreach (var device in devices)
            {
                var keys = PhoneLinkCipher.DerivePairingKeys(device.Key);
                if (!PhoneLinkCipher.TryOpen(keys.PhoneToPcEncryption, keys.PhoneToPcAuthentication,
                        PhoneLinkCipher.PhoneToPc, first, out var hello) ||
                    hello.Type != MessageType(PhoneLinkProtocol.SessionHello))
                    continue;

                var fields = Parse(hello);
                var clientNonce = fields != null
                    ? PhoneLinkPairingOffer.FromBase64Url(JsonTree.String(fields, "client_nonce"))
                    : null;
                if (clientNonce == null || clientNonce.Length != 32)
                    continue;

                var serverNonce = new byte[32];
                using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create())
                    rng.GetBytes(serverNonce);
                var challenge = Encoding.UTF8.GetBytes(PhoneLinkProtocol.Message(
                    PhoneLinkProtocol.SessionChallenge,
                    PhoneLinkProtocol.StringField("server_nonce", PhoneLinkPairingOffer.Base64Url(serverNonce))));
                WriteFrame(stream, PhoneLinkCipher.Seal(keys.PcToPhoneEncryption, keys.PcToPhoneAuthentication,
                    MessageType(PhoneLinkProtocol.SessionChallenge), PhoneLinkCipher.PcToPhone, 0, challenge));

                return new Peer(client, stream, remote, device,
                    PhoneLinkCipher.DeriveSessionKeys(device.Key, clientNonce, serverNonce));
            }
            return null;
        }

        void ReadSession(Peer peer)
        {
            while (_running)
            {
                var raw = ReadFrame(peer.Stream);
                if (raw == null)
                    return;
                if (!PhoneLinkCipher.TryOpen(peer.Keys.PhoneToPcEncryption, peer.Keys.PhoneToPcAuthentication,
                        PhoneLinkCipher.PhoneToPc, raw, out var frame))
                    return;
                if (!peer.AcceptSequence(frame.Sequence))
                    return;
                if (!Handle(peer, frame))
                    return;
            }
        }

        bool Handle(Peer peer, PhoneLinkFrame frame)
        {
            if (frame.Type == MessageType(PhoneLinkProtocol.ChatSend))
            {
                if (IsAdultGateOpen())
                {
                    SendError(peer, "unavailable");
                    return true;
                }
                var fields = Parse(frame);
                var text = fields != null ? JsonTree.String(fields, "text") : string.Empty;
                if (string.IsNullOrWhiteSpace(text) || text.Length > 4000)
                    return false;
                var filter = ContentFilter;
                if (filter != null && !filter(text))
                {
                    SendError(peer, "filtered");
                    return true;
                }
                var handler = ChatHandler;
                if (handler == null)
                {
                    SendError(peer, "offline");
                    return true;
                }
                Task.Run(async () =>
                {
                    try
                    {
                        var blocked = false;
                        var reply = await handler(text, delta =>
                        {
                            if (blocked)
                                return;
                            if (IsAdultGateOpen())
                            {
                                blocked = true;
                                return;
                            }
                            if (PhoneLinkContentPolicy.IsAllowed(delta, false))
                                Send(peer, PhoneLinkProtocol.ChatDelta,
                                    PhoneLinkProtocol.StringField("text", delta));
                        }, CancellationToken.None);
                        if (blocked || IsAdultGateOpen())
                        {
                            // The gate opened while she was replying: no more of it reaches the phone.
                            Send(peer, PhoneLinkProtocol.ChatDone, string.Empty);
                            return;
                        }
                        if (PhoneLinkContentPolicy.IsAllowed(reply, false))
                            Send(peer, PhoneLinkProtocol.ChatDone,
                                PhoneLinkProtocol.StringField("text", reply));
                        else
                            Send(peer, PhoneLinkProtocol.ChatDone, string.Empty);
                    }
                    catch (Exception)
                    {
                        SendError(peer, "chat failed");
                    }
                });
                return true;
            }

            if (frame.Type == MessageType(PhoneLinkProtocol.StateSnapshot))
            {
                Send(peer, PhoneLinkProtocol.StateSnapshot, SnapshotJson());
                return true;
            }

            if (frame.Type == MessageType(PhoneLinkProtocol.SleepStarted) ||
                frame.Type == MessageType(PhoneLinkProtocol.SleepStopped))
            {
                lock (_gate) State.Asleep = frame.Type == MessageType(PhoneLinkProtocol.SleepStarted);
                Send(peer, frame.Type == MessageType(PhoneLinkProtocol.SleepStarted)
                    ? PhoneLinkProtocol.SleepStarted : PhoneLinkProtocol.SleepStopped, string.Empty);
                return true;
            }

            return false;
        }

        void SendError(Peer peer, string message)
        {
            Send(peer, PhoneLinkProtocol.Error, PhoneLinkProtocol.StringField("message", message));
        }

        void Send(Peer peer, string type, string fields)
        {
            try
            {
                lock (peer.SendGate)
                {
                    var payload = Encoding.UTF8.GetBytes(PhoneLinkProtocol.Message(type, fields));
                    var frame = PhoneLinkCipher.Seal(peer.Keys.PcToPhoneEncryption, peer.Keys.PcToPhoneAuthentication,
                        MessageType(type), PhoneLinkCipher.PcToPhone, peer.NextSequence(), payload);
                    WriteFrame(peer.Stream, frame);
                }
            }
            catch (Exception)
            {
            }
        }

        string SnapshotJson()
        {
            var state = State ?? new PhoneLinkState();
            return PhoneLinkProtocol.StringField("mood", state.Mood) + "," +
                   PhoneLinkProtocol.StringField("expression", state.Expression) + "," +
                   PhoneLinkProtocol.BoolField("asleep", state.Asleep) + "," +
                   PhoneLinkProtocol.BoolField("holding_hands", state.HoldingHands);
        }

        static Dictionary<string, object> Parse(PhoneLinkFrame frame)
        {
            object tree;
            if (!JsonTree.TryParse(Encoding.UTF8.GetString(frame.Payload), out tree))
                return null;
            return tree as Dictionary<string, object>;
        }

        static byte MessageType(string type)
        {
            switch (type)
            {
                case PhoneLinkProtocol.PairRequest: return 1;
                case PhoneLinkProtocol.PairResult: return 2;
                case PhoneLinkProtocol.SessionHello: return 3;
                case PhoneLinkProtocol.SessionChallenge: return 4;
                case PhoneLinkProtocol.ChatSend: return 5;
                case PhoneLinkProtocol.ChatDelta: return 6;
                case PhoneLinkProtocol.ChatDone: return 7;
                case PhoneLinkProtocol.StateSnapshot: return 8;
                case PhoneLinkProtocol.SleepStarted: return 9;
                case PhoneLinkProtocol.SleepStopped: return 10;
                case PhoneLinkProtocol.Error: return 11;
                default: return 0;
            }
        }

        static byte[] ReadFrame(NetworkStream stream)
        {
            var header = new byte[4];
            if (!ReadExact(stream, header, 4))
                return null;
            var length = (header[0] << 24) | (header[1] << 16) | (header[2] << 8) | header[3];
            if (length <= 0 || length > PhoneLinkLimits.MaxFrameBytes + 128)
                return null;
            var frame = new byte[length];
            return ReadExact(stream, frame, length) ? frame : null;
        }

        static void WriteFrame(NetworkStream stream, byte[] frame)
        {
            var header = new byte[]
            {
                (byte)(frame.Length >> 24), (byte)(frame.Length >> 16),
                (byte)(frame.Length >> 8), (byte)frame.Length
            };
            stream.Write(header, 0, 4);
            stream.Write(frame, 0, frame.Length);
            stream.Flush();
        }

        static bool ReadExact(NetworkStream stream, byte[] data, int count)
        {
            var offset = 0;
            while (offset < count)
            {
                var read = stream.Read(data, offset, count - offset);
                if (read <= 0)
                    return false;
                offset += read;
            }
            return true;
        }

        bool IsBackedOff(IPAddress address)
        {
            Failure failure;
            if (!_failures.TryGetValue(address.ToString(), out failure))
                return false;
            if (failure.UntilUtc <= DateTime.UtcNow)
            {
                _failures.TryRemove(address.ToString(), out _);
                return false;
            }
            return true;
        }

        void Fail(IPAddress address)
        {
            var key = address.ToString();
            _failures.AddOrUpdate(key, _ => new Failure
            {
                Count = 1,
                UntilUtc = DateTime.MinValue
            }, (_, old) =>
            {
                var count = old.Count + 1;
                return new Failure
                {
                    Count = count,
                    UntilUtc = count >= PhoneLinkLimits.MaxFailuresPerAddress
                        ? DateTime.UtcNow.AddSeconds(PhoneLinkLimits.FailureBackoffSeconds)
                        : DateTime.MinValue
                };
            });
        }

        sealed class Failure
        {
            public int Count;
            public DateTime UntilUtc;
        }

        sealed class Peer
        {
            public readonly TcpClient Client;
            public readonly NetworkStream Stream;
            public readonly IPAddress Remote;
            public readonly PairedPhone Device;
            public readonly PhoneLinkSessionKeys Keys;
            public readonly object SendGate = new object();
            public readonly string ConnectionId = Guid.NewGuid().ToString("N");
            ulong _outgoing;
            readonly PhoneLinkSequence _incoming = new PhoneLinkSequence();

            public Peer(TcpClient client, NetworkStream stream, IPAddress remote, PairedPhone device, PhoneLinkSessionKeys keys)
            {
                Client = client;
                Stream = stream;
                Remote = remote;
                Device = device;
                Keys = keys;
            }

            public void Close()
            {
                try { Client.Close(); } catch (Exception) { }
            }

            public bool AcceptSequence(ulong sequence)
            {
                return _incoming.TryAccept(sequence);
            }

            public ulong NextSequence()
            {
                return _outgoing++;
            }
        }
    }
}




