#!/usr/bin/env python3
"""Check the Google Play listing (fastlane/metadata/android) and release consistency.

- Play limits: title 30, short description 80, full description 4000, release notes 500
  characters (counted as Unicode code points, as Play Console does for these fields).
- Play's metadata policy: no ranking or price claims ("best", "#1", "free", "top") and no
  emoji in the title or short description; every locale has every file.
- The privacy policy version in docs/PRIVACY_POLICY.md matches both apps' constants, so a
  changed policy always asks for consent again.
Exit 1 with a message per problem.
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
LISTING = ROOT / "fastlane" / "metadata" / "android"
LIMITS = {"title.txt": 30, "short_description.txt": 80, "full_description.txt": 4000}
NOTES_LIMIT = 500
LOCALES = ("en-US", "bn-BD")
BANNED = re.compile(r"(?i)\b(best|top|free|no\.?\s*1)\b|#1|সেরা|এক নম্বর|ফ্রি")
EMOJI = re.compile("[\U0001F300-\U0001FAFF☀-➿]")


def read(p: Path) -> str:
    return p.read_text(encoding="utf-8").rstrip("\n")


def listing_problems(root: Path = LISTING) -> list[str]:
    out = []
    for locale in LOCALES:
        d = root / locale
        for name, limit in LIMITS.items():
            p = d / name
            if not p.exists():
                out.append(f"{locale}/{name}: missing")
                continue
            text = read(p)
            if not text.strip():
                out.append(f"{locale}/{name}: empty")
            if len(text) > limit:
                out.append(f"{locale}/{name}: {len(text)} characters, limit {limit}")
            if name != "full_description.txt":
                if BANNED.search(text):
                    out.append(f"{locale}/{name}: ranking or price claim ({BANNED.search(text).group(0)!r}) is not allowed by Play's metadata policy")
                if EMOJI.search(text):
                    out.append(f"{locale}/{name}: no emoji in the title or short description")
        notes = sorted((d / "changelogs").glob("*.txt")) if (d / "changelogs").exists() else []
        if not notes:
            out.append(f"{locale}/changelogs: no release notes")
        for n in notes:
            if len(read(n)) > NOTES_LIMIT:
                out.append(f"{locale}/changelogs/{n.name}: {len(read(n))} characters, limit {NOTES_LIMIT}")
    return out


def policy_versions(root: Path = ROOT) -> dict[str, str | None]:
    def find(path: str, pattern: str) -> str | None:
        m = re.search(pattern, (root / path).read_text(encoding="utf-8"))
        return m.group(1) if m else None
    return {
        "docs/PRIVACY_POLICY.md": find("docs/PRIVACY_POLICY.md", r"সংস্করণ: `(\d{4}-\d{2}-\d{2})`"),
        "android UserSettings.kt": find("android/core/model/src/main/kotlin/io/github/dipro20debnath/nirapotta/core/model/UserSettings.kt", r'PRIVACY_POLICY_VERSION = "(\d{4}-\d{2}-\d{2})"'),
        "windows UserSettings.cs": find("windows/src/Nirapotta.Core/Settings/UserSettings.cs", r'Version = "(\d{4}-\d{2}-\d{2})"'),
    }


def version_problems() -> list[str]:
    v = policy_versions()
    if None in v.values() or len(set(v.values())) != 1:
        return ["privacy policy versions differ: " + ", ".join(f"{k}={x}" for k, x in v.items())]
    return []


def main() -> int:
    problems = listing_problems() + version_problems()
    for p in problems:
        print(p, file=sys.stderr)
    if not problems:
        print(f"store listing OK ({', '.join(LOCALES)}); privacy policy version {next(iter(policy_versions().values()))} everywhere")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
