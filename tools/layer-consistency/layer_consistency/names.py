"""See-through layer names.

See-through V3 (``VALID_BODY_PARTS_V3`` in ``common/live2d/scrap_model.py``)
names up to 23 layers. Folders of PNGs use those names as filenames. Older
tags (``hairf``, ``hairb``, ``eyebg``) and a few obvious aliases are accepted.
A trailing split index (``handwear-1``, ``mouth_2``) still counts as that part.
"""

from __future__ import annotations

import re
from pathlib import Path

# Painted first (back) to painted last (front). Used when a PNG folder has no order.txt.
# PSD files keep the order stored in the file instead.
BACK_TO_FRONT = [
    "wings",
    "tail",
    "back hair",
    "footwear",
    "legwear",
    "bottomwear",
    "topwear",
    "skin",
    "neck",
    "handwear",
    "neckwear",
    "ears",
    "earwear",
    "face",
    "facedetail",
    "nose",
    "mouth_close",
    "mouth",
    "mouth_open",
    "eyewhite",
    "eyes",
    "irides",
    "eyelash",
    "eyebrow",
    "eye_close",
    "eyewear",
    "side hair",
    "hair",
    "front hair",
    "ahoge",
    "headwear",
    "objects",
]

# Squashed key (letters and digits only) -> canonical See-through name.
_ALIASES = {
    "wings": "wings",
    "wing": "wings",
    "tail": "tail",
    "backhair": "back hair",
    "hairback": "back hair",
    "hairb": "back hair",
    "footwear": "footwear",
    "shoes": "footwear",
    "legwear": "legwear",
    "bottomwear": "bottomwear",
    "topwear": "topwear",
    "skin": "skin",
    "neck": "neck",
    "handwear": "handwear",
    "hands": "handwear",
    "neckwear": "neckwear",
    "ears": "ears",
    "ear": "ears",
    "earwear": "earwear",
    "face": "face",
    "facebase": "face",
    "facedetail": "facedetail",
    "nose": "nose",
    "mouthclose": "mouth_close",
    "closedmouth": "mouth_close",
    "mouth": "mouth",
    "mouthopen": "mouth_open",
    "openmouth": "mouth_open",
    "eyewhite": "eyewhite",
    "eyebg": "eyewhite",
    "sclera": "eyewhite",
    "eyes": "eyes",
    "eye": "eyes",
    "irides": "irides",
    "iris": "irides",
    "irises": "irides",
    "pupil": "irides",
    "pupils": "irides",
    "eyelash": "eyelash",
    "eyelashes": "eyelash",
    "eyebrow": "eyebrow",
    "eyebrows": "eyebrow",
    "eyeclose": "eye_close",
    "eyesclosed": "eye_close",
    "closedeyes": "eye_close",
    "eyewear": "eyewear",
    "sidehair": "side hair",
    "hairside": "side hair",
    "hair": "hair",
    "fronthair": "front hair",
    "hairfront": "front hair",
    "hairf": "front hair",
    "bangs": "front hair",
    "fringe": "front hair",
    "ahoge": "ahoge",
    "headwear": "headwear",
    "objects": "objects",
    "object": "objects",
}

KNOWN = set(_ALIASES.values())

# Which layers feed each colour part. Eye whites are not part of "eyes":
# they would pull the average toward white and hide an iris colour change.
PART_LAYERS = {
    "hair": {"front hair", "back hair", "side hair", "hair", "ahoge"},
    "eyes": {"irides", "eyes"},
    "skin": {"face", "neck", "ears", "skin"},
    "outfit": {"topwear", "bottomwear", "neckwear", "legwear", "footwear"},
}

_SPLIT = re.compile(r"^(.*?)[\s_\-.]?(\d+)$")
_LEADING_INDEX = re.compile(r"^\d+[\s_\-.]+")
_COPY = re.compile(r"\s*copy(?:\s*\d+)?$", re.IGNORECASE)


def squash(text: str) -> str:
    return re.sub(r"[\s_\-·.]+", "", text.lower())


def canonical_name(filename: str) -> str:
    """Map a file or PSD layer name onto a See-through part name."""
    stem = Path(filename).stem
    stem = _LEADING_INDEX.sub("", stem.strip())
    stem = _COPY.sub("", stem).strip()
    key = squash(stem)
    if key in _ALIASES:
        return _ALIASES[key]
    split = _SPLIT.match(stem)
    if split:
        base = squash(split.group(1))
        if base in _ALIASES:
            return _ALIASES[base]
    return stem.strip().lower()


def is_known(name: str) -> bool:
    return canonical_name(name) in KNOWN


def back_to_front_rank(name: str) -> int:
    canonical = canonical_name(name)
    try:
        return BACK_TO_FRONT.index(canonical)
    except ValueError:
        return len(BACK_TO_FRONT)
