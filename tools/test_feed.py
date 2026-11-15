import datetime as dt
import json
import unittest

import feed

BAZAAR = '''################################################################
# MalwareBazaar recent malware samples (CSV)                   #
################################################################
# "first_seen_utc","sha256_hash","md5_hash","sha1_hash","reporter","file_name"
"2026-11-15 01:02:03", "%s", "d41d8cd98f00b204e9800998ecf8427e", "da39a3ee5e6b4b0d3255bfef95601890afd80709", "someone", "invoice.exe"
"2026-11-15 01:00:00", "%s", "d41d8cd98f00b204e9800998ecf8427e", "da39a3ee5e6b4b0d3255bfef95601890afd80709", "someone", "x.apk"
''' % ("A" * 64, "b" * 64)

URLHAUS = '''# id,dateadded,url,url_status,last_online,threat,tags,urlhaus_link,reporter
"1","2026-11-15 00:00:00","http://Bad-Site.example/x.exe","online","","malware_download","exe","https://urlhaus.abuse.ch/url/1/","r"
"2","2026-11-15 00:00:00","https://raw.githubusercontent.com/a/b/c.exe","online","","malware_download","exe","https://urlhaus.abuse.ch/url/2/","r"
"3","2026-11-15 00:00:00","http://203.0.113.9:8080/i","online","","malware_download","elf","https://urlhaus.abuse.ch/url/3/","r"
"4","2026-11-15 00:00:00","http://bad-site.example/y","online","","malware_download","","https://urlhaus.abuse.ch/url/4/","r"
'''

NOW = dt.datetime(2026, 11, 15, 2, 17, tzinfo=dt.timezone.utc)


class ParseTest(unittest.TestCase):
    def test_bazaar_hashes_are_lowercased(self):
        self.assertEqual(feed.hashes_from_bazaar(BAZAAR), ["a" * 64, "b" * 64])

    def test_urlhaus_keeps_only_real_domains(self):
        # The urlhaus_link column must not add urlhaus.abuse.ch; IPs and shared hosts are skipped.
        self.assertEqual(feed.domains_from_urlhaus(URLHAUS), ["bad-site.example", "bad-site.example"])


class BuildTest(unittest.TestCase):
    def test_new_items_first_and_deduplicated(self):
        prev = {"version": 1, "sha256": ["c" * 64, "a" * 64], "domains": ["old.example"]}
        f = feed.build(["a" * 64], ["bad-site.example"], prev, NOW)
        self.assertEqual(f["sha256"], ["a" * 64, "c" * 64])
        self.assertEqual(f["domains"], ["bad-site.example", "old.example"])
        self.assertEqual(f["expires"], "2026-11-22T02:17:00Z")
        self.assertEqual(feed.problems(f), [])

    def test_version_always_increases(self):
        f = feed.build([], [], {"version": 9_999_999_999}, NOW)
        self.assertEqual(f["version"], 10_000_000_000)

    def test_cap_drops_oldest(self):
        prev = {"version": 1, "sha256": [f"{i:064x}" for i in range(feed.MAX_HASHES)]}
        f = feed.build(["f" * 64], [], prev, NOW)
        self.assertEqual(len(f["sha256"]), feed.MAX_HASHES)
        self.assertEqual(f["sha256"][0], "f" * 64)
        self.assertNotIn(f"{feed.MAX_HASHES - 1:064x}", f["sha256"])

    def test_problems_catch_bad_entries(self):
        f = feed.build(["a" * 64], [], None, NOW)
        f["sha256"].append("not-a-hash")
        f["domains"].append("-bad-.example")
        self.assertEqual(len(feed.problems(f)), 2)


class SignTest(unittest.TestCase):
    def test_round_trip_and_tamper(self):
        pem, public = feed.generate_key()
        data = feed.serialize(feed.build(["a" * 64], ["bad-site.example"], None, NOW))
        sig = feed.sign(data, pem)
        self.assertTrue(feed.verify(data, sig, public))
        self.assertFalse(feed.verify(data.replace(b"a" * 64, b"b" * 64), sig, public))
        _, other = feed.generate_key()
        self.assertFalse(feed.verify(data, sig, other))
        self.assertFalse(feed.verify(data, "bm90IGEgc2lnbmF0dXJl", public))

    def test_serialization_is_stable(self):
        f = feed.build(["a" * 64], [], None, NOW)
        self.assertEqual(feed.serialize(f), feed.serialize(json.loads(feed.serialize(f))))


if __name__ == "__main__":
    unittest.main()
