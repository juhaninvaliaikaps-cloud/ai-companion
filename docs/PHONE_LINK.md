# Phone link (JUH-274)

The PC side of the Android companion. There is no phone app yet; this is the
server it will connect to, plus a Python test client.

## Scope

- Off by default. **App > Phone** turns it on.
- Listens only on the PC's private IPv4 address (10/8, 172.16/12 or
  192.168/16). It never binds all interfaces, never uses UPnP, port forwarding
  or a relay, and rejects non-private peers.
- QR pairing with a one-time secret that expires after **two minutes** or the
  first successful pairing.
- The PC shows `Pair <device>? Allow / Deny` in **App > Phone** before storing a
  device.
- Per-device keys are stored encrypted in the profile folder
  (`ProjectLeia/phone-link/devices.leia`).
- Every chat frame is encrypted and authenticated. Audio is not in milestone 1.

## Windows Firewall

The first time the server starts, Windows may show a firewall prompt for
`BackseatCatgirl.exe`. Allow **Private networks only**; do not allow Public.
The app does not open a public port and does not use UPnP.

If the prompt was dismissed, use **Windows Security > Firewall & network
protection > Allow an app through firewall** and add the player for Private
only. The listener is created only after the phone link is enabled, so the
prompt appears on first use rather than at every launch.

## Why TCP and AES-CBC/HMAC, not TLS

A Unity 6.6 Windows probe found:

- `TcpListener` works.
- `AesGcm` is present but throws `PlatformNotSupportedException`.
- `CertificateRequest.CreateSelfSigned` is present but throws
  `PlatformNotSupportedException`.
- `Aes` CBC, `HMACSHA256` and `RandomNumberGenerator.Fill` work.

The link therefore uses raw TCP and AES-256-CBC + HMAC-SHA256
(encrypt-then-MAC) with:

- separate encryption and MAC keys;
- separate phone-to-PC and PC-to-phone key pairs;
- a fresh 32-byte nonce from each side on every connection, mixed into the
  session keys;
- a sequence number that must advance by exactly one per direction;
- the MAC over version, type, direction, sequence, IV and ciphertext.

A previous session's recorded frames fail under the new session keys.

## Pairing

The Settings page shows a QR payload:

```text
happi://pair?v=1&host=192.168.1.20&port=47821&secret=<base64url>
```

The secret is one-time and short-lived. The phone's `pair.request` is encrypted
with keys derived from that secret. The PC displays the device name and only
stores the generated device key after **Allow**.

The prompt waits only until the QR secret expires. If nobody presses Allow or
Deny, the request is denied and the connection closes. While one request is
waiting, a second request is refused instead of replacing the first prompt.

When the QR expires, **App > Phone** shows `Expired, tap to refresh` and a
**New pairing code** button. Make a new code after a DHCP address change too.

## 18+ gate

The gate is read live, not copied at startup:

- Every `chat.send` is checked first. While the gate is open the phone gets
  `{"type":"error","message":"unavailable"}` and no reply.
- Every reply piece and the final reply re-check the gate. If the gate opens
  while she is answering, no further reply text goes to the phone; the stream
  ends with an empty `chat.done`.
- The keyword list is only an extra barrier. The live gate is the rule.

## QA / test client

Build or run a **development** player with a data folder so no QA run touches
the real profile:

```powershell
BackseatCatgirl.exe --data-folder=E:\qa\phone-link\data `
  --phone-link-enable --phone-link-auto-allow `
  --phone-link-pair-file=E:\qa\phone-link\pairing.txt `
  --ribbon-ui
```

`--phone-link-auto-allow`, `--phone-link-enable` and
`--phone-link-pair-file` are development-only. A release build ignores them
even if the arguments are present; production uses the Allow/Deny prompt and
the QR shown in Settings.

The Python client requires `cryptography`:

```powershell
python -m pip install cryptography
$payload = Get-Content E:\qa\phone-link\pairing.txt -Raw
python tools/phone-link/client.py --payload $payload --message "hi"
```

The client pairs, opens an encrypted session, sends `hi`, and prints
`chat.delta` / `chat.done` plus the state snapshot. It never writes the secret
or device key to disk.

## Protocol

Frames are a 4-byte big-endian length followed by an encrypted envelope.
Versioned types:

- phone to PC: `pair.request`, `session.hello`, `chat.send`,
  `state.snapshot` request, `sleep.started`, `sleep.stopped`
- PC to phone: `pair.result`, `session.challenge`, `chat.delta`, `chat.done`,
  `state.snapshot`, `sleep.started`, `sleep.stopped`, `error`

Limits: 64 KB maximum frame, at most two concurrent connections, a five-second
handshake timeout, a 60-second idle timeout, and a 30-second back-off after
five failed MAC or pairing attempts from one address. A bad frame closes the
connection without a detailed error.

## Wipe and export

`ProjectLeia/phone-link/devices.leia` holds the paired phones' keys. It is part
of **Wipe my data** and is deleted. Export leaves it out, like `secrets.json`;
the exported folder never carries a phone key. Removing a device in Settings
also closes any live session for that device immediately.

## Privacy

- The live 18+ gate is checked at the server for every message and reply piece.
- Private mode remains on the PC and never goes through a cloud provider.
- Logs contain counts and device ids only; message text, secrets and keys are
  never logged.
