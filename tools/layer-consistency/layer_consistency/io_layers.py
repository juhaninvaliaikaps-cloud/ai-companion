"""Load a See-through layer set from a layered PSD or a folder of PNGs."""

from __future__ import annotations

from dataclasses import dataclass, field
from pathlib import Path

import numpy as np
from PIL import Image

from layer_consistency.images import apply_opacity, load_rgba, place
from layer_consistency.names import back_to_front_rank, canonical_name, is_known


class InputError(ValueError):
    pass


@dataclass
class Layer:
    raw_name: str
    canonical: str
    rgba: np.ndarray
    source_name: str


@dataclass
class LayerSet:
    name: str
    source: str
    kind: str
    width: int
    height: int
    layers: list[Layer] = field(default_factory=list)
    hidden_names: list[str] = field(default_factory=list)
    warnings: list[str] = field(default_factory=list)

    def composites(self) -> list[np.ndarray]:
        return [layer.rgba for layer in self.layers]


def load_flat(path: Path) -> np.ndarray:
    if not path.is_file():
        raise InputError(f"reference image not found: {path}")
    try:
        return load_rgba(path)
    except Exception as exc:
        raise InputError(f"could not read reference image {path}: {exc}") from exc


def load_layer_set(name: str, path: Path) -> LayerSet:
    if path.is_dir():
        return _load_png_folder(name, path)
    if path.is_file() and path.suffix.lower() in {".psd", ".psb"}:
        return _load_psd(name, path)
    raise InputError(f"{path} is not a layered PSD or a folder of PNG layers")


def _load_png_folder(name: str, folder: Path) -> LayerSet:
    files = sorted(path for path in folder.iterdir() if path.suffix.lower() == ".png" and path.is_file())
    if not files:
        raise InputError(f"no PNG layers in {folder}")
    images = []
    for path in files:
        try:
            images.append((path, load_rgba(path)))
        except Exception as exc:
            raise InputError(f"could not read {path}: {exc}") from exc
    widths = {image.shape[1] for _, image in images}
    heights = {image.shape[0] for _, image in images}
    width = max(image.shape[1] for _, image in images)
    height = max(image.shape[0] for _, image in images)
    warnings: list[str] = []
    if len(widths) > 1 or len(heights) > 1:
        warnings.append(
            "PNG layers are not all the same size. Each one is placed at the top-left "
            "of a canvas that fits the largest file. See-through folders are full-canvas PNGs."
        )
    layers = []
    for path, image in images:
        raw = path.stem
        placed = image if image.shape[1] == width and image.shape[0] == height else place(image, 0, 0, width, height)
        layers.append(Layer(raw_name=raw, canonical=canonical_name(raw), rgba=placed, source_name=path.name))
        if not is_known(raw):
            warnings.append(f"unrecognised layer name '{raw}' (kept, not failed)")
    order_path = folder / "order.txt"
    if order_path.is_file():
        layers, order_warnings = _apply_order_file(layers, order_path)
        warnings.extend(order_warnings)
    else:
        layers = sorted(layers, key=lambda layer: (back_to_front_rank(layer.canonical), layer.source_name.lower()))
        warnings.append("no order.txt; stacked with the See-through back-to-front order")
    return LayerSet(name=name, source=str(folder), kind="png-folder", width=width, height=height, layers=layers, warnings=warnings)


def _apply_order_file(layers: list[Layer], order_path: Path) -> tuple[list[Layer], list[str]]:
    warnings: list[str] = []
    lines = []
    for line in order_path.read_text(encoding="utf-8").splitlines():
        text = line.strip()
        if text and not text.startswith("#"):
            lines.append(Path(text).stem)
    rank = {canonical_name(text): index for index, text in enumerate(lines)}
    rank.update({text: index for index, text in enumerate(lines)})

    def sort_key(layer: Layer) -> tuple[int, str]:
        if layer.raw_name in rank:
            return (rank[layer.raw_name], layer.source_name.lower())
        if layer.canonical in rank:
            return (rank[layer.canonical], layer.source_name.lower())
        return (len(lines) + back_to_front_rank(layer.canonical), layer.source_name.lower())

    missing = [layer.raw_name for layer in layers if layer.raw_name not in rank and layer.canonical not in rank]
    if missing:
        warnings.append("order.txt does not list: " + ", ".join(missing))
    return sorted(layers, key=sort_key), warnings


def _load_psd(name: str, path: Path) -> LayerSet:
    try:
        from psd_tools import PSDImage
    except ImportError as exc:
        raise InputError("psd-tools is not installed; pip install -r tools/layer-consistency/requirements.txt") from exc
    try:
        document = PSDImage.open(path)
    except Exception as exc:
        raise InputError(f"could not read PSD {path}: {exc}") from exc
    warnings: list[str] = []
    hidden: list[str] = []
    layers: list[Layer] = []
    # psd-tools yields siblings bottom-to-top, which is the order we paint.
    for layer in document.descendants():
        if layer.is_group():
            continue
        layer_name = layer.name or "layer"
        if not layer.is_visible():
            hidden.append(layer_name)
            continue
        if not layer.has_pixels():
            warnings.append(f"skipped '{layer_name}' (no pixels)")
            continue
        try:
            image = layer.topil()
        except Exception as exc:
            warnings.append(f"skipped '{layer_name}' ({exc})")
            continue
        if image is None:
            warnings.append(f"skipped '{layer_name}' (no pixel buffer)")
            continue
        if image.mode != "RGBA":
            image = image.convert("RGBA")
        array = apply_opacity(np.asarray(image), int(getattr(layer, "opacity", 255)))
        placed = place(array, int(layer.left), int(layer.top), int(document.width), int(document.height))
        layers.append(Layer(raw_name=layer_name, canonical=canonical_name(layer_name), rgba=placed, source_name=layer_name))
        if not is_known(layer_name):
            warnings.append(f"unrecognised layer name '{layer_name}' (kept, not failed)")
        if getattr(layer, "has_mask", lambda: False)():
            warnings.append(f"'{layer_name}' has a layer mask; the mask is not applied, only the layer alpha")
        if getattr(layer, "clipping", False):
            warnings.append(f"'{layer_name}' is a clipping layer; clipping is not applied")
        blend = str(getattr(layer, "blend_mode", "NORMAL")).upper()
        if "NORMAL" not in blend and "PASS" not in blend:
            warnings.append(f"'{layer_name}' uses blend mode {blend}; it is composited as normal")
    if not layers:
        raise InputError(f"no visible pixel layers in {path}")
    return LayerSet(
        name=name,
        source=str(path),
        kind="psd",
        width=int(document.width),
        height=int(document.height),
        layers=layers,
        hidden_names=hidden,
        warnings=warnings,
    )


def write_png_folder(folder: Path, layers: list[tuple[str, np.ndarray]], order: list[str] | None = None) -> None:
    folder.mkdir(parents=True, exist_ok=True)
    for layer_name, image in layers:
        Image.fromarray(image, "RGBA").save(folder / f"{layer_name}.png")
    if order is not None:
        (folder / "order.txt").write_text("\n".join(order) + "\n", encoding="utf-8")


def write_psd(path: Path, size: tuple[int, int], layers: list[tuple[str, np.ndarray]]) -> None:
    """Write a layered PSD. `layers` is bottom to top, each image full-canvas RGBA."""
    from psd_tools import PSDImage
    from psd_tools.api.layers import PixelLayer

    width, height = size
    document = PSDImage.new(mode="RGBA", size=(width, height), depth=8)
    for layer_name, image in layers:
        ys, xs = np.nonzero(image[:, :, 3] >= 1)
        if len(xs) == 0:
            pil = Image.fromarray(image, "RGBA")
            left, top = 0, 0
        else:
            x0, x1 = int(xs.min()), int(xs.max())
            y0, y1 = int(ys.min()), int(ys.max())
            pil = Image.fromarray(image[y0 : y1 + 1, x0 : x1 + 1], "RGBA")
            left, top = x0, y0
        document.append(PixelLayer.frompil(pil, document, layer_name, top=top, left=left))
    path.parent.mkdir(parents=True, exist_ok=True)
    document.save(path)
