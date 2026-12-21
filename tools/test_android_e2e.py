import unittest
from unittest import mock

import android_e2e as e2e

DUMP = """UI hierchary dumped to: /sdcard/nirapotta-ui.xml
<?xml version='1.0' encoding='UTF-8' standalone='yes' ?><hierarchy rotation="0">
<node index="0" text="" resource-id="" class="android.widget.FrameLayout" package="io.github.dipro20debnath.nirapotta" content-desc="" bounds="[0,0][1080,2400]">
<node index="0" text="আপনার ফোনের নিরাপত্তা" class="android.widget.TextView" content-desc="" bounds="[100,200][980,300]" />
<node index="1" text="সম্ভাব্য ভুয়া bKash / Nagad / ব্যাংক অ্যাপ" class="android.widget.TextView" content-desc="" bounds="[40,900][1040,1000]" />
<node index="2" text="" class="android.view.View" content-desc="Scan now" bounds="[40,2100][1040,2244]" />
</node></hierarchy>"""


class DumpTest(unittest.TestCase):
    def test_parses_text_bounds_and_bengali(self):
        nodes = e2e.parse_dump(DUMP)
        self.assertEqual(4, len(nodes))
        self.assertIsNotNone(e2e.find(nodes, e2e.HOME))
        self.assertIsNotNone(e2e.find(nodes, e2e.FAKE))

    def test_matches_content_description_and_centre(self):
        node = e2e.find(e2e.parse_dump(DUMP), e2e.SCAN)
        self.assertEqual((540, 2172), node.center)

    def test_whole_label_only(self):
        # "Next" must not match a sentence that merely contains the word.
        self.assertIsNone(e2e.find([e2e.Node("Next, open the app", "", (0, 0, 1, 1))], e2e.NEXT))


class FindAfterTest(unittest.TestCase):
    def test_details_of_the_right_card(self):
        nodes = [
            e2e.Node("bKash (Nirapotta test)", "", (0, 0, 10, 10)),
            e2e.Node("Details", "", (0, 10, 10, 20)),
            e2e.Node("Screen helper (Nirapotta test)", "", (0, 30, 10, 40)),
            e2e.Node("Details", "", (0, 50, 10, 60)),
        ]
        self.assertEqual((5, 55), e2e.find_after(nodes, e2e.RISKY_LABEL, e2e.DETAILS).center)

    def test_none_when_the_button_is_below_the_screen(self):
        nodes = [e2e.Node("Details", "", (0, 0, 10, 10)), e2e.Node("Screen helper (Nirapotta test)", "", (0, 30, 10, 40))]
        self.assertIsNone(e2e.find_after(nodes, e2e.RISKY_LABEL, e2e.DETAILS))
        self.assertIsNone(e2e.find_after(nodes[:1], e2e.RISKY_LABEL, e2e.DETAILS))

    def test_uninstall_texts_match_the_app_strings(self):
        self.assertIsNotNone(e2e.find([e2e.Node("Screen helper (Nirapotta test) আনইনস্টল করুন", "", (0, 0, 1, 1))], e2e.UNINSTALL))
        self.assertIsNotNone(e2e.find([e2e.Node("Uninstall Screen helper (Nirapotta test)", "", (0, 0, 1, 1))], e2e.UNINSTALL))
        self.assertIsNotNone(e2e.find([e2e.Node("Screen helper (Nirapotta test) আনইনস্টল হয়েছে। স্কোর নতুন করে হিসাব হয়েছে।", "", (0, 0, 1, 1))], e2e.UNINSTALLED))
        self.assertIsNotNone(e2e.find([e2e.Node("সরানো হয়েছে: Screen helper (Nirapotta test)", "", (0, 0, 1, 1))], e2e.LIVE_REMOVED))
        self.assertIsNotNone(e2e.find([e2e.Node("Newly installed: bKash (Nirapotta test), Screen helper (Nirapotta test)", "", (0, 0, 1, 1))], e2e.LIVE_INSTALLED))


class AnrTest(unittest.TestCase):
    def nodes(self, title):
        return [e2e.Node(title, "", (0, 0, 100, 40)), e2e.Node("Close app", "", (0, 50, 100, 90)), e2e.Node("Wait", "", (0, 100, 100, 140))]

    def test_another_apps_dialog_is_waited_out(self):
        wait = e2e.foreign_anr(self.nodes("Pixel Launcher isn't responding"))
        self.assertEqual("Wait", wait.text)
        self.assertIsNone(e2e.own_anr(self.nodes("Pixel Launcher isn't responding")))

    def test_our_own_dialog_is_a_failure(self):
        self.assertIsNone(e2e.foreign_anr(self.nodes("Nirapotta isn't responding")))
        self.assertEqual("Nirapotta isn't responding", e2e.own_anr(self.nodes("Nirapotta isn't responding")))

    def test_no_dialog(self):
        self.assertIsNone(e2e.foreign_anr([e2e.Node("Get started", "", (0, 0, 1, 1))]))


class BatteryParseTest(unittest.TestCase):
    def test_durations(self):
        self.assertEqual(1234, e2e.duration_ms("1s 234ms"))
        self.assertEqual(123000, e2e.duration_ms("2m 3s"))
        self.assertEqual(56, e2e.duration_ms("56ms"))

    def test_cpu_line(self):
        stats = "  u0a190:\n    Total cpu time: u=1s 20ms s=310ms \n    Job io.github...: 4s realtime (5 times)"
        self.assertEqual(1330, e2e.cpu_ms(stats))
        self.assertIsNone(e2e.cpu_ms("nothing here"))

    def test_checkin_cpu(self):
        checkin = "9,0,i,vers,36,214,AP1A,AP1A\n9,10192,l,pwi,uid,0.1\n9,10192,l,cpu,1234,56,0\n9,10193,l,cpu,999,1,0"
        self.assertEqual(1290, e2e.checkin_cpu_ms(checkin, "10192"))
        self.assertIsNone(e2e.checkin_cpu_ms(checkin, "10500"))

    def test_proc_cpu_ticks(self):
        # pid (comm) state ppid pgrp session tty tpgid flags minflt cminflt majflt cmajflt utime stime ...
        stat = "4321 (io.github.dipro20debnath.nirapotta) S 300 300 0 0 -1 1077952832 9000 0 12 0 57 23 0 0 10 -10 30"
        self.assertEqual(80, e2e.proc_cpu_ticks(stat))
        self.assertIsNone(e2e.proc_cpu_ticks(""))

    def test_checkin_process(self):
        # 9,<uid>,l,pr,<process>,<user ms>,<system ms>,<foreground ms>,<starts>,<anrs>,<crashes>
        checkin = ("9,10192,l,pr,io.github.dipro20debnath.nirapotta,640,150,0,1,0,0\n"
                   "9,10192,l,pr,io.github.dipro20debnath.nirapotta:other,5,5,0,3,0,0\n"
                   "9,10193,l,pr,io.github.dipro20debnath.nirapotta,1,1,0,9,0,0")
        self.assertEqual((790, 1), e2e.checkin_process(checkin, "10192", e2e.PACKAGE))
        # As printed by the API 34 emulator in CI (Android run 43): the name in quotes.
        self.assertEqual((0, 1), e2e.checkin_process('9,10192,l,pr,"io.github.dipro20debnath.nirapotta",0,0,0,1,0,0', "10192", e2e.PACKAGE))
        self.assertIsNone(e2e.checkin_process(checkin, "10500", e2e.PACKAGE))

    def test_worker_runs(self):
        log = ("11-21 17:50:01.1 I WM-WorkerWrapper: Worker result SUCCESS for Work [ id=1, tags={ io.github.dipro20debnath.nirapotta.background.NewAppWorker } ]\n"
               "11-21 17:50:09.1 D WM-WorkerWrapper: Delaying execution for io.github.dipro20debnath.nirapotta.background.NewAppWorker because it is being executed before schedule.\n"
               "11-21 17:50:17.1 I WM-WorkerWrapper: Worker result SUCCESS for Work [ id=1, tags={ io.github.dipro20debnath.nirapotta.background.NewAppWorker } ]")
        self.assertEqual(2, e2e.worker_runs(log))
        self.assertEqual(0, e2e.worker_runs(""))

    def test_app_uid(self):
        self.assertEqual("10192", e2e.app_uid("package:io.github.dipro20debnath.nirapotta uid:10192\n"))
        self.assertIsNone(e2e.app_uid("package:other.app uid:10001"))

    def test_job_exists(self):
        self.assertTrue(e2e.job_exists("Running job [FORCED]"))
        self.assertFalse(e2e.job_exists("Could not find job 5 in package io.github.dipro20debnath.nirapotta"))

    def test_job_id_old_layout(self):
        dump = "  JOB #u0a190/7: 1a2b3c io.github.dipro20debnath.nirapotta/androidx.work.impl.background.systemjob.SystemJobService"
        self.assertEqual((None, "7"), e2e.find_job(dump))

    def test_job_id_android_14_namespace(self):
        # As printed by the API 34 emulator in CI (Android run 34).
        dump = "  JOB androidx.work.systemjobscheduler:u0a192/1: 81ee555 @androidx.work.systemjobscheduler@io.github.dipro20debnath.nirapotta/androidx.work.impl.background.systemjob.SystemJobService"
        self.assertEqual(("androidx.work.systemjobscheduler", "1"), e2e.find_job(dump))


class SweepTest(unittest.TestCase):
    def test_turns_round_at_the_ends_of_the_page(self):
        # A page of five screens, looked at from the third, as Device.wait_for does it.
        sweep, at, seen = e2e.Sweep(), 2, []
        for _ in range(14):
            seen.append(at)
            down = sweep.down([e2e.Node(f"screen {at}", "", (0, 0, 1, 1))])
            at = min(at + 1, 4) if down else max(at - 1, 0)
        self.assertEqual({0, 1, 2, 3, 4}, set(seen))
        self.assertEqual([2, 3, 4, 4, 3, 2, 1, 0, 0, 1], seen[:10])

    def test_turns_round_in_a_very_long_list(self):
        sweep = e2e.Sweep()
        ways = [sweep.down([e2e.Node(str(i), "", (0, 0, 1, 1))]) for i in range(40)]
        self.assertIn(False, ways)
        self.assertTrue(all(ways[:15]))


class DataTest(unittest.TestCase):
    @staticmethod
    def nodes(*texts):
        """With an empty node before every line, as Compose puts there on a real screen."""
        return [n for t in texts for n in (e2e.Node("", "", (0, 0, 1, 1)), e2e.Node(t, "", (0, 0, 1, 1)))]

    def test_sizes(self):
        self.assertEqual([2_100_000, 0], e2e.sizes("Sent 2.1 MB · while not on screen 0 B"))
        self.assertEqual([12_000, 1_500_000_000], e2e.sizes("12 kB, 1.5\u202fGB"))

    def test_reads_the_screen_ci_saw(self):
        nodes = self.nodes(
            "Mobile 0 B · Wi-Fi 9.0 MB", "Sent 68 kB · while not on screen 118 kB", "Data user (Nirapotta test)", "7.3 MB",
            "Mobile 0 B · Wi-Fi 7.3 MB", "Sent 2.1 MB · while not on screen 0 B", "Google Play services and 1 more (Android counts them together)", "5.0 MB")
        self.assertEqual(e2e.DataLine(7_300_000, 2_100_000, 0, None), e2e.data_line(nodes))

    def test_reads_the_dummys_row_and_not_its_neighbours(self):
        row = ["Data user (Nirapotta test)", "14.6 MB", "Mobile 0 B · Wi-Fi 14.6 MB", "Sent 4.2 MB · while not on screen 7.3 MB"]
        nodes = self.nodes("Android system", "20 MB", *row, "Just now +7.3 MB", "Other", "1 MB")
        self.assertEqual(e2e.DataLine(14_600_000, 4_200_000, 7_300_000, 7_300_000), e2e.data_line(nodes))
        self.assertIsNone(e2e.data_line(self.nodes(*row, "Other", "1 MB", "Mobile 1 MB · Wi-Fi 0 B", "Sent 1 kB · while not on screen 0 B", "Just now +9 MB")).just_now)
        self.assertIsNone(e2e.data_line(self.nodes(*row[:3])))
        self.assertIsNone(e2e.data_line(self.nodes(*row)), "a Just now line may be below the screen")
        self.assertIsNone(e2e.data_line(self.nodes("Other", "1 MB")))


class DataRowTest(unittest.TestCase):
    """Finding the dummy's row on a small screen (320 x 640), wherever the page stands."""
    ROW = ["Data user (Nirapotta test)", "7.3 MB", "Mobile 0 B · Wi-Fi 7.3 MB", "Sent 2.1 MB · while not on screen 0 B"]

    class Page:
        """24 px a line. A nudge drags 128 px; a swipe drags 288 px and may run on."""

        def __init__(self, lines, at, run_on):
            self.lines, self.at, self.run_on, self.clock = lines, at, run_on, 0
            self.moves = 0

        def nodes(self):
            shown = [(t, i * 24 - self.at) for i, t in enumerate(self.lines) if 0 <= i * 24 - self.at < 600]
            return [e2e.Node(text, "", (0, y, 320, y + 24)) for t, y in shown for text in ("", t)]

        def scroll(self, by):
            self.moves += 1
            self.at = max(0, min(self.at + by, len(self.lines) * 24 - 600))

        def nudge(self):
            self.scroll(128)

        def swipe(self, up):
            self.scroll((288 + self.run_on) * (1 if up else -1))

    def test_found_from_anywhere(self):
        above = [f"head {i}" for i in range(22)]
        below = [t for i in range(12) for t in (f"App {i}", "1 MB", "Mobile 0 B · Wi-Fi 1 MB", "Sent 1 kB · while not on screen 0 B")]
        with mock.patch.object(e2e, "_device_ms", lambda d: 0):
            for at in range(0, 1100, 40):  # 528 is the CI failure: the name just above the screen
                for run_on in (0, 150):
                    page = self.Page(above + self.ROW + below, at, run_on)
                    line, _, ok = e2e.data_row(page, 2, lambda r: r.total >= 7_000_000)
                    self.assertTrue(ok, f"from {at}, run on {run_on}")
                    self.assertEqual(2_100_000, line.sent)
                    self.assertLess(page.moves, 12, f"from {at}, run on {run_on}")

    def test_says_what_it_last_saw_when_never_good(self):
        with mock.patch.object(e2e, "_device_ms", lambda d: 0):
            line, _, ok = e2e.data_row(self.Page(self.ROW + ["end"] * 40, 0, 0), 0.05, lambda r: False)
        self.assertFalse(ok)
        self.assertEqual(7_300_000, line.total)


class SensorTest(unittest.TestCase):
    DUMP = """  Notification List:
    NotificationRecord(0x01: pkg=io.github.dipro20debnath.nirapotta.testfixture.fakemfs user=UserHandle{0} id=3 tag=null importance=3 key=0|x: Notification(channel=a))
          android.title=String (Not ours)
    NotificationRecord(0x02: pkg=io.github.dipro20debnath.nirapotta user=UserHandle{0} id=2 tag=null importance=2 key=0|x: Notification(channel=sensor_watch))
          android.title=String (Camera and microphone watch is on)
    NotificationRecord(0x03: pkg=io.github.dipro20debnath.nirapotta user=UserHandle{0} id=3 tag=null importance=4 key=0|x: Notification(channel=sensor_use))
          android.title=String (Camera in use)
          android.text=String (Probably Sensor user (Nirapotta test) · since 3:05 PM)
      mCreationTimeMs=1700000000000
      mUpdateTimeMs=1700000001234
"""

    def test_reads_our_notification_only(self):
        n = e2e.notice(self.DUMP, 3)
        self.assertEqual(("Camera in use", 1700000001234, 4), (n.title, n.posted_ms, n.importance))
        self.assertRegex(n.text, e2e.SENSOR_WHO)
        self.assertRegex(n.title, e2e.SENSOR_ON_TITLE["camera"])
        self.assertIsNone(e2e.notice(self.DUMP, 9))

    def test_last_time_the_dummy_spoke(self):
        log = ("  1700000000.100  5  5 I NirapottaSensorTest: camera on\n"
               "  1700000008.250  5  5 I NirapottaSensorTest: camera off\n"
               "  1700000020.007  5  5 I NirapottaSensorTest: camera on\n")
        self.assertEqual(1700000020007, e2e.fixture_ms(log, "camera on"))
        self.assertEqual(1700000008250, e2e.fixture_ms(log, "camera off"))
        self.assertIsNone(e2e.fixture_ms(log, "microphone on"))

    def test_pop_up_after_the_given_time(self):
        line = "  1700000010.100  5  5 I sysui_heads_up_status: [0|io.github.dipro20debnath.nirapotta|3|null|10192,1]\n"
        self.assertTrue(e2e.popped_up(line, 1700000009000))
        self.assertFalse(e2e.popped_up(line, 1700000020000))


if __name__ == "__main__":
    unittest.main()
