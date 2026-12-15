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
Fails if the app crashes. Works with the release (R8) build, which is the point: R8
problems only show when the app runs. Used by .github/workflows/android.yml.

  android_e2e.py --app Nirapotta-release-test.apk --fixture testapp-fakemfs-debug.apk \
      --risky testapp-riskyaccess-debug.apk --out e2e/

Matches text in Bengali or English, whichever language the app shows.
"""
from __future__ import annotations

import argparse
import os
import re
import subprocess
import sys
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
        deadline = time.time() + timeout
        swipes = 0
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
                self.swipe(up=swipes % 12 < 6)
                swipes += 1
            else:
                time.sleep(1)
        self.screenshot(f"missing-{re.sub(r'[^a-z]+', '-', pattern.lower())[:30]}")
        visible = [n.text for n in self.nodes() if n.text]
        raise AssertionError(f"not found within {timeout:.0f}s: {pattern}\nOn screen: {visible[:40]}")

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
        """A short scroll down, so the end of a card comes into view without losing its top."""
        x = self.width // 2
        self.shell("input", "swipe", str(x), str(int(self.height * 0.6)), str(x), str(int(self.height * 0.4)), "300")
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
    print("OK: onboarding, consent, scan, fake bKash flagged" + (", screen-control app flagged, uninstalled, live score updated twice" if a.risky else "") + ", log intact"
          + (", background check measured" if cost else ", background check NOT measured") + ", no crash")
    return 0


if __name__ == "__main__":
    sys.exit(main())
