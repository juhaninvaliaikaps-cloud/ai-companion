#!/usr/bin/env python3
"""Pair with the Happi PC phone-link server and send one chat message.

The QR payload is pasted as text (the Settings page shows it):

    python tools/phone-link/client.py --payload "happi://pair?v=1&host=...&port=...&secret=..."

The PC must allow the pairing request unless it was started with the QA-only
--phone-link-auto-allow flag. No private key or message is written to disk.
"""
from __future__ import annotations

import argparse
import base64
import hashlib
import hmac
import json
import os
import socket
import struct
import sys
from urllib.parse import parse_qs, urlparse

from cryptography.hazmat.primitives import padding
from cryptography.hazmat.primitives.ciphers import Cipher, algorithms, modes

MAX_FRAME = 64 * 1024 + 128
PHONE_TO_PC = 1
PC_TO_PHONE = 2
TYPE = {
    "pair.request": 1, "pair.result": 2, "session.hello": 3, "session.challenge": 4,
    "chat.send": 5, "chat.delta": 6, "chat.done": 7, "state.snapshot": 8,
    "sleep.started": 9, "sleep.stopped": 10, "error": 11,
}
NAME = {v: k for k, v in TYPE.items()}


def b64url(data: bytes) -> str:
    return base64.urlsafe_b64encode(data).rstrip(b"=").decode("ascii")


def from_b64url(text: str) -> bytes:
    text += "=" * (-len(text) % 4)
    return base64.urlsafe_b64decode(text.encode("ascii"))


def kdf(master: bytes, label: str, client_nonce: bytes = b"", server_nonce: bytes = b"") -> bytes:
    return hmac.new(master, label.encode("ascii") + b"\0" + client_nonce + server_nonce, hashlib.sha256).digest()


def keys(master: bytes, client_nonce: bytes = b"", server_nonce: bytes = b"", scope: str = "pair") -> dict[str, bytes]:
    return {
        "phone_pc_enc": kdf(master, f"{scope}-phone-pc-enc", client_nonce, server_nonce),
        "phone_pc_mac": kdf(master, f"{scope}-phone-pc-mac", client_nonce, server_nonce),
        "pc_phone_enc": kdf(master, f"{scope}-pc-phone-enc", client_nonce, server_nonce),
        "pc_phone_mac": kdf(master, f"{scope}-pc-phone-mac", client_nonce, server_nonce),
    }


def pack(json_text: str, key_pair: dict[str, bytes], type_name: str, direction: int, sequence: int) -> bytes:
    plain = json_text.encode("utf-8")
    iv = os.urandom(16)
    padder = padding.PKCS7(128).padder()
    padded = padder.update(plain) + padder.finalize()
    cipher = Cipher(algorithms.AES(key_pair["phone_pc_enc" if direction == PHONE_TO_PC else "pc_phone_enc"]), modes.CBC(iv)).encryptor()
    body = cipher.update(padded) + cipher.finalize()
    header = bytes([1, TYPE[type_name], direction]) + sequence.to_bytes(8, "big") + iv
    mac = hmac.new(key_pair["phone_pc_mac" if direction == PHONE_TO_PC else "pc_phone_mac"], header + body, hashlib.sha256).digest()
    return header + body + mac


def unpack(frame: bytes, key_pair: dict[str, bytes], expected_direction: int) -> tuple[str, int, dict]:
    if len(frame) < 27 + 32 or frame[0] != 1 or frame[2] != expected_direction:
        raise ValueError("bad frame header")
    body_end = len(frame) - 32
    expected = hmac.new(
        key_pair["phone_pc_mac" if expected_direction == PHONE_TO_PC else "pc_phone_mac"],
        frame[:body_end], hashlib.sha256).digest()
    if not hmac.compare_digest(expected, frame[body_end:]):
        raise ValueError("bad MAC")
    sequence = int.from_bytes(frame[3:11], "big")
    iv = frame[11:27]
    cipher = Cipher(
        algorithms.AES(key_pair["phone_pc_enc" if expected_direction == PHONE_TO_PC else "pc_phone_enc"]),
        modes.CBC(iv)).decryptor()
    padded = cipher.update(frame[27:body_end]) + cipher.finalize()
    unpadder = padding.PKCS7(128).unpadder()
    plain = unpadder.update(padded) + unpadder.finalize()
    message = json.loads(plain.decode("utf-8"))
    return message.get("type", ""), sequence, message


def send_frame(sock: socket.socket, frame: bytes) -> None:
    sock.sendall(struct.pack(">I", len(frame)) + frame)


def recv_exact(sock: socket.socket, count: int) -> bytes:
    data = b""
    while len(data) < count:
        chunk = sock.recv(count - len(data))
        if not chunk:
            raise ConnectionError("closed")
        data += chunk
    return data


def recv_frame(sock: socket.socket) -> bytes:
    length = struct.unpack(">I", recv_exact(sock, 4))[0]
    if length <= 0 or length > MAX_FRAME:
        raise ValueError("frame too large")
    return recv_exact(sock, length)


def message(type_name: str, **fields) -> str:
    return json.dumps({"v": 1, "type": type_name, **fields}, separators=(",", ":"))


def parse_payload(text: str) -> tuple[str, int, bytes]:
    parsed = urlparse(text.strip())
    values = parse_qs(parsed.query)
    host = values.get("host", [""])[0]
    port = int(values.get("port", ["0"])[0])
    secret = from_b64url(values.get("secret", [""])[0])
    if not host or not port or len(secret) != 32:
        raise ValueError("the QR payload needs host, port and a 32-byte secret")
    return host, port, secret


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--payload", required=True, help="pasted happi://pair... QR text")
    parser.add_argument("--name", default="QA phone")
    parser.add_argument("--message", default="hi")
    parser.add_argument("--pair-only", action="store_true")
    args = parser.parse_args()

    host, port, secret = parse_payload(args.payload)
    pair_keys = keys(secret)
    with socket.create_connection((host, port), timeout=10) as sock:
        sock.settimeout(20)
        send_frame(sock, pack(message("pair.request", name=args.name), pair_keys, "pair.request", PHONE_TO_PC, 0))
        type_name, _, reply = unpack(recv_frame(sock), pair_keys, PC_TO_PHONE)
        if type_name != "pair.result":
            print("pairing denied", file=sys.stderr)
            return 2
        device_id = reply["device"]
        device_key = from_b64url(reply["key"])
        print(f"paired: {reply.get('name', args.name)} ({device_id})")
        if args.pair_only:
            return 0

    handshake_keys = keys(device_key)
    client_nonce = os.urandom(32)
    with socket.create_connection((host, port), timeout=10) as sock:
        sock.settimeout(30)
        send_frame(sock, pack(message("session.hello", device=device_id, client_nonce=b64url(client_nonce)),
                              handshake_keys, "session.hello", PHONE_TO_PC, 0))
        type_name, _, challenge = unpack(recv_frame(sock), handshake_keys, PC_TO_PHONE)
        if type_name != "session.challenge":
            print("session challenge missing", file=sys.stderr)
            return 2
        server_nonce = from_b64url(challenge["server_nonce"])
        session = keys(device_key, client_nonce, server_nonce, scope="session")
        outgoing = 0
        incoming = 0
        printed_delta = False
        send_frame(sock, pack(message("chat.send", text=args.message), session, "chat.send", PHONE_TO_PC, outgoing))
        outgoing += 1

        while True:
            type_name, sequence, body = unpack(recv_frame(sock), session, PC_TO_PHONE)
            if sequence != incoming:
                print("bad server sequence", file=sys.stderr)
                return 2
            incoming += 1
            if type_name == "chat.delta":
                print(body.get("text", ""), end="", flush=True)
                printed_delta = True
            elif type_name == "chat.done":
                if not printed_delta:
                    print(body.get("text", ""))
                else:
                    print()
                break
            elif type_name == "error":
                print(f"\nerror: {body.get('message', 'unknown')}", file=sys.stderr)
                return 2
            elif type_name == "state.snapshot":
                print(f"[state] {body.get('mood')} / {body.get('expression')}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())


