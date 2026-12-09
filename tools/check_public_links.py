#!/usr/bin/env python3
"""Open, as a stranger would (no GitHub login), every project link the apps and the store
listing send people to, and say which ones work. Run it right after the repository is made
public (docs/PUBLIC_REPO_CHECK.md); while it is private every link answers 404.

The links come from the source, so the check follows any change:
- the privacy policy URL in both apps (Android PRIVACY_POLICY_URL, Windows PrivacyPolicy.Url),
- the Windows threat-feed URL (FeedUpdater.FeedUrl): optional, it exists only after the feed
  workflow has run with its two secrets (docs/RUNNING.md),
- the pages the release notes, installer and SECURITY.md point to.

Exit 1 when a required link does not answer 200.
"""
from __future__ import annotations

import re
import sys
import urllib.error
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
REPO = "https://github.com/dipro20debnath/Nirapotta"

SOURCES = {
    "Android privacy policy": ("android/core/model/src/main/kotlin/io/github/dipro20debnath/nirapotta/core/model/UserSettings.kt", r'PRIVACY_POLICY_URL = "([^"]+)"'),
    "Windows privacy policy": ("windows/src/Nirapotta.Core/Settings/UserSettings.cs", r'Url = "([^"]+)"'),
    "Windows threat feed": ("windows/src/Nirapotta.Service/FeedUpdater.cs", r'FeedUrl = "([^"]+)"'),
}
OPTIONAL = {"Windows threat feed"}
FIXED = {
    "Source code": REPO,
    "User guide": f"{REPO}/blob/HEAD/docs/USER_GUIDE.md",
    "SECURITY.md": f"{REPO}/blob/HEAD/SECURITY.md",
    "Issues": f"{REPO}/issues",
    "Releases": f"{REPO}/releases",
}


def links(root: Path = ROOT) -> dict[str, str]:
    out = {}
    for name, (path, pattern) in SOURCES.items():
        m = re.search(pattern, (root / path).read_text(encoding="utf-8"))
        if not m:
            raise SystemExit(f"{name}: no URL found in {path}")
        out[name] = m.group(1)
    return {**out, **FIXED}


def status(url: str) -> int | str:
    req = urllib.request.Request(url, method="GET", headers={"User-Agent": "link-check"})
    try:
        with urllib.request.urlopen(req, timeout=30) as r:
            return r.status
    except urllib.error.HTTPError as e:
        return e.code
    except OSError as e:
        return f"error: {e}"


def main() -> int:
    failed = 0
    for name, url in links().items():
        code = status(url)
        ok = code == 200
        note = "" if ok else (" (optional: needs the feed secrets)" if name in OPTIONAL else "")
        print(f"[{'OK  ' if ok else 'FAIL'}] {code}  {name}: {url}{note}")
        if not ok and name not in OPTIONAL:
            failed += 1
    if failed:
        print(f"{failed} required link(s) do not open for people without a GitHub login.")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
