import unittest

import check_public_links as c


class LinksTest(unittest.TestCase):
    def test_finds_every_link_in_the_source(self):
        found = c.links()
        for name in c.SOURCES:
            self.assertTrue(found[name].startswith(c.REPO + "/"), (name, found[name]))

    def test_both_apps_link_the_same_policy(self):
        found = c.links()
        self.assertEqual(found["Android privacy policy"], found["Windows privacy policy"])
        self.assertTrue(found["Android privacy policy"].endswith("/docs/PRIVACY_POLICY.md"))


if __name__ == "__main__":
    unittest.main()
