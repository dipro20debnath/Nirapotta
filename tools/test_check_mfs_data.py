import unittest

import check_mfs_data as c

GOOD = "a" * 64


def app(**kw):
    base = {"name": "bKash", "namesToMatch": ["bkash"], "packageName": "com.bKash.customerapp", "certSha256": [], "evidence": []}
    base.update(kw)
    return {"apps": [base]}


class MfsDataTest(unittest.TestCase):
    def test_shipped_file_is_valid(self):
        import json
        self.assertEqual(c.problems(json.loads(c.SOURCE.read_text(encoding="utf-8"))), [])

    def test_hash_with_one_collector_is_rejected(self):
        doc = app(certSha256=[GOOD], evidence=[{"certSha256": GOOD, "collectedBy": "dipro"}])
        self.assertTrue(any("two different collectors" in p for p in c.problems(doc)))

    def test_hash_with_two_collectors_is_accepted(self):
        doc = app(certSha256=[GOOD], evidence=[{"certSha256": GOOD, "collectedBy": "a"}, {"certSha256": GOOD, "collectedBy": "b"}])
        self.assertEqual(c.problems(doc), [])

    def test_uppercase_or_colon_hash_is_rejected(self):
        doc = app(certSha256=["AB:CD"], evidence=[])
        self.assertTrue(any("64 lowercase hex" in p for p in c.problems(doc)))

    def test_bad_package_name_is_rejected(self):
        self.assertTrue(c.problems(app(packageName="bkash app")))


if __name__ == "__main__":
    unittest.main()
