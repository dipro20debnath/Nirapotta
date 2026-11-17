#!/usr/bin/env python3
"""Draw docs/img/gauge-preview.svg from design/design-tokens.json with the gauge geometry
both apps use (start angle, full sweep, stroke 7% of the size, shield at 56%), one gauge per
score band in light and dark. A picture for docs/MOTION.md and a check of the arithmetic.

  gauge_preview.py            # write the SVG
  gauge_preview.py --check    # fail if the committed SVG is stale
"""
from __future__ import annotations

import json
import math
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
TOKENS = ROOT / "design" / "design-tokens.json"
OUT = ROOT / "docs" / "img" / "gauge-preview.svg"
SAMPLES = [(96, "bandExcellent", "চমৎকার"), (82, "bandGood", "ভালো"), (61, "bandNeedsAttention", "নজর দিন"), (38, "bandHighRisk", "উচ্চ ঝুঁকি"), (24, "bandCritical", "গুরুতর ঝুঁকি")]
SIZE = 160
SHIELD = "M23,2 L43,9 V25 C43,38 34,46 23,50 C12,46 3,38 3,25 V9 Z"  # 46×52 box, as in the apps


def arc_path(cx: float, cy: float, r: float, start: float, sweep: float) -> str:
    """Same formula as GaugeGeometry.Arc / Compose drawArc: degrees clockwise from 3 o'clock."""
    a0, a1 = math.radians(start), math.radians(start + sweep)
    x0, y0 = cx + r * math.cos(a0), cy + r * math.sin(a0)
    x1, y1 = cx + r * math.cos(a1), cy + r * math.sin(a1)
    large = 1 if sweep > 180 else 0
    return f"M{x0:.2f},{y0:.2f} A{r:.2f},{r:.2f} 0 {large} 1 {x1:.2f},{y1:.2f}"


def gauge(x: float, y: float, score: int, band: str, word: str, t: dict, mode: str) -> str:
    c = t["color"]
    m = t["motion"]
    stroke = SIZE * 0.07
    r = (SIZE - stroke) / 2
    cx, cy = x + SIZE / 2, y + stroke / 2 + r
    color = c[band][mode]
    sweep = m["gaugeSweepDeg"] * score / 100
    shield_w = SIZE * 0.56
    scale = shield_w / 46
    sx, sy = cx - shield_w / 2, cy - 52 * scale / 2
    return "\n".join([
        f'<path d="{arc_path(cx, cy, r, m["gaugeStartDeg"], m["gaugeSweepDeg"])}" fill="none" stroke="{c["outline"][mode]}" stroke-width="{stroke:.1f}" stroke-linecap="round"/>',
        f'<path d="{arc_path(cx, cy, r, m["gaugeStartDeg"], sweep)}" fill="none" stroke="{color}" stroke-width="{stroke:.1f}" stroke-linecap="round"/>',
        f'<g transform="translate({sx:.2f},{sy:.2f}) scale({scale:.3f})"><path d="{SHIELD}" fill="{color}" fill-opacity="0.12" stroke="{color}" stroke-width="2.5" stroke-linejoin="round"/></g>',
        f'<text x="{cx:.1f}" y="{cy + 15:.1f}" text-anchor="middle" font-family="sans-serif" font-size="44" font-weight="700" fill="{color}">{score}</text>',
        f'<text x="{cx:.1f}" y="{y + SIZE + 22:.1f}" text-anchor="middle" font-family="sans-serif" font-size="15" font-weight="600" fill="{color}">{word}</text>',
    ])


def svg(t: dict) -> str:
    pad, gap = 24, 32
    width = pad * 2 + len(SAMPLES) * SIZE + (len(SAMPLES) - 1) * gap
    row = SIZE + 60
    parts = [f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{row * 2}" viewBox="0 0 {width} {row * 2}">']
    for i, mode in enumerate(("light", "dark")):
        parts.append(f'<rect x="0" y="{i * row}" width="{width}" height="{row}" fill="{t["color"]["background"][mode]}"/>')
        for j, (score, band, word) in enumerate(SAMPLES):
            parts.append(gauge(pad + j * (SIZE + gap), i * row + 16, score, band, word, t, mode))
    parts.append("</svg>")
    return "\n".join(parts) + "\n"


def main(argv: list[str]) -> int:
    text = svg(json.loads(TOKENS.read_text(encoding="utf-8")))
    if "--check" in argv:
        if not OUT.exists() or OUT.read_text(encoding="utf-8") != text:
            print(f"{OUT.relative_to(ROOT)} is stale: run tools/gauge_preview.py", file=sys.stderr)
            return 1
        return 0
    OUT.write_text(text, encoding="utf-8")
    print(f"wrote {OUT.relative_to(ROOT)}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
