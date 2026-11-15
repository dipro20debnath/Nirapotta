#!/usr/bin/env python3
"""Build, sign and verify Nirapotta's threat feed (feed.json + feed.json.sig).

The feed is a list of SHA-256 hashes of recent malware (abuse.ch MalwareBazaar) and
of malware-hosting domains (abuse.ch URLhaus). The apps download it and trust it only
if the ECDSA P-256 / SHA-256 signature matches the public key pinned in
data/feed-public-key.txt (see windows/src/Nirapotta.Core/Feed/ThreatFeed.cs).

  feed.py keygen --private-key feed-signing-key.pem    # once, on the maintainer's own computer
  feed.py build --bazaar recent.csv --urlhaus urls.csv [--previous old/feed.json] --out feed.json
  feed.py sign feed.json                                 # key PEM in env FEED_SIGNING_KEY
  feed.py verify feed.json [--public-key BASE64]         # default: data/feed-public-key.txt

Inputs are the abuse.ch v2 CSV exports (comment lines start with '#'). Only the hash
and the URL's host are kept; nothing else from the exports reaches the feed.
"""
from __future__ import annotations

import argparse
import base64
import csv
import datetime as dt
import io
import ipaddress
import json
import os
import re
import sys
from pathlib import Path
from urllib.parse import urlsplit

ROOT = Path(__file__).resolve().parent.parent
PUBLIC_KEY_FILE = ROOT / "data" / "feed-public-key.txt"
FORMAT = 1
MAX_HASHES = 20_000
MAX_DOMAINS = 20_000
MAX_BYTES = 4 * 1024 * 1024  # FeedVerifier.MaxBytes
LIFETIME = dt.timedelta(days=7)
MIN_HASHES = 10
SHA256 = re.compile(r"^[0-9a-f]{64}$")
DOMAIN = re.compile(r"^(?=.{1,253}$)([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z][a-z0-9-]{0,62}$")
# Hosts URLhaus lists because malware is parked there, but blocking them would break the
# web for everyone (file sharing, code hosting). The hash list covers those files.
SHARED_HOSTS = {
    "github.com", "raw.githubusercontent.com", "objects.githubusercontent.com", "gitlab.com",
    "bitbucket.org", "drive.google.com", "docs.google.com", "dropbox.com", "www.dropbox.com",
    "dl.dropboxusercontent.com", "onedrive.live.com", "1drv.ms", "cdn.discordapp.com",
    "media.discordapp.net", "pastebin.com", "t.me", "mediafire.com", "www.mediafire.com",
}


def _rows(text: str):
    lines = [line for line in text.splitlines() if line.strip() and not line.lstrip().startswith("#")]
    yield from csv.reader(io.StringIO("\n".join(lines)), skipinitialspace=True)


def hashes_from_bazaar(text: str) -> list[str]:
    """Every 64-hex field of every row, in file order (newest first in the export)."""
    out = []
    for row in _rows(text):
        out.extend(f.strip().lower() for f in row if SHA256.match(f.strip().lower()))
    return out


def domains_from_urlhaus(text: str) -> list[str]:
    """The host of the first URL in each row (the 'url' column; later ones are urlhaus_link)."""
    out = []
    for row in _rows(text):
        url = next((f.strip() for f in row if f.strip().lower().startswith(("http://", "https://"))), None)
        host = _host(url) if url else None
        if host:
            out.append(host)
    return out


def _host(url: str) -> str | None:
    try:
        host = (urlsplit(url).hostname or "").rstrip(".").lower()
        host = host.encode("idna").decode("ascii")
    except (ValueError, UnicodeError):
        return None
    if not host or host in SHARED_HOSTS or _is_ip(host) or not DOMAIN.match(host):
        return None
    return host


def _is_ip(host: str) -> bool:
    try:
        ipaddress.ip_address(host)
        return True
    except ValueError:
        return False


def _unique(items, limit: int) -> list[str]:
    seen, out = set(), []
    for item in items:
        if item not in seen:
            seen.add(item)
            out.append(item)
            if len(out) == limit:
                break
    return out


def build(hashes: list[str], domains: list[str], previous: dict | None, now: dt.datetime) -> dict:
    """New items first, then the previous feed's, de-duplicated and capped (oldest drop off)."""
    prev_h = previous.get("sha256", []) if previous else []
    prev_d = previous.get("domains", []) if previous else []
    version = int(now.timestamp())
    if previous and version <= previous.get("version", 0):
        version = previous["version"] + 1
    return {
        "format": FORMAT,
        "version": version,
        "generated": _iso(now),
        "expires": _iso(now + LIFETIME),
        "sources": [
            {"name": "abuse.ch MalwareBazaar", "url": "https://bazaar.abuse.ch/"},
            {"name": "abuse.ch URLhaus", "url": "https://urlhaus.abuse.ch/"},
        ],
        "sha256": _unique(list(hashes) + list(prev_h), MAX_HASHES),
        "domains": _unique(list(domains) + list(prev_d), MAX_DOMAINS),
    }


def _iso(t: dt.datetime) -> str:
    return t.astimezone(dt.timezone.utc).replace(microsecond=0).strftime("%Y-%m-%dT%H:%M:%SZ")


def serialize(feed: dict) -> bytes:
    return (json.dumps(feed, ensure_ascii=True, separators=(",", ":")) + "\n").encode("ascii")


def problems(feed: dict) -> list[str]:
    out = []
    if feed.get("format") != FORMAT:
        out.append(f"format must be {FORMAT}")
    if not isinstance(feed.get("version"), int) or feed["version"] <= 0:
        out.append("version must be a positive integer")
    bad_h = [h for h in feed.get("sha256", []) if not SHA256.match(h)]
    bad_d = [d for d in feed.get("domains", []) if not DOMAIN.match(d)]
    if bad_h:
        out.append(f"{len(bad_h)} malformed hashes, e.g. {bad_h[0]!r}")
    if bad_d:
        out.append(f"{len(bad_d)} malformed domains, e.g. {bad_d[0]!r}")
    if len(serialize(feed)) > MAX_BYTES:
        out.append(f"feed is larger than {MAX_BYTES} bytes")
    return out


# --- signing (needs the 'cryptography' package) -------------------------------------------

def _crypto():
    from cryptography.hazmat.primitives import hashes, serialization
    from cryptography.hazmat.primitives.asymmetric import ec
    return hashes, serialization, ec


def generate_key() -> tuple[bytes, str]:
    hashes, serialization, ec = _crypto()
    key = ec.generate_private_key(ec.SECP256R1())
    pem = key.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8, serialization.NoEncryption())
    return pem, public_key_of(pem)


def public_key_of(pem: bytes) -> str:
    _, serialization, _ = _crypto()
    key = serialization.load_pem_private_key(pem, password=None)
    spki = key.public_key().public_bytes(serialization.Encoding.DER, serialization.PublicFormat.SubjectPublicKeyInfo)
    return base64.b64encode(spki).decode("ascii")


def sign(data: bytes, pem: bytes) -> str:
    hashes, serialization, ec = _crypto()
    key = serialization.load_pem_private_key(pem, password=None)
    if not isinstance(key, ec.EllipticCurvePrivateKey) or key.curve.name != "secp256r1":
        raise ValueError("signing key must be an ECDSA P-256 private key")
    return base64.b64encode(key.sign(data, ec.ECDSA(hashes.SHA256()))).decode("ascii") + "\n"


def verify(data: bytes, signature: str, public_key: str) -> bool:
    from cryptography.exceptions import InvalidSignature
    hashes, serialization, ec = _crypto()
    try:
        key = serialization.load_der_public_key(base64.b64decode(public_key.strip(), validate=True))
        key.verify(base64.b64decode(signature.strip(), validate=True), data, ec.ECDSA(hashes.SHA256()))
        return True
    except (InvalidSignature, ValueError):
        return False


# --- command line ------------------------------------------------------------------------

def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = p.add_subparsers(dest="cmd", required=True)
    k = sub.add_parser("keygen", help="create a signing key (keep the file secret)")
    k.add_argument("--private-key", type=Path, required=True)
    b = sub.add_parser("build")
    b.add_argument("--bazaar", type=Path, required=True)
    b.add_argument("--urlhaus", type=Path, required=True)
    b.add_argument("--previous", type=Path)
    b.add_argument("--out", type=Path, required=True)
    s = sub.add_parser("sign")
    s.add_argument("feed", type=Path)
    v = sub.add_parser("verify")
    v.add_argument("feed", type=Path)
    v.add_argument("--public-key")
    a = p.parse_args(argv)

    if a.cmd == "keygen":
        if a.private_key.exists():
            print(f"{a.private_key} already exists; not overwriting", file=sys.stderr)
            return 1
        pem, public = generate_key()
        fd = os.open(a.private_key, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
        with os.fdopen(fd, "wb") as f:
            f.write(pem)
        print(f"Private key written to {a.private_key}. Put its contents in the GitHub secret FEED_SIGNING_KEY, then keep it offline.")
        print("Public key (put this line in data/feed-public-key.txt):")
        print(public)
        return 0

    if a.cmd == "build":
        hashes = hashes_from_bazaar(a.bazaar.read_text(encoding="utf-8", errors="replace"))
        domains = domains_from_urlhaus(a.urlhaus.read_text(encoding="utf-8", errors="replace"))
        if len(set(hashes)) < MIN_HASHES:
            print(f"only {len(set(hashes))} hashes in {a.bazaar}; refusing to publish (export failed?)", file=sys.stderr)
            return 1
        previous = json.loads(a.previous.read_text(encoding="utf-8")) if a.previous and a.previous.exists() else None
        feed = build(hashes, domains, previous, dt.datetime.now(dt.timezone.utc))
        errs = problems(feed)
        if errs:
            print("\n".join(errs), file=sys.stderr)
            return 1
        a.out.write_bytes(serialize(feed))
        print(f"feed {feed['version']}: {len(feed['sha256'])} hashes, {len(feed['domains'])} domains")
        return 0

    if a.cmd == "sign":
        pem = os.environ.get("FEED_SIGNING_KEY", "").encode("ascii")
        if not pem.strip():
            print("FEED_SIGNING_KEY is not set", file=sys.stderr)
            return 1
        data = a.feed.read_bytes()
        sig = sign(data, pem)
        Path(f"{a.feed}.sig").write_text(sig, encoding="ascii")
        print(f"signed {a.feed}; public key {public_key_of(pem)}")
        return 0

    public = a.public_key or PUBLIC_KEY_FILE.read_text(encoding="ascii").strip()
    if not public:
        print("no public key: data/feed-public-key.txt is empty", file=sys.stderr)
        return 1
    data = a.feed.read_bytes()
    sig_path = Path(f"{a.feed}.sig")
    if not sig_path.exists() or not verify(data, sig_path.read_text(encoding="ascii"), public):
        print(f"{a.feed}: signature does NOT match", file=sys.stderr)
        return 1
    errs = problems(json.loads(data))
    if errs:
        print("\n".join(errs), file=sys.stderr)
        return 1
    print(f"{a.feed}: signature OK")
    return 0


if __name__ == "__main__":
    sys.exit(main())
