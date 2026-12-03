"""Integration tests for the headless Blender face review.

Usage:
    BLENDER=/path/to/blender python tools/blender-review/tests/test_review.py

The tests build a disposable synthetic face and run the same headless command
the face author will use. They never touch a private .blend.
"""
from __future__ import annotations

import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
TOOL = HERE.parent
FIXTURE = TOOL / "make_fixture.py"
REVIEW = TOOL / "review_face.py"


def blender() -> str:
    explicit = os.environ.get("BLENDER")
    if explicit:
        return explicit
    found = shutil.which("blender")
    if found:
        return found
    for candidate in (
        r"C:\Program Files\Blender Foundation\Blender 5.3\blender.exe",
        r"C:\Program Files\Blender Foundation\Blender 4.3\blender.exe",
    ):
        if Path(candidate).is_file():
            return candidate
    raise RuntimeError("Set BLENDER to the Blender executable")


def run_blender(script: Path, *args: str) -> subprocess.CompletedProcess:
    command = [blender(), "--background", "--factory-startup", "--python", str(script), "--", *args]
    return subprocess.run(command, text=True, capture_output=True)


class FaceReviewTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = Path(tempfile.mkdtemp(prefix="happi-face-review-"))
        cls.fixture = cls.tmp / "synthetic-face.blend"
        cls.output = cls.tmp / "review"
        made = run_blender(FIXTURE, "--output", str(cls.fixture))
        if made.returncode != 0:
            raise AssertionError("fixture failed:\n" + made.stdout + "\n" + made.stderr)
        cls.review = run_blender(REVIEW, "--input", str(cls.fixture), "--output", str(cls.output))
        cls.manifest = json.loads((cls.output / "manifest.json").read_text(encoding="utf-8"))

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.tmp, ignore_errors=True)

    def test_complete_fixture_passes(self):
        self.assertEqual(0, self.review.returncode, self.review.stdout + self.review.stderr)
        self.assertTrue(self.manifest["ok"])
        self.assertEqual([], self.manifest["missing_required_channels"])
        validation = self.manifest["validation"]
        self.assertTrue(validation["independent_left_right_blink"])
        self.assertTrue(validation["front_and_turned_gaze"])
        self.assertTrue(validation["flustered_with_blink"])

    def test_blink_matrix_reports_actual_values_and_renders(self):
        states = {state["name"]: state for state in self.manifest["states"]}
        self.assertEqual(0.0, states["blink_open"]["applied"]["blink_left"])
        self.assertEqual(0.5, states["blink_half"]["applied"]["blink_left"])
        self.assertEqual(1.0, states["blink_full"]["applied"]["blink_left"])
        self.assertEqual(1.0, states["blink_left_only"]["applied"]["blink_left"])
        self.assertEqual(0.0, states["blink_left_only"]["applied"]["blink_right"])
        self.assertEqual(0.0, states["blink_right_only"]["applied"]["blink_left"])
        self.assertEqual(1.0, states["blink_right_only"]["applied"]["blink_right"])

        for name in ("blink_open", "blink_half", "blink_full"):
            renders = states[name]["renders"]
            for view in ("front", "three_quarter"):
                path = Path(renders[view])
                self.assertTrue(path.is_file(), f"{name} {view} render missing")
                self.assertGreater(path.stat().st_size, 1000)

    def test_gaze_and_flustered_blink_are_mixed(self):
        states = {state["name"]: state for state in self.manifest["states"]}
        self.assertEqual(0.0, states["gaze_front"]["applied"]["gaze_left"])
        self.assertEqual(1.0, states["gaze_turned_left"]["applied"]["gaze_left"])
        self.assertEqual(1.0, states["flustered_blink"]["applied"]["flustered"])
        self.assertEqual(0.5, states["flustered_blink"]["applied"]["blink_left"])

    def test_missing_control_is_reported(self):
        omitted = self.tmp / "missing-blink-right.blend"
        output = self.tmp / "missing-review"
        made = run_blender(FIXTURE, "--output", str(omitted), "--omit", "blink_right")
        self.assertEqual(0, made.returncode, made.stdout + made.stderr)
        review = run_blender(REVIEW, "--input", str(omitted), "--output", str(output), "--no-render")
        self.assertNotEqual(0, review.returncode)
        manifest = json.loads((output / "manifest.json").read_text(encoding="utf-8"))
        self.assertFalse(manifest["ok"])
        self.assertIn("blink_right", manifest["missing_required_channels"])


if __name__ == "__main__":
    unittest.main(verbosity=2)

