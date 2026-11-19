#!/usr/bin/env python3
"""Draws Nirapotta's Windows app icon (the shield from MainWindow.xaml with a check mark).

The shield outline is the same path the app draws, the colour is the design token
"primary" (light). Writes a multi-size .ico for the app, the setup program and the Start menu.

    python3 tools/app_icon.py              # writes windows/src/Nirapotta.App/Assets/Nirapotta.ico
    python3 tools/app_icon.py out.ico      # somewhere else

Needs Pillow. Part of Nirapotta, GPL-3.0.
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
DEFAULT_OUT = ROOT / "windows/src/Nirapotta.App/Assets/Nirapotta.ico"
SIZES = [16, 20, 24, 32, 40, 48, 64, 256]
SUPERSAMPLE = 4

# MainWindow.xaml ShieldPath: M23,2 L43,9 V25 C43,38 34,46 23,50 C12,46 3,38 3,25 V9 Z (46 x 52 box)
BOX_W, BOX_H = 46.0, 52.0


def _cubic(p0, p1, p2, p3, steps=48):
    for i in range(1, steps + 1):
        t = i / steps
        u = 1 - t
        yield (
            u**3 * p0[0] + 3 * u * u * t * p1[0] + 3 * u * t * t * p2[0] + t**3 * p3[0],
            u**3 * p0[1] + 3 * u * u * t * p1[1] + 3 * u * t * t * p2[1] + t**3 * p3[1],
        )


def shield_outline() -> list[tuple[float, float]]:
    points = [(23, 2), (43, 9), (43, 25)]
    points += _cubic((43, 25), (43, 38), (34, 46), (23, 50))
    points += _cubic((23, 50), (12, 46), (3, 38), (3, 25))
    points += [(3, 9)]
    return points


def primary_colour() -> str:
    tokens = json.loads((ROOT / "design/design-tokens.json").read_text(encoding="utf-8"))
    return _find(tokens, "primary")["light"]


def _find(node, key):
    if isinstance(node, dict):
        if key in node and isinstance(node[key], dict) and "light" in node[key]:
            return node[key]
        for value in node.values():
            found = _find(value, key)
            if found is not None:
                return found
    return None


def draw(size: int, colour: str) -> Image.Image:
    big = size * SUPERSAMPLE
    image = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    g = ImageDraw.Draw(image)
    # Fit the 46 x 52 shield in the square with a small margin, centred.
    margin = big * 0.04
    scale = (big - 2 * margin) / BOX_H
    dx = (big - BOX_W * scale) / 2
    dy = margin

    def at(p):
        return (dx + p[0] * scale, dy + p[1] * scale)

    g.polygon([at(p) for p in shield_outline()], fill=colour)
    # Check mark, thicker at small sizes so it stays visible at 16 px.
    width = max(2.0, (6.5 if size <= 24 else 5.0) * scale)
    check = [at((13, 26)), at((20, 33)), at((33, 18))]
    g.line(check, fill="white", width=round(width), joint="curve")
    for end in (check[0], check[-1]):
        r = width / 2
        g.ellipse((end[0] - r, end[1] - r, end[0] + r, end[1] + r), fill="white")
    return image.resize((size, size), Image.Resampling.LANCZOS)


def main(argv: list[str]) -> int:
    out = Path(argv[0]) if argv else DEFAULT_OUT
    out.parent.mkdir(parents=True, exist_ok=True)
    colour = primary_colour()
    images = [draw(s, colour) for s in SIZES]
    images[-1].save(out, format="ICO", sizes=[(s, s) for s in SIZES], append_images=images[:-1])
    print(f"{out.relative_to(ROOT) if out.is_relative_to(ROOT) else out}: {', '.join(map(str, SIZES))} px, {colour}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
