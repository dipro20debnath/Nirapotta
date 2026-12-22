"""The logo's generated files are current, and no launcher shape cuts it. Part of Nirapotta, GPL-3.0."""
import math
import struct
import unittest

import logo


class LogoTest(unittest.TestCase):
    def test_generated_files_are_current(self):
        self.assertEqual(logo.stale(), [])

    def test_the_launcher_icon_stays_in_the_safe_circle(self):
        for _, path in logo.placed("detailed", 54, logo.LAUNCHER_RADIUS):
            for p in logo.flatten(path):
                self.assertLessEqual(math.dist(p, (54, 54)), 33)

    def test_both_hands_leave_a_gap_between_them(self):
        for form in ("detailed", "small"):
            self.assertLess(max(x for x, _ in logo.flatten(logo.LOGO[form]["palm"])), 49)

    def test_the_windows_icon_has_every_size(self):
        data = (logo.ROOT / logo.ICO).read_bytes()
        count = struct.unpack("<HHH", data[:6])[2]
        self.assertEqual(sorted((data[6 + 16 * i] or 256) for i in range(count)), logo.ICO_SIZES)


if __name__ == "__main__":
    unittest.main()
