#!/usr/bin/env python3
"""Check the Google Play listing (fastlane/metadata/android) and release consistency.

- Play limits: title 30, short description 80, full description 4000, release notes 500
  characters (counted as Unicode code points, as Play Console does for these fields).
- Play's metadata policy: no ranking or price claims ("best", "#1", "free", "top") and no
  emoji in the title or short description; every locale has every file.
- Images (Day 27, drawn by android/.../StoreAssetsTest.kt): per locale a 512 x 512 PNG icon
  (at most 1 MB), a 1024 x 500 feature graphic and 4 to 8 phone screenshots, both without
  alpha, screenshot sides 1080 to 3840 px and at most 2:1. Google's own page could not be read
  from the build machine; these follow the limits quoted by guides in 2026 and are on the
  strict side (4 screenshots of at least 1080 px is what makes a listing eligible to be featured).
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


def png_info(p: Path) -> tuple[int, int, bool] | None:
    """(width, height, has alpha) from a PNG's chunks, or None if it is not a PNG."""
    data = p.read_bytes()
    if data[:8] != b"\x89PNG\r\n\x1a\n" or data[12:16] != b"IHDR":
        return None
    width, height = int.from_bytes(data[16:20], "big"), int.from_bytes(data[20:24], "big")
    alpha = data[25] in (4, 6)
    pos = 8
    while pos + 8 <= len(data):
        length, kind = int.from_bytes(data[pos:pos + 4], "big"), data[pos + 4:pos + 8]
        alpha = alpha or kind == b"tRNS"
        if kind == b"IEND":
            break
        pos += 12 + length
    return width, height, alpha


def image_problems(root: Path = LISTING) -> list[str]:
    out = []
    for locale in LOCALES:
        images = root / locale / "images"
        wanted = {"icon.png": (512, 512, None), "featureGraphic.png": (1024, 500, False)}
        for name, (w, h, alpha_ok) in wanted.items():
            p = images / name
            info = png_info(p) if p.exists() else None
            if info is None:
                out.append(f"{locale}/images/{name}: missing or not a PNG")
            elif info[:2] != (w, h):
                out.append(f"{locale}/images/{name}: {info[0]} x {info[1]}, should be {w} x {h}")
            elif alpha_ok is False and info[2]:
                out.append(f"{locale}/images/{name}: has an alpha channel; Play wants none")
        icon = images / "icon.png"
        if icon.exists() and icon.stat().st_size > 1024 * 1024:
            out.append(f"{locale}/images/icon.png: larger than 1 MB")
        shots = sorted((images / "phoneScreenshots").glob("*")) if (images / "phoneScreenshots").exists() else []
        if not 4 <= len(shots) <= 8:
            out.append(f"{locale}/images/phoneScreenshots: {len(shots)} screenshots, want 4 to 8")
        for shot in shots:
            info = png_info(shot)
            if info is None:
                out.append(f"{locale}/images/phoneScreenshots/{shot.name}: not a PNG")
                continue
            w, h, alpha = info
            if alpha:
                out.append(f"{locale}/images/phoneScreenshots/{shot.name}: has an alpha channel")
            if min(w, h) < 1080 or max(w, h) > 3840 or max(w, h) > 2 * min(w, h):
                out.append(f"{locale}/images/phoneScreenshots/{shot.name}: {w} x {h}; sides 1080 to 3840 px, at most 2:1")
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


CONTACT = re.compile(r"^যোগাযোগ: (\S+@\S+\.\w+)", re.M)


def contact_problems(text: str | None = None) -> list[str]:
    """Play refuses a privacy policy without a way to reach the developer: the Bengali page and
    the English summary must both carry the same address, and no placeholder may remain."""
    text = text if text is not None else (ROOT / "docs/PRIVACY_POLICY.md").read_text(encoding="utf-8")
    m = CONTACT.search(text)
    if not m:
        return ["privacy policy has no contact email (line starting 'যোগাযোগ:')"]
    if f"Contact: {m.group(1)}" not in text:
        return [f"privacy policy English summary does not give the same contact ({m.group(1)})"]
    if re.search(r"\[(প্রকাশের আগে|to be added)", text):
        return ["privacy policy still has a placeholder to fill in before publishing"]
    return []


def main() -> int:
    problems = listing_problems() + image_problems() + version_problems() + contact_problems()
    for p in problems:
        print(p, file=sys.stderr)
    if not problems:
        print(f"store listing and images OK ({', '.join(LOCALES)}); privacy policy version {next(iter(policy_versions().values()))} everywhere")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
