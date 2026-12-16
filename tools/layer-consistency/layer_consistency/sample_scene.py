"""A block figure used as sample data and by the tests.

It is not Happi art. The shapes are flat rectangles and discs so the checks
have a known silhouette: hair above a face, a narrow neck, wide shoulders
and narrower hips. `drifted` changes hair and outfit colour, stretches the
hair upward, drops the mouth, paints a pale fringe and a hole, and recolours
the hidden waist.
"""

from __future__ import annotations

import numpy as np

from layer_consistency.images import source_over

WIDTH = 96
HEIGHT = 168

SKIN = (242, 206, 176, 255)
EYE = (32, 64, 140, 255)
WHITE = (250, 250, 252, 255)
MOUTH = (168, 72, 86, 255)
GOOD_HAIR = (92, 58, 42, 255)
GOOD_OUTFIT = (48, 86, 168, 255)
DRIFT_HAIR = (220, 40, 48, 255)
DRIFT_OUTFIT = (40, 150, 70, 255)
SEAM = (240, 220, 40, 255)


def _blank() -> np.ndarray:
    return np.zeros((HEIGHT, WIDTH, 4), np.uint8)


def _rect(image: np.ndarray, x0: int, y0: int, x1: int, y1: int, colour: tuple[int, int, int, int]) -> None:
    image[y0:y1, x0:x1] = colour


def _disc(image: np.ndarray, cx: int, cy: int, radius: int, colour: tuple[int, int, int, int]) -> None:
    y = np.arange(HEIGHT)[:, None]
    x = np.arange(WIDTH)[None, :]
    image[(x - cx) ** 2 + (y - cy) ** 2 <= radius * radius] = colour


def build_layers(kind: str = "good") -> list[tuple[str, np.ndarray]]:
    if kind not in {"good", "drifted"}:
        raise ValueError(kind)
    hair = GOOD_HAIR if kind == "good" else DRIFT_HAIR
    outfit = GOOD_OUTFIT if kind == "good" else DRIFT_OUTFIT
    hair_top = 12 if kind == "good" else 0

    back = _blank()
    _rect(back, 26, hair_top, 70, 58, hair)

    bottom = _blank()
    _rect(bottom, 26, 112, 70, 164, outfit)
    if kind == "drifted":
        # The top of the skirt sits under the shirt. A wrong inpaint shows here.
        _rect(bottom, 26, 112, 70, 116, SEAM)

    top = _blank()
    _rect(top, 16, 82, 80, 116, outfit)
    if kind == "drifted":
        top[94:106, 40:52] = 0

    neck = _blank()
    _rect(neck, 42, 64, 54, 86, SKIN)

    face = _blank()
    if kind == "drifted":
        _rect(face, 28, 34, 68, 66, (255, 255, 255, 160))
    _rect(face, 30, 36, 66, 64, SKIN)

    eyewhite = _blank()
    _disc(eyewhite, 40, 48, 5, WHITE)
    _disc(eyewhite, 56, 48, 5, WHITE)
    irides = _blank()
    _disc(irides, 40, 48, 3, EYE)
    _disc(irides, 56, 48, 3, EYE)

    front = _blank()
    _rect(front, 32, 22, 64, 32, hair)

    layers = [
        ("back hair", back),
        ("bottomwear", bottom),
        ("topwear", top),
        ("neck", neck),
        ("face", face),
        ("eyewhite", eyewhite),
        ("irides", irides),
    ]
    if kind == "good":
        mouth = _blank()
        _disc(mouth, 48, 56, 3, MOUTH)
        layers.append(("mouth", mouth))
    layers.append(("front hair", front))
    return layers


def composite_layers(layers: list[tuple[str, np.ndarray]]) -> np.ndarray:
    return source_over([image for _, image in layers])


def reference_image() -> np.ndarray:
    return composite_layers(build_layers("good"))
