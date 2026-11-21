import json
import unittest
from pathlib import Path

import design_tokens as dt


class ContrastTest(unittest.TestCase):
    def test_black_on_white_is_21(self):
        self.assertAlmostEqual(dt.contrast("#000000", "#FFFFFF"), 21.0, places=2)

    def test_same_color_is_1(self):
        self.assertAlmostEqual(dt.contrast("#0F766E", "#0F766E"), 1.0, places=6)

    def test_order_does_not_matter(self):
        self.assertAlmostEqual(dt.contrast("#0F766E", "#FFFFFF"), dt.contrast("#FFFFFF", "#0F766E"))

    def test_low_contrast_pair_is_reported(self):
        tokens = {
            "color": {"a": {"light": "#777777", "dark": "#000000"}, "b": {"light": "#888888", "dark": "#FFFFFF"}},
            "contrast": {"pairs": [["a", "b", 4.5]]},
        }
        failures = dt.contrast_failures(tokens)
        self.assertEqual(len(failures), 1)
        self.assertTrue(failures[0].startswith("light: a on b"))

    def test_shipped_tokens_pass_wcag_aa(self):
        tokens = json.loads(dt.SOURCE.read_text(encoding="utf-8"))
        self.assertEqual(dt.contrast_failures(tokens), [])


class GenerationTest(unittest.TestCase):
    def test_every_color_reaches_both_platforms(self):
        tokens = json.loads(dt.SOURCE.read_text(encoding="utf-8"))
        out = dt.outputs(tokens)
        kotlin = out[dt.KOTLIN_OUT]
        for name in tokens["color"]:
            self.assertIn(f"val {name} = Color(", kotlin)
            for mode in ("light", "dark"):
                self.assertIn(f'x:Key="{name[0].upper() + name[1:]}Brush"', out[dt.XAML_OUT[mode]])


class MotionTest(unittest.TestCase):
    def setUp(self):
        self.tokens = json.loads(dt.SOURCE.read_text(encoding="utf-8"))

    def test_easing_becomes_the_same_curve_on_both_platforms(self):
        self.assertIn("val gaugeEasing = androidx.compose.animation.core.CubicBezierEasing(0.2f, 0.0f, 0.0f, 1.0f)", dt.kotlin(self.tokens))
        self.assertIn('<KeySpline x:Key="MotionGaugeEasing" ControlPoint1="0.2,0.0" ControlPoint2="0.0,1.0" />', dt.xaml(self.tokens, "dark"))

    def test_comments_are_not_tokens(self):
        self.assertNotIn("$comment", dt.kotlin(self.tokens))
        self.assertNotIn("$comment", dt.xaml(self.tokens, "light"))

    def test_gauge_preview_is_current(self):
        import gauge_preview
        self.assertEqual(0, gauge_preview.main(["--check"]))


if __name__ == "__main__":
    unittest.main()


class HighContrastTest(unittest.TestCase):
    """Day 23: with a Windows contrast theme, every colour key exists and comes from the system."""

    def test_every_color_has_a_system_color(self):
        tokens = json.loads(dt.SOURCE.read_text(encoding="utf-8"))
        self.assertEqual(dt.high_contrast_failures(tokens), [])

    def test_missing_mapping_is_reported(self):
        tokens = {"color": {"primary": {"light": "#000000", "dark": "#FFFFFF"}}, "highContrast": {}}
        self.assertEqual(dt.high_contrast_failures(tokens), ["highContrast: no system colour for 'primary'"])

    def test_unknown_system_color_is_reported(self):
        tokens = {"color": {"primary": {"light": "#000000", "dark": "#FFFFFF"}}, "highContrast": {"primary": "Purple"}}
        self.assertEqual(len(dt.high_contrast_failures(tokens)), 1)

    def test_same_keys_as_light_and_no_fixed_colors(self):
        import re
        tokens = json.loads(dt.SOURCE.read_text(encoding="utf-8"))
        out = dt.outputs(tokens)
        keys = lambda text: set(re.findall(r'x:Key="([^"]+)"', text))
        hc = out[dt.HIGH_CONTRAST_OUT]
        self.assertEqual(keys(hc), keys(out[dt.XAML_OUT["light"]]))
        self.assertNotRegex(hc, r"#[0-9A-Fa-f]{6}")
        self.assertIn('<x:Static x:Key="BandCriticalBrush" Member="SystemColors.HighlightBrush" />', hc)
