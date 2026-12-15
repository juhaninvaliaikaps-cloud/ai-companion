"""Edit-free tests for the layer consistency check. Synthetic pictures only."""

from __future__ import annotations

import json
import subprocess
import sys
from pathlib import Path

import numpy as np
import pytest

from layer_consistency.color_space import delta_e76, palette_delta_e, srgb_to_lab
from layer_consistency.colours import palette_of
from layer_consistency.config import Config, ConfigError, load_config
from layer_consistency.evaluate import evaluate
from layer_consistency.identity import cosine, embed
from layer_consistency.images import source_over
from layer_consistency.io_layers import Layer, LayerSet, load_layer_set, write_png_folder, write_psd
from layer_consistency.names import canonical_name
from layer_consistency.proportions import measure
from layer_consistency.report import write_report
from layer_consistency.sample_scene import HEIGHT, WIDTH, build_layers, composite_layers, reference_image
from layer_consistency.seams import check_seams
from layer_consistency.structure import check_structure, halo_fraction, largest_hole

TOOL = Path(__file__).resolve().parents[1]
CHECK = TOOL / "check.py"


def _solid(w, h, colour) -> np.ndarray:
    image = np.zeros((h, w, 4), np.uint8)
    image[:, :] = colour
    return image


def _layer_set(pairs: list[tuple[str, np.ndarray]], name: str = "set") -> LayerSet:
    image = pairs[0][1]
    return LayerSet(
        name=name,
        source=name,
        kind="png-folder",
        width=image.shape[1],
        height=image.shape[0],
        layers=[
            Layer(raw_name=raw, canonical=canonical_name(raw), rgba=rgba, source_name=raw)
            for raw, rgba in pairs
        ],
    )


def test_lab_anchors():
    white = srgb_to_lab(np.array([255, 255, 255]))
    black = srgb_to_lab(np.array([0, 0, 0]))
    red = srgb_to_lab(np.array([255, 0, 0]))
    assert white == pytest.approx([100, 0, 0], abs=0.05)
    assert black == pytest.approx([0, 0, 0], abs=0.05)
    assert red == pytest.approx([53.24, 80.09, 67.20], abs=0.15)
    assert delta_e76(white, white) == pytest.approx(0, abs=1e-6)
    assert delta_e76(black, white) == pytest.approx(100, abs=0.05)


def test_see_through_names():
    assert canonical_name("Front_Hair.png") == "front hair"
    assert canonical_name("hairf") == "front hair"
    assert canonical_name("hairb") == "back hair"
    assert canonical_name("eyebg") == "eyewhite"
    assert canonical_name("handwear-1") == "handwear"
    assert canonical_name("01_face.png") == "face"
    assert canonical_name("mouth_close") == "mouth_close"
    assert canonical_name("mouth_2") == "mouth"
    assert canonical_name("irides") == "irides"


def test_shipped_thresholds_are_provisional_and_match_the_code_defaults():
    config = load_config()
    defaults = Config()
    assert config.status == "provisional"
    assert config.part_delta_e_max == defaults.part_delta_e_max == 8.0
    assert config.palette_delta_e_max == 10.0
    assert config.proportion_relative_delta_max == 0.10
    assert config.identity_cosine_min == 0.94
    assert config.required_any_of[0] == ["face"]
    text = (TOOL / "thresholds.json").read_text(encoding="utf-8")
    assert "PROVISIONAL" in text


def test_config_rejects_unknown_keys(tmp_path: Path):
    path = tmp_path / "bad.json"
    path.write_text(json.dumps({"colour": {"part_delta_e_max": 8, "nope": 1}}), encoding="utf-8")
    with pytest.raises(ConfigError):
        load_config(path)


def test_halo_and_hole_detectors():
    clean = np.zeros((40, 40, 4), np.uint8)
    clean[10:30, 10:30] = (180, 20, 20, 255)
    fraction, count, _ = halo_fraction(clean)
    assert count == 0
    assert fraction == 0
    assert largest_hole(clean, 24)[0] == 0

    halo = clean.copy()
    halo[8:32, 8:10] = (255, 255, 255, 160)
    halo[8:32, 30:32] = (255, 255, 255, 160)
    halo[8:10, 10:30] = (255, 255, 255, 160)
    halo[30:32, 10:30] = (255, 255, 255, 160)
    fraction, count, _ = halo_fraction(halo)
    assert count >= 12
    assert fraction > 0.20

    hole = clean.copy()
    hole[16:28, 16:28] = 0
    pixels, share = largest_hole(hole, 24)
    assert pixels == 144
    assert share > 0.01
    speck = clean.copy()
    speck[18:20, 18:20] = 0
    assert largest_hole(speck, 24)[0] == 0


def test_smooth_overlap_passes_and_a_hidden_colour_jump_fails():
    blue = (40, 70, 160, 255)
    lower = _solid(40, 40, blue)
    upper = np.zeros((40, 40, 4), np.uint8)
    upper[0:16, :] = (200, 40, 40, 255)
    smooth = check_seams(_layer_set([("bottomwear", lower), ("topwear", upper)]), Config())
    assert not any(row["status"] == "fail" for row in smooth["rows"])

    jumped = lower.copy()
    jumped[0:16, :] = (240, 220, 40, 255)
    seam = check_seams(_layer_set([("bottomwear", jumped), ("topwear", upper)]), Config())
    assert any(row["label"].startswith("seam:") and row["status"] == "fail" for row in seam["rows"])


def test_smear_flags_noise_hidden_under_another_layer():
    lower = _solid(40, 40, (90, 40, 40, 255))
    noise = np.random.default_rng(0).integers(0, 255, size=(16, 40, 3), dtype=np.uint8)
    lower[0:16, :, :3] = noise
    upper = np.zeros((40, 40, 4), np.uint8)
    upper[0:16, :] = (20, 20, 20, 255)
    rows = check_seams(_layer_set([("topwear", lower), ("face", upper)]), Config())["rows"]
    assert any(row["label"].startswith("smear:") and row["status"] == "fail" for row in rows)


def test_empty_layer_fails_structure():
    face = np.zeros((32, 32, 4), np.uint8)
    hair = _solid(32, 32, (90, 40, 30, 255))
    eyes = _solid(32, 32, (20, 40, 120, 255))
    mouth = _solid(32, 32, (160, 40, 50, 255))
    rows = check_structure(
        _layer_set([("back hair", hair), ("face", face), ("irides", eyes), ("mouth", mouth)]),
        Config(),
    )["rows"]
    assert any(row["label"] == "empty: face" and row["status"] == "fail" for row in rows)


def test_good_set_passes_and_drifted_set_fails_every_check():
    reference = reference_image()
    good = _layer_set(build_layers("good"), "good")
    drifted = _layer_set(build_layers("drifted"), "drifted")
    result = evaluate(reference, [good, drifted], Config())
    by_name = {item["name"]: item for item in result["sets"]}
    assert by_name["good"]["passed"]
    assert all(by_name["good"]["checks"][name]["status"] == "pass" for name in (
        "colours", "proportions", "identity", "structure", "seams"
    ))
    assert not by_name["drifted"]["passed"]
    for name in ("colours", "proportions", "identity", "structure", "seams"):
        assert by_name["drifted"]["checks"][name]["status"] == "fail"
    # Skin and eyes were not the thing that changed.
    drifted_colours = {row["label"]: row["status"] for row in by_name["drifted"]["checks"]["colours"]["rows"]}
    assert drifted_colours["skin vs reference"] == "pass"
    assert drifted_colours["eyes vs reference"] == "pass"
    assert cosine(embed(reference), embed(source_over(good.composites()))) == pytest.approx(1, abs=1e-6)


def test_a_loose_threshold_accepts_a_recolour(tmp_path: Path):
    reference = reference_image()
    layers = build_layers("good")
    recoloured = []
    for name, image in layers:
        if "hair" in name:
            image = image.copy()
            painted = image[:, :, 3] > 0
            image[painted, 0] = 220
            image[painted, 1] = 40
            image[painted, 2] = 48
        recoloured.append((name, image))
    strict = evaluate(reference, [_layer_set(recoloured, "dyed")], Config())
    assert strict["sets"][0]["checks"]["colours"]["status"] == "fail"
    loose = Config(part_delta_e_max=80, palette_delta_e_max=80, identity_cosine_min=0.0)
    relaxed = evaluate(reference, [_layer_set(recoloured, "dyed")], loose)
    assert relaxed["sets"][0]["checks"]["colours"]["status"] == "pass"
    assert relaxed["sets"][0]["checks"]["identity"]["status"] == "pass"


def test_png_folder_and_psd_roundtrip(tmp_path: Path):
    layers = build_layers("good")
    expected = composite_layers(layers)
    folder = tmp_path / "pngs"
    write_png_folder(folder, layers, order=[name for name, _ in layers])
    loaded = load_layer_set("good", folder)
    assert np.array_equal(source_over(loaded.composites()), expected)
    assert all("unrecognised" not in warning for warning in loaded.warnings)

    psd = tmp_path / "good.psd"
    write_psd(psd, (WIDTH, HEIGHT), layers)
    from_psd = load_layer_set("good", psd)
    assert np.array_equal(source_over(from_psd.composites()), expected)

    document_layers = list(from_psd.layers)
    assert [layer.canonical for layer in document_layers if layer.canonical == "face"]


def test_order_file_puts_the_named_layer_on_top(tmp_path: Path):
    red = _solid(8, 8, (200, 0, 0, 255))
    blue = _solid(8, 8, (0, 0, 200, 255))
    folder = tmp_path / "stack"
    write_png_folder(folder, [("face", red), ("mouth", blue)], order=["mouth", "face"])
    loaded = load_layer_set("stack", folder)
    assert [layer.raw_name for layer in loaded.layers] == ["mouth", "face"]
    assert source_over(loaded.composites())[0, 0, 0] > 150


def test_hidden_psd_layer_is_reported_and_not_composited(tmp_path: Path):
    from psd_tools import PSDImage

    layers = build_layers("good")
    path = tmp_path / "hidden.psd"
    write_psd(path, (WIDTH, HEIGHT), layers)
    document = PSDImage.open(path)
    for layer in document.descendants():
        if layer.name == "mouth":
            layer.visible = False
    document.save(path)
    loaded = load_layer_set("hidden", path)
    assert "mouth" in loaded.hidden_names
    assert all(layer.raw_name != "mouth" for layer in loaded.layers)


def _flatten_on(transparent: np.ndarray, paper: tuple[int, int, int]) -> np.ndarray:
    """Composite a transparent figure onto an opaque sheet, as a JPEG would."""
    alpha = transparent[:, :, 3:4].astype(np.float32) / 255.0
    rgb = transparent[:, :, :3].astype(np.float32) * alpha + np.array(paper, np.float32) * (1.0 - alpha)
    flat = np.zeros_like(transparent)
    flat[:, :, :3] = np.clip(rgb + 0.5, 0, 255).astype(np.uint8)
    flat[:, :, 3] = 255
    return flat


def test_flat_white_backdrop_measures_like_the_transparent_figure():
    transparent = reference_image()
    flat = _flatten_on(transparent, (255, 255, 255))
    left = measure(transparent)
    right = measure(flat)
    for name in ("head_to_body", "eye_spacing", "eye_size", "shoulder_width", "hip_width"):
        assert left.metrics[name] == pytest.approx(right.metrics[name], rel=0.02, abs=0.01)


def test_plain_backdrop_does_not_fail_palette_or_identity():
    """Bugbot: a flat sheet of the same figure must match a transparent composite.

    The backdrop used to stay in the palette and in the embedding, so the
    white bin and the uncropped margin failed both checks.
    """
    transparent = reference_image()
    for paper in ((255, 255, 255), (236, 228, 214)):
        flat = _flatten_on(transparent, paper)
        assert palette_delta_e(palette_of(transparent), palette_of(flat)) < 1.0
        assert cosine(embed(transparent), embed(flat)) > 0.99
        result = evaluate(flat, [_layer_set(build_layers("good"), "good")], Config())
        assert result["sets"][0]["checks"]["colours"]["status"] == "pass"
        assert result["sets"][0]["checks"]["identity"]["status"] == "pass"
        assert result["sets"][0]["passed"]
        drifted = evaluate(flat, [_layer_set(build_layers("drifted"), "drifted")], Config())
        assert drifted["sets"][0]["checks"]["colours"]["status"] == "fail"
        assert drifted["sets"][0]["checks"]["identity"]["status"] == "fail"


def test_interior_pale_paint_is_not_treated_as_the_sheet():
    """A white patch inside the figure is paint, even on white paper."""
    transparent = np.zeros((80, 80, 4), np.uint8)
    transparent[20:60, 20:60] = (20, 20, 40, 255)
    transparent[30:50, 30:50] = (250, 250, 250, 255)
    flat = _flatten_on(transparent, (255, 255, 255))
    assert palette_delta_e(palette_of(transparent), palette_of(flat)) < 1.0
    assert cosine(embed(transparent), embed(flat)) > 0.99
    without_white = transparent.copy()
    without_white[30:50, 30:50] = 0
    assert palette_delta_e(palette_of(flat), palette_of(without_white)) > 10.0


def test_small_figure_on_a_large_sheet_matches_the_transparent_one():
    """A figure under 2% of a flat sheet must not keep the paper in the comparison."""
    transparent = np.zeros((200, 200, 4), np.uint8)
    transparent[10:20, 10:20] = (40, 90, 160, 255)
    flat = _flatten_on(transparent, (255, 255, 255))
    assert palette_delta_e(palette_of(transparent), palette_of(flat)) < 1.0
    assert cosine(embed(transparent), embed(flat)) > 0.99


def test_sheet_is_dropped_when_the_figure_covers_one_corner():
    transparent = np.zeros((120, 120, 4), np.uint8)
    transparent[0:30, 0:30] = (180, 40, 40, 255)
    flat = _flatten_on(transparent, (255, 255, 255))
    assert palette_delta_e(palette_of(transparent), palette_of(flat)) < 1.0
    assert cosine(embed(transparent), embed(flat)) > 0.99


def test_report_embeds_thumbs_and_the_pass_fail_table(tmp_path: Path):
    reference = reference_image()
    result = evaluate(reference, [_layer_set(build_layers("good"), "good"), _layer_set(build_layers("drifted"), "drifted")], Config())
    html_path, json_path = write_report(result, tmp_path, "reference.png")
    html = html_path.read_text(encoding="utf-8")
    assert "PASS" in html and "FAIL" in html
    assert html.count("data:image/png;base64,") == 3
    assert "provisional" in html.lower()
    assert "artistic quality" in html
    data = json.loads(json_path.read_text(encoding="utf-8"))
    assert data["thresholds_status"] == "provisional"
    assert data["sets"][0]["passed"] is True
    assert data["sets"][1]["passed"] is False


def test_cli_exit_codes(tmp_path: Path):
    reference = tmp_path / "reference.png"
    from layer_consistency.images import save_rgba

    save_rgba(reference, reference_image())
    good = tmp_path / "good"
    write_png_folder(good, build_layers("good"), order=[name for name, _ in build_layers("good")])
    drifted = tmp_path / "drifted"
    write_png_folder(drifted, build_layers("drifted"), order=[name for name, _ in build_layers("drifted")])
    out = tmp_path / "out"

    passed = subprocess.run(
        [sys.executable, str(CHECK), "--reference", str(reference), "--set", f"good={good}", "--out", str(out)],
        check=False, capture_output=True, text=True,
    )
    assert passed.returncode == 0, passed.stderr
    assert "PASS" in passed.stdout

    failed = subprocess.run(
        [sys.executable, str(CHECK), "--reference", str(reference), "--set", f"drifted={drifted}", "--out", str(out)],
        check=False, capture_output=True, text=True,
    )
    assert failed.returncode == 1
    assert "FAIL" in failed.stdout

    missing = subprocess.run(
        [sys.executable, str(CHECK), "--reference", str(tmp_path / "nope.png"), "--set", "x=y", "--out", str(out)],
        check=False, capture_output=True, text=True,
    )
    assert missing.returncode == 2


def test_checked_in_sample_report():
    data = json.loads((TOOL / "sample-report" / "report.json").read_text(encoding="utf-8"))
    html = (TOOL / "sample-report" / "report.html").read_text(encoding="utf-8")
    by_name = {item["name"]: item for item in data["sets"]}
    assert by_name["good"]["passed"] is True
    assert by_name["good"]["kind"] == "psd"
    assert by_name["drifted"]["passed"] is False
    assert by_name["drifted"]["kind"] == "png-folder"
    assert "PASS" in html and "FAIL" in html
