#!/usr/bin/env python3
"""End-to-end check of the Android app on an emulator or phone, driven like a person would.

Installs the app and the harmless dummy "bKash (Nirapotta test)" app, goes through
onboarding, gives consent, scans, and requires that the dummy is flagged as a possible
fake. With --risky (Day 24), it also installs the dummy "Screen helper (Nirapotta test)",
turns its do-nothing accessibility service on as a user would in Settings, and requires
the scan to call it an app from outside Play that controls the screen (rule AND-004).
Then (Day 25) runs the 15-minute background check several times (clock moved past each period,
job forced) and reads its CPU cost from Android's battery statistics. With --risky (decision 041),
it also opens the screen helper's details, taps "Uninstall", confirms Android's own dialog, and
requires the "was uninstalled" note and a "Removed" score card on the home screen; then installs
it again with adb while the app is open and requires a "Newly installed" card (the live score).
With --sensor (decision 044), it turns the camera and microphone watch on, gives Usage Access as
Settings would, lets the dummy "Sensor user (Nirapotta test)" really open the camera, then the
microphone, and requires a notification that says so, names it as "probably", and later says for how
long; measures how late it came against the dummy's own log, and what the watch costs while idle;
requires the watch to go on by itself after an app update, and to end when turned off.
With --data (decision 045), it lets the dummy "Data user (Nirapotta test)" send 2 MB to and receive
5 MB from this script (no outside server), and requires the list of internet data to show that much
for it; then again while the list is open, which must say "just now" and count it as not on screen.
Fails if the app crashes. Works with the release (R8) build, which is the point: R8
problems only show when the app runs. Used by .github/workflows/android.yml.

  android_e2e.py --app Nirapotta-release-test.apk --fixture testapp-fakemfs-debug.apk \
      --risky testapp-riskyaccess-debug.apk --sensor testapp-sensoruse-debug.apk \
      --data testapp-datause-debug.apk --out e2e/

Matches text in Bengali or English, whichever language the app shows.
"""
from __future__ import annotations

import argparse
import os
import re
import socketserver
import subprocess
import sys
import threading
import time
import xml.etree.ElementTree as ET
from dataclasses import dataclass
from pathlib import Path

PACKAGE = "io.github.dipro20debnath.nirapotta"
ACTIVITY = f"{PACKAGE}/.MainActivity"

START = r"^(Get started|শুরু করুন)$"
NEXT = r"^(Next|পরের ধাপ)$"
AGREE = r"^(I agree|সম্মত)$"
HOME = r"^(Your device security|আপনার ফোনের নিরাপত্তা)$"
SCAN = r"^(Scan now|এখন স্ক্যান করুন)$"
FAKE = r"(Possible fake bKash / Nagad / bank app|সম্ভাব্য ভুয়া bKash / Nagad / ব্যাংক অ্যাপ)"
FIXTURE_LABEL = r"bKash \(Nirapotta test\)"
RISKY = r"(App from outside Play controls your screen|Play-এর বাইরের অ্যাপের হাতে পর্দার নিয়ন্ত্রণ)"
RISKY_LABEL = r"Screen helper \(Nirapotta test\)"
RISKY_SERVICE = "io.github.dipro20debnath.nirapotta.testfixture.riskyaccess/io.github.dipro20debnath.nirapotta.testfixture.NoopAccessibilityService"
LOG_OK = r"(chain intact|চেইন অক্ষত)"
RISKY_PACKAGE = "io.github.dipro20debnath.nirapotta.testfixture.riskyaccess"
DETAILS = r"^(Details|বিস্তারিত)$"
UNINSTALL = r"^(Uninstall Screen helper \(Nirapotta test\)|Screen helper \(Nirapotta test\) আনইনস্টল করুন)$"
STALKER_GO = r"^(Uninstall now|এখন আনইনস্টল করুন)$"
# Android's own confirmation (package installer, system language).
SYSTEM_ASK = r"(uninstall this app|আনইনস্টল করতে চান)"
SYSTEM_OK = r"^(OK|ঠিক আছে)$"
UNINSTALLED = r"Screen helper \(Nirapotta test\) (was uninstalled|আনইনস্টল হয়েছে)"
LIVE_REMOVED = r"^(Removed|সরানো হয়েছে): .*Screen helper \(Nirapotta test\)"
LIVE_INSTALLED = r"^(Newly installed|নতুন ইনস্টল): .*Screen helper \(Nirapotta test\)"

SENSOR_PACKAGE = "io.github.dipro20debnath.nirapotta.testfixture.sensoruse"
SENSOR_ACTIVITY = f"{SENSOR_PACKAGE}/io.github.dipro20debnath.nirapotta.testfixture.SensorActivity"
SENSOR_TITLE = r"^(Camera and microphone watch|ক্যামেরা ও মাইক পাহারা)$"
SENSOR_OPEN = r"^(Open|দেখুন)$"
SENSOR_SWITCH = r"^(Watch is on|পাহারা চালু)$"
SENSOR_IDLE = r"^(No app is using the camera or microphone now|এখন কোনো অ্যাপ ক্যামেরা বা মাইক ব্যবহার করছে না)$"
SENSOR_ASK_ACCESS = r"^(Open Usage Access settings|Usage Access সেটিং খুলুন)$"
SENSOR_WHO = r"(Probably|সম্ভবত) Sensor user \(Nirapotta test\)"
SENSOR_ENDED = r"(was on for|চালু ছিল)"
SENSOR_ON_TITLE = {"camera": r"^(Camera in use|ক্যামেরা চালু হয়েছে)$", "microphone": r"^(Microphone in use|মাইক চালু হয়েছে)$"}
SENSOR_OFF_TITLE = {"camera": r"^(Camera off|ক্যামেরা বন্ধ হয়েছে)$", "microphone": r"^(Microphone off|মাইক বন্ধ হয়েছে)$"}
DATA_ACTIVITY = "io.github.dipro20debnath.nirapotta.testfixture.datause/io.github.dipro20debnath.nirapotta.testfixture.DataActivity"
DATA_HOME = r"^(Internet data used by each app|কোন অ্যাপ কত ইন্টারনেট খরচ করছে)$"
DATA_ASK_ACCESS = r"^(This needs Usage Access|আগে Usage Access লাগবে)$"
DATA_LABEL = r"^Data user \(Nirapotta test\)$"
DATA_SENT = r"^(Sent|পাঠিয়েছে) "
DATA_JUST_NOW = r"^(Just now|এইমাত্র) \+"
SIZE = r"([\d.,]+)\s?([kMG]?B)\b"
SENSOR_USE_ID = 3  # SensorNotifier.USE_ID


@dataclass
class Node:
    text: str
    desc: str
    bounds: tuple[int, int, int, int]

    @property
    def center(self) -> tuple[int, int]:
        x1, y1, x2, y2 = self.bounds
        return (x1 + x2) // 2, (y1 + y2) // 2


BOUNDS = re.compile(r"\[(\d+),(\d+)\]\[(\d+),(\d+)\]")


def parse_dump(xml_text: str) -> list[Node]:
    """Nodes of a `uiautomator dump`, with their text, content description and bounds."""
    start = xml_text.find("<?xml")
    if start < 0:
        start = xml_text.find("<hierarchy")
    root = ET.fromstring(xml_text[start:] if start >= 0 else xml_text)
    out = []
    for n in root.iter("node"):
        m = BOUNDS.fullmatch(n.get("bounds", ""))
        if not m:
            continue
        out.append(Node(n.get("text", ""), n.get("content-desc", ""), tuple(int(v) for v in m.groups())))
    return out


def find(nodes: list[Node], pattern: str) -> Node | None:
    rx = re.compile(pattern)
    for n in nodes:
        if (n.text and rx.search(n.text)) or (n.desc and rx.search(n.desc)):
            return n
    return None


def find_after(nodes: list[Node], anchor: str, pattern: str) -> Node | None:
    """The first node matching pattern that comes after the anchor in screen order: the
    "Details" button of one finding card, not of the card above it."""
    a = find(nodes, anchor)
    return find(nodes[nodes.index(a) + 1:], pattern) if a is not None else None


ANR = r"(isn't responding|সাড়া দিচ্ছে না)"
ANR_WAIT = r"^(Wait|অপেক্ষা করুন)$"
OWN_APP = r"(Nirapotta|নিরাপত্তা)"


def foreign_anr(nodes: list[Node]) -> Node | None:
    """The "Wait" button of another app's "isn't responding" dialog (a slow emulator's launcher
    does this), which a person would press. Nirapotta's own dialog is a real failure: see own_anr."""
    anr = find(nodes, ANR)
    if anr is None or re.search(OWN_APP, anr.text or ""):
        return None
    return find(nodes, ANR_WAIT)


def own_anr(nodes: list[Node]) -> str | None:
    anr = find(nodes, ANR)
    return anr.text if anr is not None and re.search(OWN_APP, anr.text or "") else None


class Sweep:
    """Which way to scroll while looking for something: down the page, and the other way when
    the last swipe moved nothing (the page's end) or after many swipes (a very long list)."""
    LONG = 15

    def __init__(self, down: bool = True) -> None:
        self._down = down
        self._swipes = 0
        self._last: list[tuple[str, tuple[int, int, int, int]]] | None = None

    def down(self, nodes: list[Node]) -> bool:
        seen = [(n.text or n.desc, n.bounds) for n in nodes]
        if seen == self._last or self._swipes >= self.LONG:
            self._down = not self._down
            self._swipes = 0
            seen = None  # the next look, after turning round, is compared with nothing
        self._last = seen
        self._swipes += 1
        return self._down


class Device:
    def __init__(self, out: Path):
        sdk = os.environ.get("ANDROID_HOME") or os.environ.get("ANDROID_SDK_ROOT")
        candidate = Path(sdk, "platform-tools", "adb") if sdk else None
        self.adb = str(candidate) if candidate and candidate.exists() else "adb"
        self.out = out
        self.shots = 0
        out.mkdir(parents=True, exist_ok=True)
        size = self.shell("wm", "size")
        m = re.search(r"(\d+)x(\d+)", size)
        self.width, self.height = (int(m.group(1)), int(m.group(2))) if m else (1080, 2400)

    def run(self, *args: str, check: bool = True) -> str:
        r = subprocess.run([self.adb, *args], capture_output=True, timeout=180)
        text = r.stdout.decode("utf-8", "replace") + r.stderr.decode("utf-8", "replace")
        if check and r.returncode != 0:
            raise RuntimeError(f"adb {' '.join(args)} failed: {text.strip()}")
        return text

    def shell(self, *args: str, check: bool = True) -> str:
        return self.run("shell", *args, check=check)

    def nodes(self) -> list[Node]:
        for _ in range(3):
            self.shell("uiautomator", "dump", "/sdcard/nirapotta-ui.xml", check=False)
            text = self.shell("cat", "/sdcard/nirapotta-ui.xml", check=False)
            if "<hierarchy" in text:
                return parse_dump(text)
            time.sleep(1)
        return []

    def swipe(self, up: bool) -> None:
        x = self.width // 2
        a, b = int(self.height * 0.75), int(self.height * 0.3)
        y1, y2 = (a, b) if up else (b, a)
        self.shell("input", "swipe", str(x), str(y1), str(x), str(y2), "300")
        time.sleep(0.8)

    def wait_for(self, pattern: str, timeout: float = 30, scroll: bool = False) -> Node:
        """Waits until a node matches; with scroll, also looks further down (then back up)."""
        # A small emulator shows a third of the home page at a time: going down it and back takes about a minute.
        deadline = time.time() + (max(timeout, 90) if scroll else timeout)
        sweep = Sweep()
        while time.time() < deadline:
            nodes = self.nodes()
            wait = foreign_anr(nodes)
            if wait is not None:
                print(f"another app is not responding: {find(nodes, ANR).text!r}; pressing Wait")
                self.shell("input", "tap", *map(str, wait.center))
                time.sleep(2)
                continue
            if mine := own_anr(nodes):
                self.screenshot("anr")
                raise AssertionError(f"Nirapotta is not responding: {mine}")
            node = find(nodes, pattern)
            if node:
                return node
            if scroll:
                self.swipe(up=sweep.down(nodes))
            else:
                time.sleep(1)
        self.screenshot(f"missing-{re.sub(r'[^a-z]+', '-', pattern.lower())[:30]}")
        visible = [n.text for n in self.nodes() if n.text]
        raise AssertionError(f"not found: {pattern}\nOn screen: {visible[:40]}")

    def tap(self, pattern: str, timeout: float = 30, scroll: bool = False) -> None:
        self.tap_node(self.wait_for(pattern, timeout, scroll))

    def tap_node(self, node: Node) -> None:
        x, y = node.center
        print(f"tap  {node.text or node.desc!r} at {x},{y}")
        self.shell("input", "tap", str(x), str(y))
        time.sleep(1.5)

    def screenshot(self, name: str) -> None:
        self.shots += 1
        path = self.out / f"{self.shots:02d}-{name}.png"
        r = subprocess.run([self.adb, "exec-out", "screencap", "-p"], capture_output=True, timeout=60)
        path.write_bytes(r.stdout)

    def nudge(self) -> None:
        """A short scroll down, so the end of a card comes into view without losing its top. Slow, so
        that the page stops with the finger; a quick one runs on and can pass the whole card."""
        x = self.width // 2
        self.shell("input", "swipe", str(x), str(int(self.height * 0.6)), str(x), str(int(self.height * 0.4)), "1500")
        time.sleep(0.8)

    def installed(self, package: str) -> bool:
        return f"package:{package}" in self.shell("pm", "list", "packages", package, check=False).split()

    def alive(self) -> bool:
        return bool(self.shell("pidof", PACKAGE, check=False).strip())

    def crashes(self) -> str:
        log = self.run("logcat", "-b", "crash", "-d", check=False)
        return "\n".join(line for line in log.splitlines() if PACKAGE in line or "FATAL" in line)


def uninstall_and_live_score(d: Device, risky_apk: str) -> None:
    """Decision 041 on a real Android: the Uninstall button, Android's confirmation, the note,
    the score card, then a reinstall while the app is open (the package broadcast)."""
    d.wait_for(RISKY_LABEL, scroll=True)
    for _ in range(6):
        details = find_after(d.nodes(), RISKY_LABEL, DETAILS)
        if details is not None:
            break
        d.nudge()
    else:
        d.screenshot("missing-risky-details")
        raise AssertionError("no Details button under the screen helper's finding")
    d.tap_node(details)
    d.tap(UNINSTALL, scroll=True)
    nodes = d.nodes()
    if find(nodes, STALKER_GO):
        d.tap(STALKER_GO)
    d.wait_for(SYSTEM_ASK, timeout=20)
    d.screenshot("uninstall-asked")
    d.tap(SYSTEM_OK)
    d.wait_for(UNINSTALLED, timeout=30)
    d.screenshot("uninstalled")
    if d.installed(RISKY_PACKAGE):
        raise AssertionError("the app said uninstalled but the package is still there")
    print("uninstalled through Android's own confirmation")
    for _ in range(3):
        if find(d.nodes(), LIVE_REMOVED) or find(d.nodes(), SCAN):
            break
        d.shell("input", "keyevent", "KEYCODE_BACK")
        time.sleep(1.5)
    card = d.wait_for(LIVE_REMOVED, timeout=30, scroll=True)
    print(f"home says {card.text!r}")
    d.screenshot("live-removed")
    # Installed from outside while Nirapotta is open: only the package broadcast can tell it.
    print(d.run("install", "-r", risky_apk).strip())
    card = d.wait_for(LIVE_INSTALLED, timeout=45, scroll=True)
    print(f"home says {card.text!r}")
    d.screenshot("live-installed")


@dataclass
class Notice:
    title: str
    text: str
    posted_ms: int
    importance: int


def notice(dump: str, notification_id: int) -> Notice | None:
    """Nirapotta's notification with this id in 'dumpsys notification --noredact', as Android holds it."""
    for part in dump.split("NotificationRecord(")[1:]:
        if f"pkg={PACKAGE} " not in part or not re.search(rf"\bid={notification_id}\b", part.splitlines()[0]):
            continue

        def field(pattern: str) -> str:
            m = re.search(pattern, part, re.M)
            return m.group(1) if m else ""
        return Notice(field(r"android\.title=(?:\w+ )?\((.*)\)$"), field(r"android\.text=(?:\w+ )?\((.*)\)$"),
                      int(field(r"mUpdateTimeMs=(\d+)") or 0), int(field(r"\bimportance=(\d+)") or 0))
    return None


def fixture_ms(logcat: str, words: str) -> int | None:
    """When the dummy last logged these words, from 'logcat -v epoch': seconds.milliseconds first on the line."""
    found = re.findall(rf"^\s*(\d+)\.(\d{{3}}) .*NirapottaSensorTest\s*: {re.escape(words)}\s*$", logcat, re.M)
    return int(found[-1][0]) * 1000 + int(found[-1][1]) if found else None


def popped_up(events: str, after_ms: int) -> bool:
    """Whether SystemUI's event log says one of Nirapotta's notifications came down over the screen since then."""
    for line in events.splitlines():
        m = re.match(r"\s*(\d+)\.\d{3} ", line)
        if m and int(m.group(1)) * 1000 >= after_ms and "heads_up" in line and f"|{PACKAGE}|" in line:
            return True
    return False


def _watching(d: Device) -> bool:
    out = d.shell("dumpsys", "activity", "services", PACKAGE, check=False)
    return "SensorWatchService" in out and "isForeground=true" in out


def _wait(what: str, timeout: float, ready):
    deadline = time.time() + timeout
    while time.time() < deadline:
        if (got := ready()):
            return got
        time.sleep(0.5)
    raise AssertionError(f"not within {timeout:.0f}s: {what}")


def _usage_access(d: Device, mode: str) -> None:
    """What the switch in Settings > Special app access > Usage access does. For the package and its
    uid: "install -g" may have set either, and Android looks at the uid first."""
    d.shell("appops", "set", PACKAGE, "GET_USAGE_STATS", mode, check=False)
    d.shell("appops", "set", "--uid", PACKAGE, "GET_USAGE_STATS", mode, check=False)
    print("usage access:", " / ".join(d.shell("appops", "get", PACKAGE, "GET_USAGE_STATS", check=False).split("\n")).strip())


def _open_sensors(d: Device) -> None:
    """The way the notification opens it: straight to the watch's screen."""
    d.shell("am", "start", "-W", "-n", ACTIVITY, "--ez", "open_sensors", "true")
    d.wait_for(SENSOR_SWITCH, scroll=True)  # an open screen comes back where it was scrolled to


def _sensor_notice(d: Device, title: str, after_ms: int) -> Notice | None:
    n = notice(d.shell("dumpsys", "notification", "--noredact", check=False), SENSOR_USE_ID)
    return n if n and n.posted_ms >= after_ms and re.search(title, n.title) else None


def _one_use(d: Device, sensor: str) -> dict:
    d.shell("input", "keyevent", "KEYCODE_HOME")
    begin = _device_ms(d)

    def log() -> str:
        return d.run("logcat", "-d", "-v", "epoch", "-s", "NirapottaSensorTest:*", check=False)
    d.shell("am", "start", "-W", "-n", SENSOR_ACTIVITY, "--es", "use", sensor, "--ei", "seconds", "8")
    try:
        on = _wait(f"notification that the {sensor} is on", 20, lambda: _sensor_notice(d, SENSOR_ON_TITLE[sensor], begin))
        d.screenshot(f"{sensor}-on")
        off = _wait(f"notification that the {sensor} is off", 30, lambda: _sensor_notice(d, SENSOR_OFF_TITLE[sensor], begin))
    except AssertionError:
        d.screenshot(f"missing-{sensor}")
        lines = d.shell("dumpsys", "notification", "--noredact", check=False).splitlines()
        ours = [i for i, line in enumerate(lines) if "NotificationRecord(" in line and PACKAGE in line]
        print("the dummy said:", log(), "Nirapotta's notifications:", *(line for i in ours for line in lines[i:i + 60]), sep="\n")
        raise
    if not re.search(SENSOR_WHO, on.text):
        raise AssertionError(f"the {sensor} notification does not name the dummy as probable: {on.text!r}")
    if not re.search(SENSOR_ENDED, off.text):
        raise AssertionError(f"the {sensor} notification does not say for how long: {off.text!r}")
    if on.importance < 4:
        raise AssertionError(f"the {sensor} notification cannot pop up: importance {on.importance}")
    said = log()
    started, ended = fixture_ms(said, f"{sensor} on"), fixture_ms(said, f"{sensor} off")
    if started is None or ended is None:
        raise AssertionError(f"the dummy did not say when it used the {sensor}: {said!r}")
    # SystemUI writes this when a notification really comes down over the screen.
    popped = popped_up(d.run("logcat", "-b", "events", "-d", "-v", "epoch", check=False), begin)
    print(f"{sensor}: {on.title!r}, {on.text!r}, {on.posted_ms - started} ms after it was opened; "
          f"{off.title!r}, {off.text!r}, {off.posted_ms - ended} ms after it was closed; "
          f"pop-up seen in Android's event log: {popped}")
    return {"on_ms": on.posted_ms - started, "off_ms": off.posted_ms - ended}


def _idle_cost(d: Device, seconds: int = 30) -> int | None:
    """The app's CPU while the watch waits and nothing happens, from battery statistics."""
    uid = app_uid(d.shell("cmd", "package", "list", "packages", "-U", PACKAGE, check=False))
    d.shell("input", "keyevent", "KEYCODE_HOME")
    time.sleep(3)
    d.shell("dumpsys", "battery", "unplug", check=False)
    try:
        d.shell("dumpsys", "batterystats", "--checkin", check=False)
        d.shell("dumpsys", "batterystats", "--reset", check=False)
        time.sleep(seconds)
        checkin = d.shell("dumpsys", "batterystats", "--checkin", check=False)
    finally:
        d.shell("dumpsys", "battery", "reset", check=False)
    # No line for the app means Android booked no CPU to it at all.
    return (checkin_cpu_ms(checkin, uid) or 0) if uid and "9," in checkin else None


def sensor_watch(d: Device, app_apk: str) -> None:
    """Decision 044 on a real Android: see the top of this file."""
    # "install -g" gives Usage Access too; on a person's phone it is off until they turn it on.
    # Changed while the app is away, as in Settings: it looks again when it comes back to the screen.
    d.shell("input", "keyevent", "KEYCODE_HOME")
    time.sleep(2)
    _usage_access(d, "ignore")
    d.shell("am", "start", "-W", "-n", ACTIVITY)
    d.wait_for(SENSOR_TITLE, timeout=60, scroll=True)
    for _ in range(6):
        button = find_after(d.nodes(), SENSOR_TITLE, SENSOR_OPEN)
        if button is not None:
            break
        d.nudge()
    else:
        d.screenshot("missing-sensor-button")
        raise AssertionError("no button on the camera and microphone card")
    d.tap_node(button)
    if _watching(d):
        raise AssertionError("the watch runs although nobody turned it on")
    d.tap(SENSOR_SWITCH)
    d.wait_for(SENSOR_IDLE, scroll=True)
    _wait("the watch as a foreground service", 15, lambda: _watching(d))
    d.wait_for(SENSOR_ASK_ACCESS, scroll=True)
    d.screenshot("sensor-watch-on")
    # What the user does in Settings > Special app access > Usage access.
    _usage_access(d, "allow")
    times = {sensor: _one_use(d, sensor) for sensor in ("camera", "microphone")}
    _open_sensors(d)
    who = d.wait_for(SENSOR_WHO, scroll=True)
    print(f"the list of the last days says {who.text!r}")
    d.screenshot("sensor-history")
    idle = _idle_cost(d)
    print(f"the watch with nothing happening: {idle} ms of CPU in 30 s")
    # An update ends the app; the watch must go on without anyone opening it.
    print(d.run("install", "-r", app_apk).strip())
    _wait("the watch after an update of the app", 60, lambda: _watching(d))
    print("the watch went on by itself after an app update")
    _open_sensors(d)
    d.tap(SENSOR_SWITCH)
    _wait("the end of the watch after it was turned off", 15, lambda: not _watching(d))
    print("turned off: the service is gone")
    late = {f"{s} {k}": v for s, t in times.items() for k, v in t.items() if v > 5_000}
    if late:
        raise AssertionError(f"the notification came later than 5 s: {late}")


def sizes(text: str) -> list[int]:
    """The amounts in 'Sent 2.1 MB · while not on screen 0 B', in bytes, as Android writes them (kB = 1000)."""
    return [round(float(n.replace(",", "")) * {"B": 1, "kB": 10**3, "MB": 10**6, "GB": 10**9}[unit]) for n, unit in re.findall(SIZE, text)]


@dataclass
class DataLine:
    total: int
    sent: int
    background: int
    just_now: int | None


def data_line(nodes: list[Node]) -> DataLine | None:
    """The dummy's row, when all of it is on the screen."""
    # A real screen also has parts without text between the lines: the bar, the icon, the row itself.
    nodes = [n for n in nodes if n.text]
    label = find(nodes, DATA_LABEL)
    if label is None:
        return None
    after = nodes[nodes.index(label) + 1:]
    total = next((n for n in after[:2] if re.fullmatch(SIZE, n.text)), None)
    sent = next((i for i, n in enumerate(after[:4]) if re.search(DATA_SENT, n.text)), None)
    # Something must follow, or a "Just now" line could be hidden below the screen.
    if total is None or sent is None or len(sizes(after[sent].text)) != 2 or len(after) <= sent + 1:
        return None
    new = after[sent + 1] if re.search(DATA_JUST_NOW, after[sent + 1].text) else None
    out, background = sizes(after[sent].text)
    return DataLine(sizes(total.text)[0], out, background, sizes(new.text)[0] if new else None)


def data_row(d: Device, timeout: float, good) -> tuple[DataLine | None, int, bool]:
    """Looks until the dummy's row satisfies `good`: the row, the phone's time just before that
    look, and whether it did. Scrolls when the row is cut off or has gone from the screen."""
    deadline = time.time() + timeout
    line, looked, lost = None, 0, None
    while time.time() < deadline:
        looked = _device_ms(d)
        nodes = d.nodes()
        seen = data_line(nodes)
        if seen:
            line, lost = seen, None
            if good(seen):
                return seen, looked, True
        elif find(nodes, DATA_LABEL):
            lost = None
            d.nudge()  # its last lines are below the screen
        else:
            lost = lost or Sweep(down=False)  # most data comes first, so it is rather above
            d.swipe(up=lost.down(nodes))
    return line, looked, False


class _Counterpart(socketserver.BaseRequestHandler):
    """The other end of the dummy's traffic: reads all it sends, then answers with 5,000,000 bytes."""

    def handle(self) -> None:
        while self.request.recv(65536):
            pass
        self.request.sendall(bytes(5_000_000))


def data_use(d: Device, data_apk: str) -> None:
    """Decision 045 on a real Android: see the top of this file."""
    print(d.run("install", "-r", data_apk).strip())
    d.shell("input", "keyevent", "KEYCODE_HOME")
    time.sleep(2)
    _usage_access(d, "ignore")
    d.shell("am", "start", "-W", "-n", ACTIVITY)
    d.tap(DATA_HOME, scroll=True)
    d.wait_for(DATA_ASK_ACCESS)
    d.screenshot("data-no-access")
    server = socketserver.ThreadingTCPServer(("127.0.0.1", 0), _Counterpart)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    port = str(server.server_address[1])

    def log() -> str:
        return d.run("logcat", "-d", "-v", "epoch", "-s", "NirapottaDataTest:*", check=False)

    def done(after_ms: int) -> int | None:
        said = re.findall(r"^\s*(\d+)\.(\d{3}) .*NirapottaDataTest\s*: data done\s*$", log(), re.M)
        ms = int(said[-1][0]) * 1000 + int(said[-1][1]) if said else 0
        return ms if ms >= after_ms else None

    def row(what: str, timeout: float, good) -> tuple[DataLine, int]:
        line, looked, ok = data_row(d, timeout, good)
        if ok:
            return line, looked
        d.screenshot("missing-data")
        raise AssertionError(f"not within {timeout:.0f}s: {what}; last {line}; on screen {[n.text for n in d.nodes() if n.text][:40]}; the dummy said {log()!r}")
    try:
        _usage_access(d, "allow")
        begin = _device_ms(d)
        d.shell("am", "start", "-W", "-n", DATA_ACTIVITY, "--ei", "port", port)
        _wait("the dummy's transfer", 40, lambda: done(begin))
        d.shell("am", "start", "-W", "-n", ACTIVITY)
        d.wait_for(DATA_LABEL, scroll=True)
        # 7,000,000 bytes and the network's own wrapping, which Android counts too.
        first, _ = row("7 MB for the dummy", 90, lambda r: r.total >= 7_000_000)
        print(f"data: 2,000,000 sent and 5,000,000 received by the dummy; Nirapotta shows {first}")
        d.screenshot("data-by-app")
        if first.total > 8_000_000 or not 2_000_000 <= first.sent <= 2_500_000:
            raise AssertionError(f"the amounts are wrong: {first}")
        # Again, with Nirapotta in front while it happens.
        begin = _device_ms(d)
        d.shell("am", "start", "-W", "-n", DATA_ACTIVITY, "--activity-clear-task", "--ei", "port", port, "--ei", "delay", "7")
        d.shell("am", "start", "-W", "-n", ACTIVITY)
        ended = _wait("the dummy's second transfer", 60, lambda: done(begin))
        second, looked = row("14 MB for the dummy, just now", 90, lambda r: r.total >= 14_000_000 and r.just_now is not None)
        print(f"data: the same again behind Nirapotta; it shows {second}, at most {max(0, looked - ended)} ms after it ended")
        d.screenshot("data-just-now")
        if second.background - first.background < 6_000_000:
            raise AssertionError(f"traffic behind another app was not counted as such: {first}, then {second}")
    finally:
        server.shutdown()
        server.server_close()
    d.shell("input", "keyevent", "KEYCODE_BACK")


# "Total cpu time: u=1s 234ms s=56ms" in dumpsys batterystats; times may carry h/m/s/ms parts.
CPU_LINE = re.compile(r"Total cpu time: u=(?P<u>[0-9hms ]+?) s=(?P<s>[0-9hms ]+?)(?:\s|$)")
# Android 14+ (WorkManager uses a JobScheduler namespace):
#   JOB androidx.work.systemjobscheduler:u0a192/1: 81ee555 @androidx.work.systemjobscheduler@<package>/androidx.work...SystemJobService
# Older: JOB #u0a190/7: 1a2b3c <package>/androidx.work...SystemJobService
JOB_LINE = re.compile(
    r"JOB #?(?:(?P<ns>[\w.]+):)?u\d+a\d+/(?P<id>\d+): \S+ (?:@[\w.]+@)?" + re.escape(PACKAGE)
    + r"/androidx\.work\.impl\.background\.systemjob\.SystemJobService")


def find_job(dump: str) -> tuple[str | None, str] | None:
    """(namespace or None, job id) of the WorkManager job, from 'dumpsys jobscheduler'."""
    m = JOB_LINE.search(dump)
    return (m.group("ns"), m.group("id")) if m else None


def duration_ms(text: str) -> int:
    """'1s 234ms' -> 1234; '2m 3s' -> 123000."""
    total = 0
    for value, unit in re.findall(r"(\d+)(ms|h|m|s)", text):
        total += int(value) * {"ms": 1, "s": 1000, "m": 60_000, "h": 3_600_000}[unit]
    return total


def job_exists(run_output: str) -> bool:
    """'cmd jobscheduler run -f' says "Running job" for a real job, "Could not find job" otherwise."""
    return "Running job" in run_output and "Could not find" not in run_output


def cpu_ms(batterystats: str) -> int | None:
    m = CPU_LINE.search(batterystats)
    return duration_ms(m.group("u")) + duration_ms(m.group("s")) if m else None


def checkin_cpu_ms(checkin: str, uid: str) -> int | None:
    """From 'dumpsys batterystats --checkin' (the CSV Battery Historian reads): the line
    '9,<uid>,l,cpu,<user ms>,<system ms>,...' gives the app's CPU time since the reset."""
    for line in checkin.splitlines():
        f = line.strip().split(",")
        if len(f) >= 6 and f[1] == uid and f[2] == "l" and f[3] == "cpu" and f[4].isdigit() and f[5].isdigit():
            return int(f[4]) + int(f[5])
    return None


def proc_cpu_ticks(stat: str) -> int | None:
    """utime + stime (fields 14 and 15, clock ticks of 10 ms) from /proc/<pid>/stat. The
    process name in brackets may hold spaces, so count from after the closing bracket."""
    _, _, rest = stat.rpartition(")")
    fields = rest.split()
    if len(fields) < 13 or not fields[11].isdigit() or not fields[12].isdigit():
        return None
    return int(fields[11]) + int(fields[12])


def app_uid(package_list: str) -> str | None:
    """'package:io.github... uid:10192' from 'cmd package list packages -U <package>'."""
    m = re.search(r"package:" + re.escape(PACKAGE) + r"\s+uid:(\d+)", package_list)
    return m.group(1) if m else None


def checkin_process(checkin: str, uid: str, name: str) -> tuple[int, int] | None:
    """'9,<uid>,l,pr,"<process>",<user ms>,<system ms>,<foreground ms>,<starts>,<anrs>,<crashes>'
    from 'dumpsys batterystats --checkin' (the name in quotes on Android 14): the process's CPU
    and how often it started."""
    for line in checkin.splitlines():
        f = line.strip().split(",")
        if len(f) >= 9 and f[1] == uid and f[2] == "l" and f[3] == "pr" and f[4].strip('"') == name \
                and f[5].isdigit() and f[6].isdigit() and f[8].isdigit():
            return int(f[5]) + int(f[6]), int(f[8])
    return None


def _pid(d: "Device") -> str:
    return d.shell("pidof", PACKAGE, check=False).strip().split(" ")[0]


# WorkManager's own line (INFO, kept in release builds) when a worker has really run.
WORKER_DONE = re.compile(r"Worker result (?:SUCCESS|FAILURE|RETRY) for .*NewAppWorker")


def worker_runs(logcat: str) -> int:
    return sum(1 for line in logcat.splitlines() if WORKER_DONE.search(line))


def _device_ms(d: "Device") -> int:
    out = d.shell("date", "+%s", check=False).strip()
    return int(out) * 1000 if out.isdigit() else 0


def _advance_clock(d: "Device", minutes: int = 16) -> bool:
    """WorkManager does not run a periodic worker before its period is up, even when JobScheduler
    is forced; so move the phone's clock past the 15 minutes, as if the time had passed."""
    target = _device_ms(d) + minutes * 60_000
    d.shell("cmd", "alarm", "set-time", str(target), check=False)
    return _device_ms(d) >= target - 10_000


def _force_check(d: "Device") -> str:
    """One background check as Android would start it every 15 minutes."""
    if not _advance_clock(d):
        return "the clock could not be moved forward"
    found = find_job(d.shell("dumpsys", "jobscheduler", check=False))  # a time change may reschedule
    if not found:
        return "no WorkManager job"
    namespace, job = found
    run = ["cmd", "jobscheduler", "run", "-f"] + (["-n", namespace] if namespace else []) + [PACKAGE, job]
    out = d.shell(*run, check=False).strip()
    time.sleep(8)
    return out


def _measure(d: "Device", uid: str, runs: int) -> dict:
    """Battery statistics from zero, `runs` background checks, then the app's CPU and process starts,
    and from WorkManager's log how many times the check itself really ran."""
    d.shell("dumpsys", "batterystats", "--checkin", check=False)  # book earlier CPU before the reset
    d.shell("dumpsys", "batterystats", "--reset", check=False)
    d.run("logcat", "-c", check=False)
    said = [_force_check(d) for _ in range(runs)]
    checkin = d.shell("dumpsys", "batterystats", "--checkin", check=False)
    logcat = d.run("logcat", "-d", "-s", "WM-WorkerWrapper:*", "WM-SystemJobService:*", "WM-Processor:*", check=False)
    process = checkin_process(checkin, uid, PACKAGE)
    return {
        "runs": runs,
        "worker_runs": worker_runs(logcat),
        "cpu_ms": checkin_cpu_ms(checkin, uid),
        "starts": process[1] if process else None,
        "said": sorted(set(said)),
        "lines": [line for line in checkin.splitlines() if line.startswith(f"9,{uid},l,") and line.split(",")[3] in ("cpu", "pr", "jb")]
                 + [line.strip() for line in logcat.splitlines() if "WM-" in line][-6:],
    }


def _kill_in_background(d: "Device") -> bool:
    """What Android does to a cached app it needs the memory back from: the process goes, the
    app is not 'stopped' (unlike force-stop, after which Android drops the app's jobs)."""
    d.shell("am", "kill", PACKAGE, check=False)
    time.sleep(3)
    return _pid(d) == ""


def background_cost(d: "Device", warm_runs: int = 4) -> dict | None:
    """Day 25: Android's own accounting of what the 15-minute new-app check costs, from battery
    statistics. Three figures: checks while the app's process is still there (the app was used
    recently), a check that has to start the process (usual on a phone, where Android reclaims
    idle apps), and that again after Android's own optimisation of the app's code (what a phone
    does when idle and charging). Each check is confirmed by WorkManager's log.
    The emulator's CPU is faster than a phone's: read it as an order of magnitude."""
    if not find_job(d.shell("dumpsys", "jobscheduler", check=False)):
        ours = [line.strip() for line in d.shell("dumpsys", "jobscheduler", check=False).splitlines() if PACKAGE in line][:8]
        print("background check: no WorkManager job found; not measured. Lines about the app:", *ours, sep="\n  ")
        return None
    uid = app_uid(d.shell("cmd", "package", "list", "packages", "-U", PACKAGE, check=False))
    if not uid:
        print("background check: the app's uid was not found; not measured")
        return None
    d.shell("input", "keyevent", "KEYCODE_HOME", check=False)
    time.sleep(3)
    d.shell("settings", "put", "global", "auto_time", "0", check=False)  # keep the moved clock
    # Battery statistics only count while on battery; the emulator says it is charging.
    d.shell("dumpsys", "battery", "unplug", check=False)
    results = {}
    try:
        results["warm"] = _measure(d, uid, warm_runs)
        if _kill_in_background(d):
            results["cold"] = _measure(d, uid, 1)
            compiled = d.shell("cmd", "package", "compile", "-m", "speed-profile", "-f", PACKAGE, check=False).strip()
            print(f"background check: speed-profile compile said {compiled!r}")
            if _kill_in_background(d):
                results["optimised"] = _measure(d, uid, 1)
        else:
            print("background check: the app's process would not go away (am kill)")
    finally:
        d.shell("dumpsys", "battery", "reset", check=False)
        d.shell("settings", "put", "global", "auto_time", "1", check=False)
    for name, m in results.items():
        print(f"background check, {name}: {m['worker_runs']} of {m['runs']} check(s) ran, app CPU {m['cpu_ms']} ms, "
              f"process starts {m['starts']}, JobScheduler said {m['said']}", *m["lines"], sep="\n  ")

    def per_run(m: dict | None) -> int | None:
        ok = m and m["cpu_ms"] is not None and m["worker_runs"] == m["runs"]
        return round(m["cpu_ms"] / m["runs"]) if ok else None

    result = {"warm_ms_per_run": per_run(results.get("warm")), "cold_ms": per_run(results.get("cold")),
              "optimised_cold_ms": per_run(results.get("optimised"))}
    if result["warm_ms_per_run"] is None and result["cold_ms"] is None:
        print("background check: no run with the check confirmed and battery statistics; not measured")
        return None
    print(f"background check measured (app CPU, batterystats; each check confirmed by WorkManager's log): "
          f"process already there {result['warm_ms_per_run']} ms per check, with a process start {result['cold_ms']} ms, "
          f"after optimisation {result['optimised_cold_ms']} ms")
    return result


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--app", required=True)
    p.add_argument("--fixture", required=True)
    p.add_argument("--risky", help="the riskyaccess test app; its accessibility service is turned on before the scan")
    p.add_argument("--sensor", help="the sensoruse test app; opens the camera and microphone for the watch to see")
    p.add_argument("--data", help="the datause test app; sends and receives a known amount for the list to show")
    p.add_argument("--out", type=Path, default=Path("e2e"))
    a = p.parse_args(argv)

    d = Device(a.out)
    print(d.run("install", "-r", "-g", a.app).strip())
    print(d.run("install", "-r", a.fixture).strip())
    if a.risky:
        print(d.run("install", "-r", a.risky).strip())
        # What the user does in Settings > Accessibility; Android then binds the service.
        d.shell("settings", "put", "secure", "enabled_accessibility_services", RISKY_SERVICE)
        d.shell("settings", "put", "secure", "accessibility_enabled", "1")
        time.sleep(3)
        print("accessibility on for:", d.shell("settings", "get", "secure", "enabled_accessibility_services").strip())
    d.run("logcat", "-c", check=False)
    d.shell("am", "start", "-W", "-n", ACTIVITY)

    d.tap(START, timeout=60)
    d.screenshot("language")
    d.tap(NEXT)
    d.screenshot("consent")
    d.tap(AGREE)
    d.wait_for(HOME)
    d.screenshot("home")
    d.tap(SCAN, scroll=True)
    fake = d.wait_for(FAKE, timeout=120, scroll=True)
    print(f"found {fake.text!r}")
    d.screenshot("fake-found")
    d.wait_for(FIXTURE_LABEL, scroll=True)
    if a.risky:
        risky = d.wait_for(RISKY, scroll=True)
        print(f"found {risky.text!r}")
        d.wait_for(RISKY_LABEL, scroll=True)
        d.screenshot("risky-found")
    d.wait_for(LOG_OK, scroll=True)
    d.screenshot("log-intact")
    if a.risky:
        uninstall_and_live_score(d, a.risky)
    if a.data:
        data_use(d, a.data)
    if a.sensor:
        print(d.run("install", "-r", "-g", a.sensor).strip())
        # Before the background check below: Android never ends an app whose foreground service runs.
        sensor_watch(d, a.app)

    crashes = d.crashes()
    if crashes or not d.alive():
        print(crashes or "the app is no longer running", file=sys.stderr)
        return 1
    # After the crash check: measuring sends the app to the background, moves the clock and ends its process.
    cost = background_cost(d)
    # About ten times what Android run 43 measured (26 ms with the process there, 97 ms with a
    # start): catches a check that starts doing real work every time, not emulator noise.
    if cost and ((cost["warm_ms_per_run"] or 0) > 300 or (cost["cold_ms"] or 0) > 2000):
        print(f"background check too costly: {cost}", file=sys.stderr)
        return 1
    crashes = d.crashes()
    if crashes:
        print("crashed during the background check:\n" + crashes, file=sys.stderr)
        return 1
    print("OK: onboarding, consent, scan, fake bKash flagged" + (", screen-control app flagged, uninstalled, live score updated twice" if a.risky else "")
          + (", camera and microphone use reported" if a.sensor else "")
          + (", internet data counted" if a.data else "") + ", log intact"
          + (", background check measured" if cost else ", background check NOT measured") + ", no crash")
    return 0


if __name__ == "__main__":
    sys.exit(main())
