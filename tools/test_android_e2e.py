import unittest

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


if __name__ == "__main__":
    unittest.main()
