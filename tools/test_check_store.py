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


if __name__ == "__main__":
    unittest.main()
