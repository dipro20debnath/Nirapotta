#!/usr/bin/env python3
"""Generate platform theme files from design/design-tokens.json.

    python3 tools/design_tokens.py          # write the generated files
    python3 tools/design_tokens.py --check  # fail if they are stale or a contrast pair is too low

Outputs:
    android/core/designsystem/src/main/java/io/github/dipro20debnath/nirapotta/core/designsystem/Tokens.kt
    windows/src/Nirapotta.App/Themes/Tokens.Light.xaml
    windows/src/Nirapotta.App/Themes/Tokens.Dark.xaml
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SOURCE = ROOT / "design" / "design-tokens.json"
KOTLIN_OUT = ROOT / "android/core/designsystem/src/main/java/io/github/dipro20debnath/nirapotta/core/designsystem/Tokens.kt"
XAML_OUT = {
    "light": ROOT / "windows/src/Nirapotta.App/Themes/Tokens.Light.xaml",
    "dark": ROOT / "windows/src/Nirapotta.App/Themes/Tokens.Dark.xaml",
}
HEADER = "Generated from design/design-tokens.json by tools/design_tokens.py. Do not edit by hand."


def _channel(c: float) -> float:
    c /= 255
    return c / 12.92 if c <= 0.03928 else ((c + 0.055) / 1.055) ** 2.4


def luminance(hex_color: str) -> float:
    h = hex_color.lstrip("#")
    r, g, b = (int(h[i:i + 2], 16) for i in (0, 2, 4))
    return 0.2126 * _channel(r) + 0.7152 * _channel(g) + 0.0722 * _channel(b)


def contrast(a: str, b: str) -> float:
    la, lb = sorted((luminance(a), luminance(b)), reverse=True)
    return (la + 0.05) / (lb + 0.05)


def contrast_failures(tokens: dict) -> list[str]:
    colors = tokens["color"]
    failures = []
    for fg, bg, minimum in tokens["contrast"]["pairs"]:
        for mode in ("light", "dark"):
            ratio = contrast(colors[fg][mode], colors[bg][mode])
            if ratio < minimum:
                failures.append(f"{mode}: {fg} on {bg} is {ratio:.2f}:1, needs {minimum}:1")
    return failures


def _pascal(name: str) -> str:
    return name[0].upper() + name[1:]


def kotlin(tokens: dict) -> str:
    def argb(hex_color: str) -> str:
        return "0xFF" + hex_color.lstrip("#").upper()

    lines = [
        f"// {HEADER}",
        "package io.github.dipro20debnath.nirapotta.core.designsystem",
        "",
        "import androidx.compose.ui.graphics.Color",
        "import androidx.compose.ui.unit.dp",
        "import androidx.compose.ui.unit.sp",
        "",
    ]
    for mode in ("light", "dark"):
        lines.append(f"object {_pascal(mode)}Tokens {{")
        for name, value in tokens["color"].items():
            lines.append(f"    val {name} = Color({argb(value[mode])})")
        lines.append("}")
        lines.append("")
    lines.append("object Spacing {")
    lines += [f"    val {k} = {v}.dp" for k, v in tokens["spacing"].items()]
    lines.append("}")
    lines.append("")
    lines.append("object Radius {")
    lines += [f"    val {k} = {v}.dp" for k, v in tokens["radius"].items()]
    lines.append("}")
    lines.append("")
    lines.append("object Motion {")
    for k, v in tokens["motion"].items():
        if k.startswith("$"):
            continue
        if isinstance(v, list):
            lines.append(f"    val {k} = androidx.compose.animation.core.CubicBezierEasing({', '.join(f'{x}f' for x in v)})")
        else:
            lines.append(f"    const val {k}: Float = {v}f" if isinstance(v, float) else f"    const val {k}: Int = {v}")
    lines.append("}")
    lines.append("")
    lines.append("object TypeScale {")
    for k, v in tokens["type"].items():
        lines.append(f"    const val {k}: Float = {v}f" if isinstance(v, float) else f"    val {k} = {v}.sp")
    lines.append("}")
    return "\n".join(lines) + "\n"


def xaml(tokens: dict, mode: str) -> str:
    lines = [
        f"<!-- {HEADER} -->",
        '<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"',
        '                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"',
        '                    xmlns:sys="clr-namespace:System;assembly=System.Runtime">',
    ]
    for name, value in tokens["color"].items():
        key = _pascal(name)
        lines.append(f'    <Color x:Key="{key}Color">{value[mode]}</Color>')
        lines.append(f'    <SolidColorBrush x:Key="{key}Brush" Color="{value[mode]}" />')
    for group in ("spacing", "radius"):
        for k, v in tokens[group].items():
            lines.append(f'    <sys:Double x:Key="{_pascal(group)}{_pascal(k)}">{v}</sys:Double>')
    for k, v in tokens["type"].items():
        lines.append(f'    <sys:Double x:Key="Type{_pascal(k)}">{v}</sys:Double>')
    for k, v in tokens["motion"].items():
        if k.startswith("$"):
            continue
        if isinstance(v, list):
            x1, y1, x2, y2 = v
            lines.append(f'    <KeySpline x:Key="Motion{_pascal(k)}" ControlPoint1="{x1},{y1}" ControlPoint2="{x2},{y2}" />')
        else:
            lines.append(f'    <sys:Double x:Key="Motion{_pascal(k)}">{v}</sys:Double>')
    lines.append("</ResourceDictionary>")
    return "\n".join(lines) + "\n"


def outputs(tokens: dict) -> dict[Path, str]:
    result = {KOTLIN_OUT: kotlin(tokens)}
    for mode, path in XAML_OUT.items():
        result[path] = xaml(tokens, mode)
    return result


def main(argv: list[str]) -> int:
    tokens = json.loads(SOURCE.read_text(encoding="utf-8"))
    failures = contrast_failures(tokens)
    for f in failures:
        print(f"contrast: {f}", file=sys.stderr)
    check = "--check" in argv
    stale = []
    for path, text in outputs(tokens).items():
        current = path.read_text(encoding="utf-8") if path.exists() else None
        if current == text:
            continue
        if check:
            stale.append(path.relative_to(ROOT))
        else:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(text, encoding="utf-8")
            print(f"wrote {path.relative_to(ROOT)}")
    for p in stale:
        print(f"stale: {p} (run python3 tools/design_tokens.py)", file=sys.stderr)
    return 1 if failures or stale else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
