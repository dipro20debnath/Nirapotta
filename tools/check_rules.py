#!/usr/bin/env python3
"""Validate data/rules/*.json: unique ids, known severities and match keys,
compilable regexes, and Bengali + English text for every rule that shows its own text."""
from __future__ import annotations

import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SEVERITIES = {"critical", "high", "medium", "low"}
ANDROID_KEYS = {"ioc", "iocBy", "mfs", "device", "source", "granted", "requested", "system"}
WINDOWS_KEYS = {"location", "imageIn", "exe", "argsMatch", "missing", "unquotedSpace", "signature", "knownBad", "check", "status"}
SOURCES = {"PlayStore", "OtherStore", "PreInstalled", "Sideloaded", "Unknown"}
CAPABILITIES = {"Accessibility", "DeviceAdmin", "NotificationListener", "Overlay", "Sms"}
LOCATIONS = {"RunKey", "StartupFolder", "ScheduledTask", "Service", "Process"}
SIGNATURES = {"Unknown", "Valid", "NotSigned", "Invalid", "Untrusted"}
FOLDERS = {"temp", "downloads", "userprofile", "programdata", "programfiles", "windows"}
CHECKS = {"antivirus", "defender", "firewall", "windows-version", "windows-update", "bitlocker", "uac", "secure-boot", "controlled-folders", "defender-exclusions"}
STATUSES = {"Pass", "Warning", "Fail", "NotApplicable", "Unknown"}


def problems(doc: dict) -> list[str]:
    out, seen = [], set()
    platform = doc.get("platform")
    keys = ANDROID_KEYS if platform == "android" else WINDOWS_KEYS
    for k in ("critical", "high", "medium", "low", "perRuleMaxCount", "capWhenCritical", "capWhenHigh"):
        if not isinstance(doc.get("scoring", {}).get(k), int):
            out.append(f"scoring.{k} missing")
    for r in doc.get("rules", []):
        rid = r.get("id", "?")
        if rid in seen:
            out.append(f"{rid}: duplicate id")
        seen.add(rid)
        if r.get("severity") not in SEVERITIES:
            out.append(f"{rid}: bad severity {r.get('severity')}")
        m = r.get("match") or {}
        if not m:
            out.append(f"{rid}: empty match")
        for k in m:
            if k not in keys:
                out.append(f"{rid}: unknown match key {k}")
        for s in m.get("source", []):
            if s not in SOURCES:
                out.append(f"{rid}: unknown source {s}")
        for c in m.get("granted", []) + m.get("requested", []):
            if c not in CAPABILITIES:
                out.append(f"{rid}: unknown capability {c}")
        for l in m.get("location", []):
            if l not in LOCATIONS:
                out.append(f"{rid}: unknown location {l}")
        for sig in m.get("signature", []):
            if sig not in SIGNATURES:
                out.append(f"{rid}: unknown signature status {sig}")
        for f in m.get("imageIn", []):
            if f not in FOLDERS:
                out.append(f"{rid}: unknown folder {f}")
        for rx in m.get("argsMatch", []):
            try:
                re.compile(rx)
            except re.error as e:
                out.append(f"{rid}: bad regex {rx!r}: {e}")
        if "check" in m:
            if m["check"] not in CHECKS or m.get("status") not in STATUSES:
                out.append(f"{rid}: unknown check/status")
            continue  # check rules reuse the app's text
        for field in ("title", "why", "fix"):
            for lang in ("bn", "en"):
                if not (r.get(field) or {}).get(lang, "").strip():
                    out.append(f"{rid}: missing {field}.{lang}")
    return out


def main() -> int:
    found = []
    for path in sorted((ROOT / "data" / "rules").glob("*.json")):
        found += [f"{path.name}: {p}" for p in problems(json.loads(path.read_text(encoding="utf-8")))]
    for p in found:
        print(p, file=sys.stderr)
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main())
