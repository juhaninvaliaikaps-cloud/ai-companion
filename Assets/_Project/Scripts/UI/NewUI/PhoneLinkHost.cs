using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AICompanion.Core;
using AICompanion.PhoneLink;
using AICompanion.Settings;
using AICompanion.UI;
using QRCoder;
using UnityEngine;

namespace AICompanion.NewUI
{
    /// <summary>
    /// Thin Unity host for the phone-link core. It owns the QR image, the approval prompt
    /// and the bridge to the existing chat panel; all protocol decisions stay in Core.
    /// </summary>
    public sealed class PhoneLinkHost : MonoBehaviour
    {
        bool _flagsReady;
        bool _autoAllow;
        bool _forceEnabled;
        string _pairFile;

        readonly ConcurrentQueue<Action> _main = new ConcurrentQueue<Action>();
        readonly StringBuilder _reply = new StringBuilder();
        bool _stripSquare;
        bool _stripAngle;
        CompanionSettings _settings;
        ChatPanel _chat;
        PhoneLinkServer _server;
        PhoneLinkPairingOffer _offer;
        TaskCompletionSource<string> _awaiting;
        Action<string> _delta;
        Texture2D _qr;

        public bool Running { get; private set; }
        public string Error { get; private set; }
        public string Address { get; private set; }
        public int Port { get; private set; }
        public PhoneLinkPairingRequest PendingPairing { get; private set; }
        public Texture2D QrTexture => _qr;
        public string PairingPayload { get; private set; }
        public bool PairingExpired => _offer != null && !_offer.IsLive(DateTime.UtcNow);
        public IReadOnlyList<PairedPhone> Devices => _server != null ? _server.Devices : Array.Empty<PairedPhone>();

        void Awake()
        {
            EnsureFlags();
        }

        void EnsureFlags()
        {
            if (_flagsReady)
                return;
            _flagsReady = true;
            // Unity forbids Application/Debug queries in a MonoBehaviour constructor or
            // static field initializer; Awake/Attach are the supported places.
            var development = Application.isEditor || Debug.isDebugBuild;
            var args = Environment.GetCommandLineArgs();
            _autoAllow = PhoneLinkDevFlags.Has(args, PhoneLinkDevFlags.AutoAllow, development);
            _forceEnabled = PhoneLinkDevFlags.Has(args, PhoneLinkDevFlags.Enable, development);
            _pairFile = PhoneLinkDevFlags.Value(args, PhoneLinkDevFlags.PairFilePrefix, development);
        }

        public void Attach(CompanionSettings settings, ChatPanel chat)
        {
            EnsureFlags();
            _settings = settings;
            _chat = chat;
            if (_forceEnabled || (_settings != null && _settings.PhoneLinkEnabled))
                SetEnabled(true);
        }

        public void SetEnabled(bool enabled)
        {
            EnsureFlags();
            if (enabled)
            {
                StartServer();
                return;
            }

            StopServer();
        }

        public void ResolvePairing(bool allow)
        {
            var pending = PendingPairing;
            PendingPairing = null;
            pending?.Resolve(allow);
            if (allow)
                RefreshPairing();
        }

        public void RefreshPairing()
        {
            if (_server == null)
                return;
            _offer = _server.CreatePairingOffer(DateTime.UtcNow);
            PairingPayload = _offer.Payload(Address, Port);
            BuildQr(PairingPayload);
            if (!string.IsNullOrEmpty(_pairFile))
            {
                try { File.WriteAllText(_pairFile, PairingPayload); } catch (Exception) { }
            }
        }

        public void RemoveDevice(string id)
        {
            _server?.RemoveDevice(id);
        }

        void StartServer()
        {
            if (Running)
                return;
            Error = null;
            var address = FindPrivateAddress();
            if (address == null)
            {
                Error = "No private Wi-Fi IPv4 address was found. Connect this PC to the home Wi-Fi.";
                return;
            }

            try
            {
                var path = Path.Combine(UserDataFolder.ApplicationData, "ProjectLeia", "phone-link", "devices.leia");
                _server = new PhoneLinkServer(path)
                {
                    AdultGateOpen = () => IntimateExpressions.Active,
                    ApprovePairing = request =>
                    {
                        if (_autoAllow)
                            return Task.FromResult(true);
                        PendingPairing = request;
                        request.Decision.ContinueWith(_ =>
                        {
                            if (ReferenceEquals(PendingPairing, request))
                                PendingPairing = null;
                        });
                        return request.Decision;
                    },
                    ChatHandler = HandleChat,
                    ContentFilter = text => PhoneLinkContentPolicy.IsAllowed(text, IntimateExpressions.Active)
                };
                _server.Start(address, 0);
                Address = address.ToString();
                Port = _server.BoundPort;
                Running = true;
                RefreshPairing();
            }
            catch (Exception ex)
            {
                Error = ex.Message;
                StopServer();
            }
        }

        void StopServer()
        {
            Running = false;
            PendingPairing = null;
            _awaiting?.TrySetCanceled();
            _awaiting = null;
            _delta = null;
            _reply.Length = 0;
            if (_chat != null)
                _chat.SetRawReplyObserver(null);
            _server?.Dispose();
            _server = null;
            if (_qr != null)
            {
                Destroy(_qr);
                _qr = null;
            }
            PairingPayload = null;
            Address = null;
            Port = 0;
        }

        void Update()
        {
            while (_main.TryDequeue(out var action))
                action();

            if (_awaiting != null && _chat != null && !_chat.TranscriptBusy)
            {
                _chat.SetRawReplyObserver(null);
                var text = Clean(_reply.ToString());
                _reply.Length = 0;
                var done = _awaiting;
                _awaiting = null;
                _delta = null;
                done.TrySetResult(text);
            }
        }

        Task<string> HandleChat(string text, Action<string> delta, CancellationToken token)
        {
            var completion = new TaskCompletionSource<string>();
            _main.Enqueue(() =>
            {
                if (_chat == null)
                {
                    completion.TrySetException(new InvalidOperationException("Chat is not ready."));
                    return;
                }
                if (_chat.TranscriptBusy)
                {
                    completion.TrySetException(new InvalidOperationException("She is already replying."));
                    return;
                }

                _reply.Length = 0;
                _stripSquare = false;
                _stripAngle = false;
                _delta = delta;
                _waiting = completion;
                _chat.SetRawReplyObserver(OnRaw);
                if (!_chat.SubmitUserText(text))
                {
                    _chat.SetRawReplyObserver(null);
                    _waiting = null;
                    _delta = null;
                    completion.TrySetException(new InvalidOperationException("The chat did not accept the message."));
                }
            });
            return completion.Task;
        }

        void OnRaw(string raw)
        {
            var clean = FilterChunk(raw);
            _reply.Append(clean);
            if (_delta != null && !string.IsNullOrEmpty(clean) &&
                PhoneLinkContentPolicy.IsAllowed(clean, IntimateExpressions.Active))
                _delta(clean);
        }

        string FilterChunk(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            var builder = new StringBuilder(text.Length);
            foreach (var c in text)
            {
                if (c == '[') { _stripSquare = true; continue; }
                if (c == ']' && _stripSquare) { _stripSquare = false; continue; }
                if (c == '<') { _stripAngle = true; continue; }
                if (c == '>' && _stripAngle) { _stripAngle = false; continue; }
                if (!_stripSquare && !_stripAngle) builder.Append(c);
            }
            return builder.ToString();
        }

        string Clean(string text)
        {
            _stripSquare = false;
            _stripAngle = false;
            return FilterChunk(text).Trim();
        }

        void BuildQr(string payload)
        {
            if (_qr != null)
                Destroy(_qr);
            try
            {
                using (var generator = new QRCodeGenerator())
                using (var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q))
                using (var png = new PngByteQRCode(data))
                {
                    // Keep the white quiet zone around the code: scanners need it.
                    var bytes = png.GetGraphic(8, true);
                    _qr = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    _qr.LoadImage(bytes);
                    // Hard module edges when the UI scales the image.
                    _qr.filterMode = FilterMode.Point;
                    _qr.wrapMode = TextureWrapMode.Clamp;
                }
            }
            catch (Exception)
            {
                _qr = null;
            }
        }

        static IPAddress FindPrivateAddress()
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;
                foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
                {
                    var address = unicast.Address;
                    if (address.AddressFamily == AddressFamily.InterNetwork &&
                        PhoneLinkPrivateAddress.IsPrivate(address))
                        return address;
                }
            }
            return null;
        }

        TaskCompletionSource<string> _waiting
        {
            get => _awaiting;
            set => _awaiting = value;
        }
    }
}





