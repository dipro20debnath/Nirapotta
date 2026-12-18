import tempfile
import unittest
from pathlib import Path

import check_store as cs


class ListingTest(unittest.TestCase):
    def make(self, root: Path, **over):
        files = {"title.txt": "Nirapotta", "short_description.txt": "Finds fake apps.", "full_description.txt": "Long text."}
        files.update(over)
        for locale in cs.LOCALES:
            d = root / locale
            (d / "changelogs").mkdir(parents=True)
            (d / "changelogs" / "1.txt").write_text("First.", encoding="utf-8")
            for name, text in files.items():
                (d / name).write_text(text, encoding="utf-8")

    def test_committed_listing_passes(self):
        self.assertEqual(cs.listing_problems(), [])

    def test_committed_versions_agree(self):
        self.assertEqual(cs.version_problems(), [])

    def test_committed_policy_has_a_contact(self):
        self.assertEqual(cs.contact_problems(), [])

    def test_missing_or_mismatched_contact_is_reported(self):
        self.assertTrue(cs.contact_problems("যোগাযোগ: **[প্রকাশের আগে যোগাযোগের ইমেইল বসাতে হবে]**\nContact: x"))
        self.assertTrue(cs.contact_problems("যোগাযোগ: a@b.com\nContact: c@d.com."))
        self.assertEqual(cs.contact_problems("যোগাযোগ: a@b.com (লিখুন)\nContact: a@b.com."), [])

    def test_limits_count_bengali_characters(self):
        with tempfile.TemporaryDirectory() as t:
            self.make(Path(t), **{"short_description.txt": "ক" * 81})
            self.assertTrue(any("81 characters" in p for p in cs.listing_problems(Path(t))))

    def test_ranking_claims_and_emoji_are_refused(self):
        for bad in ("The best security app", "#1 scanner", "ফ্রি সুরক্ষা", "Safe 🔒"):
            with tempfile.TemporaryDirectory() as t:
                self.make(Path(t), **{"title.txt": bad})
                self.assertTrue(cs.listing_problems(Path(t)), bad)

    def test_free_inside_a_word_is_fine(self):
        with tempfile.TemporaryDirectory() as t:
            self.make(Path(t), **{"short_description.txt": "Works offline, ad-freely."})
            self.assertEqual(cs.listing_problems(Path(t)), [])


class ImageTest(unittest.TestCase):
    @staticmethod
    def png(path: Path, w: int, h: int, color_type: int, trns: bool = False) -> Path:
        import struct, zlib
        def chunk(kind: bytes, body: bytes) -> bytes:
            return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))
        body = chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, color_type, 0, 0, 0))
        if trns:
            body += chunk(b"tRNS", b"\x00\x00\x00\x00\x00\x00")
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(b"\x89PNG\r\n\x1a\n" + body + chunk(b"IEND", b""))
        return path

    def test_committed_images_pass(self):
        self.assertEqual([], cs.image_problems())

    def test_png_info(self):
        with tempfile.TemporaryDirectory() as t:
            self.assertEqual((1080, 1920, False), cs.png_info(self.png(Path(t, "a.png"), 1080, 1920, 2)))
            self.assertEqual((512, 512, True), cs.png_info(self.png(Path(t, "b.png"), 512, 512, 6)))
            self.assertTrue(cs.png_info(self.png(Path(t, "c.png"), 1080, 1920, 2, trns=True))[2])
            Path(t, "d.png").write_bytes(b"not a png")
            self.assertIsNone(cs.png_info(Path(t, "d.png")))

    def test_wrong_images_are_reported(self):
        with tempfile.TemporaryDirectory() as t:
            root = Path(t)
            for locale in cs.LOCALES:
                images = root / locale / "images"
                self.png(images / "icon.png", 512, 512, 6)
                self.png(images / "featureGraphic.png", 1024, 500, 6)  # alpha: not allowed
                self.png(images / "phoneScreenshots" / "1.png", 1080, 1920, 2)
                self.png(images / "phoneScreenshots" / "2.png", 720, 1280, 2)  # too small
                self.png(images / "phoneScreenshots" / "3.png", 1080, 2400, 2)  # beyond 2:1
            problems = cs.image_problems(root)
            text = "\n".join(problems)
            self.assertIn("featureGraphic.png: has an alpha channel", text)
            self.assertIn("3 screenshots, want 4 to 8", text)
            self.assertIn("2.png: 720 x 1280", text)
            self.assertIn("3.png: 1080 x 2400", text)


if __name__ == "__main__":
    unittest.main()
