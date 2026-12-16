"""Thresholds. Every default is provisional until Jussi sets it after a real run."""

from __future__ import annotations

import json
from dataclasses import dataclass, field
from pathlib import Path

# A front-view person from See-through V3. Wear, ears, nose, tail and wings
# are optional: a portrait or a dressed figure may omit them. Edit this list
# after the first real batch; it is not a final art rule.
DEFAULT_REQUIRED_ANY_OF = [
    ["face"],
    ["front hair", "back hair", "side hair", "hair", "ahoge"],
    ["irides", "eyes", "eyewhite", "eyelash"],
    ["mouth", "mouth_open", "mouth_close"],
]


class ConfigError(ValueError):
    pass


@dataclass
class Config:
    """All numeric limits are provisional. See thresholds.json."""

    status: str = "provisional"
    part_delta_e_max: float = 8.0
    palette_delta_e_max: float = 10.0
    proportion_relative_delta_max: float = 0.10
    identity_cosine_min: float = 0.94
    min_opaque_pixels: int = 16
    halo_boundary_fraction_max: float = 0.20
    min_halo_pixels: int = 12
    min_hole_pixels: int = 24
    hole_area_fraction_max: float = 0.01
    seam_boundary_delta_e_max: float = 12.0
    smear_gradient_ratio_max: float = 2.5
    min_overlap_pixels: int = 20
    required_any_of: list[list[str]] = field(default_factory=lambda: [list(group) for group in DEFAULT_REQUIRED_ANY_OF])

    def to_dict(self) -> dict:
        return {
            "_comment": (
                "PROVISIONAL. These are not the real Happi thresholds. "
                "Jussi sets them after the first run on real layer sets."
            ),
            "status": self.status,
            "colour": {
                "part_delta_e_max": self.part_delta_e_max,
                "palette_delta_e_max": self.palette_delta_e_max,
            },
            "proportions": {"relative_delta_max": self.proportion_relative_delta_max},
            "identity": {"cosine_min": self.identity_cosine_min},
            "structure": {
                "min_opaque_pixels": self.min_opaque_pixels,
                "halo_boundary_fraction_max": self.halo_boundary_fraction_max,
                "min_halo_pixels": self.min_halo_pixels,
                "min_hole_pixels": self.min_hole_pixels,
                "hole_area_fraction_max": self.hole_area_fraction_max,
                "required_any_of": self.required_any_of,
            },
            "seams": {
                "boundary_delta_e_max": self.seam_boundary_delta_e_max,
                "smear_gradient_ratio_max": self.smear_gradient_ratio_max,
                "min_overlap_pixels": self.min_overlap_pixels,
            },
        }


_SECTIONS = {
    "colour": {"part_delta_e_max", "palette_delta_e_max"},
    "proportions": {"relative_delta_max"},
    "identity": {"cosine_min"},
    "structure": {
        "min_opaque_pixels",
        "halo_boundary_fraction_max",
        "min_halo_pixels",
        "min_hole_pixels",
        "hole_area_fraction_max",
        "required_any_of",
    },
    "seams": {"boundary_delta_e_max", "smear_gradient_ratio_max", "min_overlap_pixels"},
}

_RENAME = {
    ("proportions", "relative_delta_max"): "proportion_relative_delta_max",
    ("identity", "cosine_min"): "identity_cosine_min",
    ("seams", "boundary_delta_e_max"): "seam_boundary_delta_e_max",
    ("seams", "smear_gradient_ratio_max"): "smear_gradient_ratio_max",
    ("seams", "min_overlap_pixels"): "min_overlap_pixels",
}


def default_config_path() -> Path:
    return Path(__file__).resolve().parent.parent / "thresholds.json"


def load_config(path: Path | None = None) -> Config:
    config = Config()
    if path is None:
        path = default_config_path()
    if not path.is_file():
        if path == default_config_path():
            return config
        raise ConfigError(f"config not found: {path}")
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
    except json.JSONDecodeError as exc:
        raise ConfigError(f"{path} is not valid JSON: {exc}") from exc
    if not isinstance(data, dict):
        raise ConfigError(f"{path} must be a JSON object")
    _apply(config, data, path)
    _validate(config)
    return config


def _apply(config: Config, data: dict, path: Path) -> None:
    allowed_top = set(_SECTIONS) | {"status", "_comment"}
    unknown = set(data) - allowed_top
    if unknown:
        raise ConfigError(f"{path} has unknown keys: {', '.join(sorted(unknown))}")
    if "status" in data and data["status"] not in {"provisional", "tuned"}:
        raise ConfigError("status must be 'provisional' or 'tuned'")
    if "status" in data:
        config.status = data["status"]
    for section, keys in _SECTIONS.items():
        block = data.get(section)
        if block is None:
            continue
        if not isinstance(block, dict):
            raise ConfigError(f"{section} must be an object")
        extra = set(block) - keys
        if extra:
            raise ConfigError(f"{section} has unknown keys: {', '.join(sorted(extra))}")
        for key, value in block.items():
            attr = _RENAME.get((section, key), key)
            if key == "required_any_of":
                config.required_any_of = _parse_groups(value)
            else:
                setattr(config, attr, value)


def _parse_groups(value: object) -> list[list[str]]:
    if not isinstance(value, list) or not value:
        raise ConfigError("required_any_of must be a non-empty list of lists of layer names")
    groups: list[list[str]] = []
    for group in value:
        if not isinstance(group, list) or not group or not all(isinstance(name, str) and name.strip() for name in group):
            raise ConfigError("each required_any_of group must be a list of layer names")
        groups.append([name.strip() for name in group])
    return groups


def _validate(config: Config) -> None:
    positive = {
        "part_delta_e_max": config.part_delta_e_max,
        "palette_delta_e_max": config.palette_delta_e_max,
        "proportion_relative_delta_max": config.proportion_relative_delta_max,
        "seam_boundary_delta_e_max": config.seam_boundary_delta_e_max,
        "smear_gradient_ratio_max": config.smear_gradient_ratio_max,
    }
    for name, value in positive.items():
        if not isinstance(value, (int, float)) or isinstance(value, bool) or value <= 0:
            raise ConfigError(f"{name} must be a number greater than 0")
    if not isinstance(config.identity_cosine_min, (int, float)) or not 0 <= float(config.identity_cosine_min) <= 1:
        raise ConfigError("identity.cosine_min must be between 0 and 1")
    for name in ("halo_boundary_fraction_max", "hole_area_fraction_max"):
        value = getattr(config, name)
        if not isinstance(value, (int, float)) or isinstance(value, bool) or not 0 <= float(value) <= 1:
            raise ConfigError(f"{name} must be between 0 and 1")
    for name in ("min_opaque_pixels", "min_halo_pixels", "min_hole_pixels", "min_overlap_pixels"):
        value = getattr(config, name)
        if not isinstance(value, int) or isinstance(value, bool) or value < 0:
            raise ConfigError(f"{name} must be an integer >= 0")
