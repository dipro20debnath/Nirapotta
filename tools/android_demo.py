#!/usr/bin/env python3
"""Records the demo videos (Day 27): the release build on an emulator, used at a pace a person
can follow, one video per language (English first: that is the one for Google's reviewers).

What each video shows, in about a minute and a half:
  1. Nirapotta opens; welcome and the consent page (what is checked, what is not).
  2. "Scan now": the dummy "bKash (Nirapotta test)" app is called a possible fake.
  3. Its details: where it was installed from, and its signing certificate. This is why the app
     needs to see every installed app (the QUERY_ALL_PACKAGES declaration).
  4. "Check a link or message": a look-alike bKash link is typed in and called dangerous.

Everything shown is a harmless test app or a reserved .example address; no real person's data.
Uses the same dummy apps as android_e2e.py. Used by .github/workflows/android.yml (job "demo",
started by hand).

  android_demo.py --app Nirapotta-release-test.apk --fixture testapp-fakemfs-debug.apk \
      --risky testapp-riskyaccess-debug.apk --out demo/
"""
from __future__ import annotations

import argparse
import re
import subprocess
import sys
import time
from pathlib import Path

import android_e2e as e2e

DETAILS = r"^(Details|বিস্তারিত)$"
SOURCE = r"^(Installed from|কোথা থেকে এসেছে)$"
SIGNER = r"^(Signing certificate \(SHA-256\)|সাইনিং সার্টিফিকেট \(SHA-256\))$"
LINK_BUTTON = r"^(Check a link or message|লিংক বা মেসেজ যাচাই)$"
LINK_FIELD = r"^(Link or message|লিংক বা মেসেজ)$"
CHECK = r"^(Check|যাচাই করুন)$"
DANGER = r"(Do not open this link\.|এই লিংক খুলবেন না।)"
TOP_BACK = r"^(Installed apps|ইনস্টল করা অ্যাপ|Home|হোম)$"
SCAM_LINK = "https://bkash-bonus.example/login"
# Android 13's software video encoder on the emulator takes up to about 2000 px; this keeps the
# Pixel 6 shape (1080 x 2400).
SIZE = "720x1600"


class Recorder:
    """adb screenrecord, stopped with SIGINT so the MP4 is finished properly."""

    def __init__(self, d: e2e.Device, name: str):
        self.d, self.remote = d, f"/sdcard/nirapotta-demo-{name}.mp4"
        self.local = d.out / f"Nirapotta-demo-{name}.mp4"
        self.proc = subprocess.Popen([d.adb, "shell", "screenrecord", "--time-limit", "180", "--bit-rate", "6000000",
                                      "--size", SIZE, self.remote], stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        time.sleep(1.5)

    def stop(self) -> Path:
        self.d.shell("pkill", "-2", "screenrecord", check=False)
        try:
            out, _ = self.proc.communicate(timeout=20)
        except subprocess.TimeoutExpired:
            self.proc.kill()
            out, _ = self.proc.communicate()
        time.sleep(2)
        if out.strip():
            print("screenrecord:", out.decode("utf-8", "replace").strip())
        self.d.run("pull", self.remote, str(self.local))
        self.d.shell("rm", "-f", self.remote, check=False)
        print(f"video: {self.local} ({self.local.stat().st_size // 1024} KB)")
        return self.local


def swipe_page(d: e2e.Device, down: bool = True, fraction: float = 0.3, ms: int = 700) -> None:
    """A slow swipe; down=True shows what is further down the page."""
    x, a, b = d.width // 2, int(d.height * 0.7), int(d.height * (0.7 - fraction))
    y1, y2 = (a, b) if down else (b, a)
    d.shell("input", "swipe", str(x), str(y1), str(x), str(y2), str(ms))
    time.sleep(1.2)


def scroll_to(d: e2e.Device, pattern: str, after: str | None = None, down: bool = True, swipes: int = 8) -> e2e.Node:
    """Gentle swipes until `pattern` is on screen. With `after`: the first match below the node
    matching `after` (the Details button of one particular finding); once that node has gone
    off the top, the first match on screen."""
    seen_anchor = False
    for _ in range(swipes + 1):
        nodes = d.nodes()
        start = 0
        if after:
            anchor = next((i for i, n in enumerate(nodes) if e2e.find([n], after)), None)
            seen_anchor = seen_anchor or anchor is not None
            start = anchor if anchor is not None else (0 if seen_anchor else len(nodes))
        hit = next((n for n in nodes[start:] if e2e.find([n], pattern)), None)
        if hit and d.height * 0.08 < hit.center[1] < d.height * 0.85:
            return hit
        swipe_page(d, down)
    visible = [n.text for n in d.nodes() if n.text]
    raise AssertionError(f"not found while scrolling {'down' if down else 'up'}: {pattern}\nOn screen: {visible[:30]}")


def scroll_either(d: e2e.Device, pattern: str) -> e2e.Node:
    """Down first (where a finished scan puts the buttons, below the findings), then back up."""
    try:
        return scroll_to(d, pattern, down=True, swipes=10)
    except AssertionError as first:
        print(f"not below ({first}); looking above")
        return scroll_to(d, pattern, down=False, swipes=14)


def top_back(d: e2e.Device, nodes: list[e2e.Node] | None = None) -> e2e.Node | None:
    """The app's own back button at the top of an app-list screen, by its visible text only:
    the Pixel 6 profile's navigation bar has a Home button whose description is "Home" too
    (run 54 took it for ours and pressed Back on the home screen)."""
    rx = re.compile(TOP_BACK)
    for n in (d.nodes() if nodes is None else nodes):
        if n.text and rx.search(n.text) and n.center[1] < d.height * 0.25:
            return n
    return None


def tap_node(d: e2e.Device, node: e2e.Node, pause: float = 2.0) -> None:
    print(f"tap  {node.text or node.desc!r}")
    d.shell("input", "tap", *map(str, node.center))
    time.sleep(pause)


def steady(d: e2e.Device, pattern: str, timeout: float = 30) -> e2e.Node:
    """The node once it stops moving: with animations on, a screen that is still sliding in
    reports positions that are wrong a moment later (run 49 tapped beside "I agree")."""
    node = d.wait_for(pattern, timeout)
    for _ in range(8):
        time.sleep(0.7)
        again = d.wait_for(pattern, timeout)
        if again.bounds == node.bounds:
            return again
        node = again
    return node


def tap_until(d: e2e.Device, pattern: str, then: str, timeout: float = 30, then_timeout: float = 30, tries: int = 3) -> e2e.Node:
    """Tap the steady node, then wait for `then`. If it has not come, look for either: the next
    screen may just be slow (run 52 re-tapped a button that had already worked); tap again only
    if the button is still there."""
    either = f"(?:{pattern})|(?:{then})"
    node = steady(d, pattern, timeout)
    for attempt in range(1, tries + 1):
        tap_node(d, node, pause=1.0)
        try:
            return d.wait_for(then, then_timeout)
        except AssertionError:
            seen = d.wait_for(either, timeout)
            if e2e.find([seen], then):
                return seen
            if attempt == tries:
                raise
            print(f"{pattern!r} did not lead to {then!r}; tapping again")
            node = steady(d, pattern, timeout)
    raise AssertionError("unreachable")


def wait_for_scan(d: e2e.Device, limit: float = 240) -> e2e.Node:
    """The scan is done when the findings appear. Look only every 8 s: each screen dump costs
    the emulator CPU, and in runs 50 and 55 constant dumps kept a recorded scan from finishing."""
    deadline = time.time() + limit
    while time.time() < deadline:
        time.sleep(8)
        nodes = d.nodes()
        wait = e2e.foreign_anr(nodes)
        if wait is not None:
            d.shell("input", "tap", *map(str, wait.center))
            continue
        hit = e2e.find(nodes, e2e.FAKE)
        if hit:
            return hit
    visible = [n.text for n in d.nodes() if n.text]
    raise AssertionError(f"the scan did not finish within {limit:.0f}s\nOn screen: {visible[:20]}")


def keyboard_shown(d: e2e.Device) -> bool:
    return "mInputShown=true" in d.shell("dumpsys", "input_method", check=False)


def demo(d: e2e.Device, lang: str) -> Path:
    d.shell("pm", "clear", e2e.PACKAGE)
    d.shell("cmd", "locale", "set-app-locales", e2e.PACKAGE, "--locales", lang, check=False)
    d.shell("input", "keyevent", "KEYCODE_HOME")
    time.sleep(2)
    rec = Recorder(d, lang)
    try:
        d.shell("am", "start", "-W", "-n", e2e.ACTIVITY)
        time.sleep(3)
        tap_until(d, e2e.START, e2e.NEXT, timeout=60)
        time.sleep(1.5)
        tap_until(d, e2e.NEXT, e2e.AGREE)
        time.sleep(3.5)  # the consent page: what is checked and what is not
        tap_until(d, e2e.AGREE, e2e.HOME)
        time.sleep(2)
        tap_node(d, steady(d, e2e.SCAN), pause=1.0)
        wait_for_scan(d)
        time.sleep(1.5)
        fake = scroll_to(d, e2e.FAKE, swipes=12)
        print(f"found {fake.text!r}")
        time.sleep(3.5)
        tap_node(d, scroll_to(d, DETAILS, after=e2e.FAKE), pause=3)
        if not e2e.find(d.nodes(), SOURCE):
            tap_node(d, scroll_to(d, DETAILS, after=e2e.FAKE), pause=3)
        d.wait_for(SOURCE, timeout=20)
        time.sleep(3)
        scroll_to(d, SIGNER)
        time.sleep(4)
        # Back to the home screen with Android's Back key (the app list handles it); only while an
        # app-list screen is showing (its top button reads "Installed apps" or "Home"), so Back
        # never leaves the app.
        for _ in range(4):
            back = top_back(d)
            if not back:
                break
            print(f"back from the screen whose top button says {back.text!r}")
            d.shell("input", "keyevent", "KEYCODE_BACK")
            # Wait for the screen to change before deciding again: in run 53 the slow emulator
            # still showed the list, a third Back went out on the home screen and left the app.
            deadline = time.time() + 12
            while time.time() < deadline:
                time.sleep(1)
                now = top_back(d)
                if not now or now.text != back.text:
                    break
        print("now on screen:", [n.text for n in d.nodes() if n.text][:8])
        tap_node(d, scroll_either(d, LINK_BUTTON), pause=2)
        if not e2e.find(d.nodes(), LINK_FIELD):
            tap_node(d, scroll_either(d, LINK_BUTTON), pause=2)
        tap_node(d, steady(d, LINK_FIELD), pause=1.0)
        d.shell("input", "text", SCAM_LINK)
        time.sleep(1.5)
        if keyboard_shown(d):
            d.shell("input", "keyevent", "KEYCODE_BACK")
            time.sleep(1)
        tap_node(d, steady(d, CHECK), pause=1.5)
        verdict = scroll_to(d, DANGER)
        print(f"found {verdict.text!r}")
        time.sleep(4)
        swipe_page(d, fraction=0.25, ms=900)
        time.sleep(3)
    finally:
        video = rec.stop()
    return video


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--app", required=True)
    p.add_argument("--fixture", required=True)
    p.add_argument("--risky", help="the riskyaccess test app (its accessibility service is turned on)")
    p.add_argument("--out", type=Path, default=Path("demo"))
    p.add_argument("--lang", action="append", help="app language, repeatable (default: en, then bn)")
    a = p.parse_args(argv)

    d = e2e.Device(a.out)
    # Draw a 720 x 1600 screen at 280 dpi: the same layout as the Pixel 6 (411 dp wide), with
    # 44% of the pixels for the software renderer. In run 50, the full 1080 x 2400 under
    # recording kept Android's own system process from responding.
    d.shell("wm", "size", "720x1600")
    d.shell("wm", "density", "280")
    d.width, d.height = 720, 1600
    time.sleep(3)
    print(f"screen {d.width}x{d.height} (wm size override)")
    print(d.run("install", "-r", "-g", a.app).strip())
    print(d.run("install", "-r", a.fixture).strip())
    # Compiled ahead of time, as Android does on a phone over the first days (and Play's cloud
    # profiles do at install); the emulator under recording is slow enough without the JIT.
    print("compile:", d.shell("cmd", "package", "compile", "-m", "speed", "-f", e2e.PACKAGE, check=False).strip())
    if a.risky:
        print(d.run("install", "-r", a.risky).strip())
        d.shell("settings", "put", "secure", "enabled_accessibility_services", e2e.RISKY_SERVICE)
        d.shell("settings", "put", "secure", "accessibility_enabled", "1")
    time.sleep(20)  # let the freshly booted system settle before recording
    videos = [demo(d, lang) for lang in (a.lang or ["en", "bn"])]
    crashes = d.crashes()
    if crashes:
        print("crashed during the demo:\n" + crashes, file=sys.stderr)
        return 1
    print("OK: demo videos", ", ".join(v.name for v in videos))
    return 0


if __name__ == "__main__":
    sys.exit(main())
