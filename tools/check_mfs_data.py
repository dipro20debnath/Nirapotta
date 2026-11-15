#!/usr/bin/env python3
"""Validate data/mfs-apps.json. Exit 1 with a message for every problem.

Rules: package names look like Android package names; every hash is 64 lowercase
hex characters; a hash needs at least two pieces of evidence from different people
or phones (see docs/MFS_CERTS.md); packageVerified needs at least one evidence entry.
"""
from __future__ import annotations

import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SOURCE = ROOT / "data" / "mfs-apps.json"
PACKAGE = re.compile(r"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+$")
SHA256 = re.compile(r"^[0-9a-f]{64}$")


def problems(doc: dict) -> list[str]:
    out = []
    names = set()
    for app in doc.get("apps", []):
        name = app.get("name", "?")
        if name in names:
            out.append(f"{name}: duplicate entry")
        names.add(name)
        pkg = app.get("packageName")
        if pkg is not None and not PACKAGE.match(pkg):
            out.append(f"{name}: '{pkg}' is not a valid package name")
        if not app.get("namesToMatch"):
            out.append(f"{name}: namesToMatch is empty")
        evidence = app.get("evidence", [])
        for h in app.get("certSha256", []):
            if not SHA256.match(h):
                out.append(f"{name}: '{h}' is not 64 lowercase hex characters")
            confirmations = {e.get("collectedBy") for e in evidence if e.get("certSha256") == h}
            if len(confirmations) < 2:
                out.append(f"{name}: hash {h[:12]}… needs evidence from two different collectors, has {len(confirmations)}")
        if app.get("packageVerified") and not evidence:
            out.append(f"{name}: packageVerified is true but there is no evidence")
    return out


def main() -> int:
    found = problems(json.loads(SOURCE.read_text(encoding="utf-8")))
    for p in found:
        print(f"mfs-apps.json: {p}", file=sys.stderr)
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main())
