#!/usr/bin/env python3
"""Nirapotta's hash-chained event log: the reference implementation and checker.

Both apps keep a local log where every event carries the SHA-256 of the one before it,
so deleting or editing an event in the middle breaks the chain (docs/EVENT_LOG.md).

  event_chain.py verify export.json      # check a file exported from either app
  event_chain.py vectors                 # print data/schemas/event-chain-vectors.json

The hash of an event is SHA-256 over UTF-8 of
  "NIRAPOTTA-EVENT-1\\n" seq "\\n" ts "\\n" kind "\\n" severity "\\n" message "\\n" prev
where seq is decimal, ts the stored timestamp string, and prev the previous event's hash
(64 zeros for the first event). Only message may contain newlines; prev is always the
last 64 characters, so the encoding is unambiguous.
"""
from __future__ import annotations

import hashlib
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
VECTORS = ROOT / "data" / "schemas" / "event-chain-vectors.json"
GENESIS = "0" * 64
TAG = "NIRAPOTTA-EVENT-1"
SEVERITIES = ("info", "low", "medium", "high", "critical")
KIND = re.compile(r"^[a-z0-9][a-z0-9.-]{0,63}$")
HASH = re.compile(r"^[0-9a-f]{64}$")
FORMAT = "nirapotta-event-log"


def event_hash(seq: int, ts: str, kind: str, severity: str, message: str, prev: str) -> str:
    text = "\n".join([TAG, str(seq), ts, kind, severity, message, prev])
    return hashlib.sha256(text.encode("utf-8")).hexdigest()


def verify(events: list[dict], first_prev: str | None = GENESIS) -> tuple[bool, int, str]:
    """(ok, number of good events before the first problem, problem). first_prev None: trust the first event's prev."""
    prev = first_prev
    last_seq = 0
    for i, e in enumerate(events):
        where = f"event {i} (seq {e.get('seq')})"
        if not isinstance(e.get("seq"), int) or e["seq"] <= last_seq:
            return False, i, f"{where}: seq must increase"
        if e.get("severity") not in SEVERITIES:
            return False, i, f"{where}: unknown severity {e.get('severity')!r}"
        if not KIND.match(str(e.get("kind", ""))):
            return False, i, f"{where}: bad kind {e.get('kind')!r}"
        if not HASH.match(str(e.get("prev", ""))) or not HASH.match(str(e.get("hash", ""))):
            return False, i, f"{where}: prev and hash must be 64 hex characters"
        if prev is not None and e["prev"] != prev:
            return False, i, f"{where}: prev does not match the previous event (one was removed or changed)"
        expected = event_hash(e["seq"], e["ts"], e["kind"], e["severity"], e["message"], e["prev"])
        if e["hash"] != expected:
            return False, i, f"{where}: hash does not match its contents (the event was edited)"
        prev = e["hash"]
        last_seq = e["seq"]
    return True, len(events), ""


def verify_export(doc: dict) -> tuple[bool, str]:
    if doc.get("format") != FORMAT or doc.get("version") != 1:
        return False, f"not a {FORMAT} v1 file"
    events = doc.get("events", [])
    # An export may start after older events were removed by retention: then the first
    # event's prev is taken as given and the file says so in "chain.firstPrev".
    first_prev = doc.get("chain", {}).get("firstPrev", GENESIS)
    ok, good, problem = verify(events, first_prev)
    if not ok:
        return False, problem
    head = doc.get("chain", {}).get("head")
    actual = events[-1]["hash"] if events else first_prev
    if head != actual:
        return False, f"chain.head {head} is not the last event's hash {actual} (events missing at the end?)"
    return True, f"{good} events, chain intact, head {actual}"


def build_vectors() -> dict:
    raw = [
        (1, "2026-11-16T04:00:00.0000000+00:00", "service.started", "info", "Nirapotta service 0.1.0 started"),
        (2, "2026-11-16T04:05:12.1234567+00:00", "alert.logon-failures", "high",
         '{"user":"rina","count":"5","minutes":"10","source":"203.0.113.7"}'),
        (3, "2026-11-16T04:06:00.000Z", "scan.completed", "medium", "স্কোর ৪৯; ফাইন্ডিং: AND-010\nদ্বিতীয় লাইন"),
        (5, "2026-11-16T04:07:00.000Z", "consent.withdrawn", "info", ""),
    ]
    events, prev = [], GENESIS
    for seq, ts, kind, sev, msg in raw:
        h = event_hash(seq, ts, kind, sev, msg, prev)
        events.append({"seq": seq, "ts": ts, "kind": kind, "severity": sev, "message": msg, "prev": prev, "hash": h})
        prev = h
    return {
        "comment": "Shared test vectors: tools/event_chain.py, Android core:model EventChainTest and Windows EventChainTests must all agree. Regenerate with tools/event_chain.py vectors.",
        "genesis": GENESIS,
        "events": events,
    }


def main(argv: list[str]) -> int:
    if len(argv) == 2 and argv[0] == "verify":
        ok, message = verify_export(json.loads(Path(argv[1]).read_text(encoding="utf-8")))
        print(message, file=sys.stdout if ok else sys.stderr)
        return 0 if ok else 1
    if argv == ["vectors"]:
        print(json.dumps(build_vectors(), ensure_ascii=False, indent=1))
        return 0
    print(__doc__, file=sys.stderr)
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
