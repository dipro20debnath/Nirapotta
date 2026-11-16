import copy
import json
import unittest

import event_chain as ec


def export(events, **chain):
    return {"format": ec.FORMAT, "version": 1, "platform": "test",
            "chain": {"head": events[-1]["hash"] if events else ec.GENESIS, **chain}, "events": events}


class ChainTest(unittest.TestCase):
    def setUp(self):
        self.events = json.loads(ec.VECTORS.read_text(encoding="utf-8"))["events"]

    def test_committed_vectors_are_current(self):
        self.assertEqual(json.loads(ec.VECTORS.read_text(encoding="utf-8")), ec.build_vectors())

    def test_intact_chain_verifies(self):
        self.assertTrue(ec.verify_export(export(self.events))[0])

    def test_edited_message_is_caught(self):
        e = copy.deepcopy(self.events)
        e[1]["message"] = e[1]["message"].replace("rina", "someone")
        ok, why = ec.verify_export(export(e))
        self.assertFalse(ok)
        self.assertIn("edited", why)

    def test_removed_event_is_caught(self):
        e = copy.deepcopy(self.events)
        del e[1]
        ok, why = ec.verify_export(export(e))
        self.assertFalse(ok)
        self.assertIn("removed", why)

    def test_cut_off_end_is_caught_by_head(self):
        doc = export(self.events)
        doc["events"] = doc["events"][:-1]
        self.assertFalse(ec.verify_export(doc)[0])

    def test_rewritten_chain_still_verifies_without_an_outside_anchor(self):
        # The limit, written down as a test: whoever rewrites every hash passes this check.
        # Only an anchor kept elsewhere (the Windows event-log checkpoint) can catch that.
        e = copy.deepcopy(self.events)
        e[1]["message"] = "{}"
        prev = ec.GENESIS
        for x in e:
            x["prev"] = prev
            x["hash"] = ec.event_hash(x["seq"], x["ts"], x["kind"], x["severity"], x["message"], prev)
            prev = x["hash"]
        self.assertTrue(ec.verify_export(export(e))[0])

    def test_newline_in_message_cannot_fake_another_field(self):
        a = ec.event_hash(1, "t", "k", "info", "m\n" + "0" * 64, "1" * 64)
        b = ec.event_hash(1, "t", "k", "info", "m", "0" * 64)
        self.assertNotEqual(a, b)


class SchemaTest(unittest.TestCase):
    def test_export_matches_schema(self):
        try:
            import jsonschema
        except ImportError:
            self.skipTest("jsonschema not installed")
        schema = json.loads((ec.ROOT / "data" / "schemas" / "event-log.schema.json").read_text(encoding="utf-8"))
        events = json.loads(ec.VECTORS.read_text(encoding="utf-8"))["events"]
        doc = export(events, ok=True, count=len(events))
        doc.update(platform="windows", exportedAt="2026-11-16T05:00:00Z")
        jsonschema.validate(doc, schema)
        doc["events"][0]["severity"] = "urgent"
        with self.assertRaises(jsonschema.ValidationError):
            jsonschema.validate(doc, schema)


if __name__ == "__main__":
    unittest.main()
