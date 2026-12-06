"""Headless face-rig review for Happi's Blender facial rig.

Run inside Blender:

    blender --background --python tools/blender-review/review_face.py -- \
        --input C:/local/face.blend --output C:/local/review

The input .blend is never saved. The command:
  * resolves the rig/control names from a small mapping,
  * validates independent blinks, gaze and flustered + blink mixing,
  * applies a repeatable open/half/full blink matrix plus optional states,
  * renders identical front and three-quarter cameras,
  * writes a machine-readable manifest.json with the applied values.

The default mapping matches the current `Happi Face Rig` / `Happi Body`
shape-key names. Use --mapping when Codex settles on final exported names.
"""
from __future__ import annotations

import argparse
import datetime as _dt
import json
import math
import sys
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any, Iterable

import bpy
from mathutils import Quaternion, Vector

SCHEMA = "happi.face-review.v1"


def _default_mapping() -> dict:
    return {
        "objects": {
            "face": ["Happi Body"],
            "armature": ["Happi Face Rig"],
            "controls": ["Facial Shape Controls"],
            "eyes": ["Happi EyeLeft", "Happi EyeRight"],
            "reference_camera": ["Face Study Camera"],
        },
        "channels": {
            "blink_left": {"shape_keys": ["eyeBlinkLeft"]},
            "blink_right": {"shape_keys": ["eyeBlinkRight"]},
            "gaze_left": {
                "shape_keys": ["eyeLookInLeft", "eyeLookOutRight"],
            },
            "gaze_right": {
                "shape_keys": ["eyeLookOutLeft", "eyeLookInRight"],
            },
            "gaze_up": {
                "shape_keys": ["eyeLookUpLeft", "eyeLookUpRight"],
            },
            "gaze_down": {
                "shape_keys": ["eyeLookDownLeft", "eyeLookDownRight"],
            },
            "flustered": {
                "shape_keys": ["flusteredFbxTransfer"],
                "armature_properties": ["Flustered"],
            },
            "jaw_open": {
                "shape_keys": ["jawOpenLips"],
                "control_properties": ["Jaw Open"],
            },
            "smile_left": {"shape_keys": ["lipCornerSmileLeft"]},
            "smile_right": {"shape_keys": ["lipCornerSmileRight"]},
            "laugh": {
                "shape_keys": ["cheekLiftLeft", "cheekLiftRight"],
            },
            "speech": {"shape_keys": ["lipSpread"]},
        },
        "render": {
            "resolution": 512,
            "ortho_scale_fallback": 0.55,
            "three_quarter_degrees": 35.0,
        },
    }


REQUIRED_CHANNELS = ["blink_left", "blink_right", "gaze_left", "gaze_right", "flustered"]
OPTIONAL_CHANNELS = ["jaw_open", "smile_left", "smile_right", "laugh", "speech"]

STATES = [
    # name, values, required
    ("blink_open", {"blink_left": 0.0, "blink_right": 0.0}, True),
    ("blink_half", {"blink_left": 0.5, "blink_right": 0.5}, True),
    ("blink_full", {"blink_left": 1.0, "blink_right": 1.0}, True),
    ("blink_left_only", {"blink_left": 1.0, "blink_right": 0.0}, True),
    ("blink_right_only", {"blink_left": 0.0, "blink_right": 1.0}, True),
    ("gaze_front", {"gaze_left": 0.0, "gaze_right": 0.0}, True),
    ("gaze_turned_left", {"gaze_left": 1.0, "gaze_right": 0.0}, True),
    ("gaze_turned_right", {"gaze_left": 0.0, "gaze_right": 1.0}, True),
    ("flustered_blink", {"flustered": 1.0, "blink_left": 0.5, "blink_right": 0.5}, True),
    ("flustered_blink_full", {"flustered": 1.0, "blink_left": 1.0, "blink_right": 1.0}, True),
    ("blink_with_turned_gaze", {"blink_left": 1.0, "blink_right": 0.0, "gaze_left": 1.0, "gaze_right": 0.0}, True),
    ("smile", {"smile_left": 1.0, "smile_right": 1.0}, False),
    ("laugh", {"laugh": 1.0}, False),
    ("speech", {"speech": 0.8, "jaw_open": 0.8}, False),
    ("speech_while_smiling", {"smile_left": 0.7, "smile_right": 0.7, "speech": 0.6, "jaw_open": 0.7}, False),
]


@dataclass
class Target:
    kind: str
    label: str
    owner: Any
    key: str
    axis: int = 0
    max_degrees: float = 20.0
    driven: bool = False

    def set(self, value: float) -> None:
        if self.driven:
            return
        value = max(0.0, min(1.0, float(value)))
        if self.kind == "shape_key":
            self.owner.value = value
        elif self.kind == "property":
            self.owner[self.key] = value
            self.owner.update_tag()
        elif self.kind == "bone":
            self.owner.rotation_mode = "XYZ"
            self.owner.rotation_euler[self.axis] = math.radians(value * self.max_degrees)

    def read(self) -> float:
        if self.kind == "shape_key":
            return float(self.owner.value)
        if self.kind == "property":
            return float(self.owner.get(self.key, 0.0))
        if self.kind == "bone":
            return max(0.0, math.degrees(self.owner.rotation_euler[self.axis]) / self.max_degrees)
        return 0.0

    def reset(self) -> None:
        self.set(0.0)


@dataclass
class Channel:
    name: str
    targets: list[Target] = field(default_factory=list)
    missing: list[str] = field(default_factory=list)

    @property
    def available(self) -> bool:
        return bool(self.targets)

    def setup(self) -> None:
        for target in self.targets:
            target.reset()

    def apply(self, value: float) -> None:
        for target in self.targets:
            target.set(value)

    def read(self) -> dict[str, float]:
        return {target.label: target.read() for target in self.targets}


def _load_mapping(path: str | None) -> dict:
    mapping = _default_mapping()
    custom = {}
    if path:
        with open(path, "r", encoding="utf-8") as handle:
            custom = json.load(handle)
    # A shallow merge is enough for the explicit object and channel maps.
    for section in ("objects", "channels", "render"):
        if section in custom:
            mapping[section].update(custom[section])
    _prefer_skinned_eye_bones(mapping, custom.get("channels", {}))
    return mapping


def _first_existing(names: Iterable[str], objects: dict[str, Any]) -> str | None:
    for name in names:
        if name in objects:
            return name
    return None


def _prefer_skinned_eye_bones(mapping: dict, overrides: dict) -> None:
    objects = bpy.data.objects
    spec = mapping["objects"]
    rig_name = _first_existing(spec["armature"], objects)
    rig = objects.get(rig_name) if rig_name else None
    bones = ("EyeLeft", "EyeRight")
    if rig is None or rig.type != "ARMATURE" or any(name not in rig.pose.bones for name in bones):
        return
    eyes = [objects.get(name) for name in spec["eyes"]]
    bound = [
        eye for eye in eyes if eye is not None and eye.type == "MESH" and (
            (eye.parent == rig and eye.parent_type == "BONE" and eye.parent_bone in bones)
            or any(mod.type == "ARMATURE" and mod.object == rig for mod in eye.modifiers)
        )
    ]
    if not bound:
        return
    # Happi's eye bones point up in rest pose. Rotation about their local Y
    # turns the iris horizontally. Body gaze keys do not drive these eyes.
    for channel, axis, degrees in (
        ("gaze_left", 1, -15.0), ("gaze_right", 1, 15.0),
        ("gaze_up", 0, -10.0), ("gaze_down", 0, 10.0),
    ):
        if channel not in overrides:
            mapping["channels"][channel] = {
                "bones": bones, "bone_axis": axis, "max_degrees": degrees
            }


def _find_shape_key_targets(mapping: dict) -> dict[str, list[Target]]:
    result: dict[str, list[Target]] = {}
    # The face body and the separate lip/teeth meshes share several shape-key
    # names. Apply a channel to every mesh that carries it.
    meshes = [obj for obj in bpy.data.objects if obj.type == "MESH"]
    for channel, spec in mapping.get("channels", {}).items():
        for key_name in spec.get("shape_keys", []):
            for mesh in meshes:
                if not mesh or mesh.type != "MESH" or not mesh.data.shape_keys:
                    continue
                shape_keys = mesh.data.shape_keys
                key = shape_keys.key_blocks.get(key_name)
                if key is None:
                    continue
                animation = shape_keys.animation_data
                driver = animation.drivers.find(key.path_from_id("value")) if animation else None
                result.setdefault(channel, []).append(Target(
                    "shape_key", f"{mesh.name}:{key_name}", key, key_name,
                    driven=driver is not None and not driver.mute,
                ))
    return result


def _find_property_targets(mapping: dict,
                           armature_name: str | None) -> dict[str, list[Target]]:
    result: dict[str, list[Target]] = {}
    armature = bpy.data.objects.get(armature_name) if armature_name else None
    for channel, spec in mapping.get("channels", {}).items():
        for key_name in spec.get("control_properties", []):
            for control_name in mapping.get("objects", {}).get("controls", []):
                control = bpy.data.objects.get(control_name)
                if control is not None and key_name in control:
                    result.setdefault(channel, []).append(
                        Target("property", f"{control.name}:{key_name}", control, key_name)
                    )
        for key_name in spec.get("armature_properties", []):
            if armature is not None and key_name in armature:
                result.setdefault(channel, []).append(
                    Target("property", f"{armature.name}:{key_name}", armature, key_name)
                )
    return result


def _find_bone_targets(mapping: dict, armature_name: str | None) -> dict[str, list[Target]]:
    result: dict[str, list[Target]] = {}
    armature = bpy.data.objects.get(armature_name) if armature_name else None
    if armature is None or armature.type != "ARMATURE":
        return result
    for channel, spec in mapping.get("channels", {}).items():
        for bone_name in spec.get("bones", []):
            bone = armature.pose.bones.get(bone_name)
            if bone is None:
                continue
            axis = int(spec.get("bone_axis", 0))
            degrees = float(spec.get("max_degrees", 20.0))
            if axis not in range(3) or not math.isfinite(degrees) or degrees == 0:
                raise ValueError(f"{channel}: bone_axis must be 0–2 and max_degrees must be finite and nonzero")
            result.setdefault(channel, []).append(Target(
                "bone", f"{armature.name}:{bone_name}", bone, bone_name,
                axis=axis, max_degrees=degrees
            ))
    return result


def _resolve(mapping: dict) -> tuple[dict[str, Channel], dict[str, Any]]:
    objects = bpy.data.objects
    object_spec = mapping.get("objects", {})
    face_name = _first_existing(object_spec.get("face", []), objects)
    armature_name = _first_existing(object_spec.get("armature", []), objects)
    eye_names = [name for name in object_spec.get("eyes", []) if name in objects]

    shape_targets = _find_shape_key_targets(mapping)
    property_targets = _find_property_targets(mapping, armature_name)
    bone_targets = _find_bone_targets(mapping, armature_name)

    channels: dict[str, Channel] = {}
    for name in mapping.get("channels", {}):
        channels[name] = Channel(name)
        channels[name].targets.extend(shape_targets.get(name, []))
        channels[name].targets.extend(property_targets.get(name, []))
        channels[name].targets.extend(bone_targets.get(name, []))

    return channels, {
        "face": face_name,
        "armature": armature_name,
        "eyes": eye_names,
        "object_names": sorted(objects.keys()),
    }


def _world_bounds(obj: Any) -> tuple[Vector, Vector, float] | None:
    if obj is None or obj.type != "MESH":
        return None
    points = [obj.matrix_world @ vertex.co for vertex in obj.data.vertices]
    if not points:
        return None
    lo = Vector((min(p.x for p in points), min(p.y for p in points), min(p.z for p in points)))
    hi = Vector((max(p.x for p in points), max(p.y for p in points), max(p.z for p in points)))
    return lo, hi, (hi - lo).length


def _frame_context(resolved: dict[str, Any], mapping: dict, face_name: str | None,
                   armature_name: str | None) -> tuple[Vector, float]:
    eyes = [bpy.data.objects.get(name) for name in resolved.get("eyes", [])]
    centers = []
    for eye in eyes:
        bounds = _world_bounds(eye)
        if bounds:
            centers.append((bounds[0] + bounds[1]) * 0.5)
    if len(centers) >= 2:
        center = sum(centers[1:], centers[0]) / len(centers)
        distance = max((centers[i] - centers[j]).length for i in range(len(centers)) for j in range(i))
        return center, max(0.18, distance * 5.5)

    armature = bpy.data.objects.get(armature_name) if armature_name else None
    if armature and armature.type == "ARMATURE" and "Head" in armature.pose.bones:
        head = armature.matrix_world @ armature.pose.bones["Head"].head
        return head, 0.55

    bounds = _world_bounds(bpy.data.objects.get(face_name) if face_name else None)
    if bounds:
        lo, hi, length = bounds
        return (lo + hi) * 0.5, max(0.35, length * 1.1)

    return Vector((0.0, 0.0, 1.5)), mapping.get("render", {}).get("ortho_scale_fallback", 0.55)


def _camera(name: str, position: Vector, target: Vector, ortho_scale: float) -> Any:
    data = bpy.data.cameras.new(name)
    data.type = "ORTHO"
    data.ortho_scale = ortho_scale
    obj = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(obj)
    obj.location = position
    obj.rotation_euler = (target - position).to_track_quat("-Z", "Y").to_euler()
    return obj


def _setup_render(resolved: dict[str, Any], mapping: dict, scene_render: bool) -> tuple[Any, Any]:
    scene = bpy.context.scene
    face_name = resolved.get("face")
    armature_name = resolved.get("armature")
    center, scale = _frame_context(resolved, mapping, face_name, armature_name)
    reference_name = _first_existing(
        mapping.get("objects", {}).get("reference_camera", []), bpy.data.objects
    )
    reference = bpy.data.objects.get(reference_name) if reference_name else None
    if reference and reference.type == "CAMERA":
        data = reference.data
        if data.type == "ORTHO":
            scale = data.ortho_scale
        front_position = reference.matrix_world.translation.copy()
        front_rotation = reference.matrix_world.to_quaternion()
        # The reference camera has no explicit look-at empty. Keep the orbit
        # centred on the point it looks at, not on the full-body mesh bounds.
        forward = front_rotation @ Vector((0.0, 0.0, -1.0))
        distance = (center - front_position).dot(forward)
        if distance <= 0.0:
            distance = max(0.8, scale * 4.5)
        center = front_position + forward * distance
    else:
        distance = max(0.8, scale * 4.5)
        front_position = center + Vector((0.0, -distance, 0.0))
        front_rotation = (center - front_position).to_track_quat("-Z", "Y")

    front = _camera("Review Front", front_position, center, scale)
    front.rotation_mode = "QUATERNION"
    front.rotation_quaternion = front_rotation

    angle = math.radians(float(mapping.get("render", {}).get("three_quarter_degrees", 35.0)))
    offset = front_position - center
    rotated = Quaternion((0.0, 0.0, 1.0), angle) @ offset
    three = _camera("Review Three Quarter", center + rotated, center, scale)

    if not scene_render:
        scene.render.engine = "BLENDER_WORKBENCH"
        display = scene.display.shading
        display.light = "STUDIO"
        display.color_type = "MATERIAL"
        display.background_type = "VIEWPORT"
        display.background_color = (0.055, 0.06, 0.075)
        display.show_shadows = True
        display.show_cavity = True
        display.cavity_type = "WORLD"
        if scene.world is None:
            scene.world = bpy.data.worlds.new("Review World")
        scene.world.color = (0.055, 0.06, 0.075)
    scene.render.resolution_x = int(mapping.get("render", {}).get("resolution", 512))
    scene.render.resolution_y = int(mapping.get("render", {}).get("resolution", 512))
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = False
    scene.camera = front
    return front, three


def _reset(channels: dict[str, Channel]) -> None:
    for channel in channels.values():
        channel.setup()


def _apply(state_values: dict[str, float], channels: dict[str, Channel]) -> dict[str, Any]:
    _reset(channels)
    applied: dict[str, float] = {}
    target_values: dict[str, dict[str, float]] = {}
    mismatched: list[str] = []
    unavailable: list[str] = []
    for name, value in state_values.items():
        channel = channels.get(name)
        if channel is None or not channel.available:
            unavailable.append(name)
        elif value:
            # Opposing gaze channels can share a bone axis. A zero value
            # means neutral for this direction and must not overwrite a turn.
            channel.apply(value)
    bpy.context.view_layer.update()
    for name, requested in state_values.items():
        channel = channels.get(name)
        if channel is None or not channel.available:
            continue
        values = channel.read()
        target_values[name] = values
        actual = max(values.values(), key=lambda value: abs(value - requested))
        applied[name] = actual
        if not math.isclose(actual, requested, abs_tol=0.0001):
            mismatched.append(name)
    return {
        "requested": state_values, "applied": applied, "target_values": target_values,
        "unavailable": unavailable, "mismatched": mismatched,
    }


def _render_state(state_name: str, out_dir: Path, front: Any, three: Any) -> dict[str, str]:
    scene = bpy.context.scene
    paths: dict[str, str] = {}
    for label, camera in (("front", front), ("three_quarter", three)):
        scene.camera = camera
        path = out_dir / f"{label}_{state_name}.png"
        scene.render.filepath = str(path)
        bpy.ops.render.render(write_still=True)
        paths[label] = str(path)
    return paths


def _eye_vertices(resolved: dict[str, Any]) -> dict[str, list[Vector]]:
    graph = bpy.context.evaluated_depsgraph_get()
    result = {}
    for name in resolved["eyes"]:
        eye = bpy.data.objects[name].evaluated_get(graph)
        if eye.type == "MESH":
            vertices = eye.data.vertices
            stride = max(1, len(vertices) // 64)
            result[name] = [eye.matrix_world @ vertices[i].co for i in range(0, len(vertices), stride)]
    return result


def _manifest(args: argparse.Namespace, channels: dict[str, Channel], resolved: dict[str, Any],
              states: list[dict], validation: dict) -> dict:
    missing_objects = []
    for key in ("face", "armature"):
        if not resolved.get(key):
            missing_objects.append(key)
    return {
        "schema": SCHEMA,
        "generated_at": _dt.datetime.now(_dt.timezone.utc).isoformat(),
        "blender": bpy.app.version_string,
        "input_name": Path(args.input).name,
        "render_engine": None if args.no_render else bpy.context.scene.render.engine,
        "rig": {
            "face": resolved.get("face"),
            "armature": resolved.get("armature"),
            "eyes": resolved.get("eyes", []),
            "missing_objects": missing_objects,
        },
        "channels": {
            name: {
                "available": channel.available,
                "targets": [target.label for target in channel.targets],
                "missing_targets": channel.missing,
            }
            for name, channel in channels.items()
        },
        "required_channels": REQUIRED_CHANNELS,
        "missing_required_channels": [
            name for name in REQUIRED_CHANNELS
            if name not in channels or not channels[name].available
        ],
        "states": states,
        "validation": validation,
        "ok": validation.get("ok", False),
    }


def _validate(channels: dict[str, Channel], manifest_states: list[dict],
              missing_objects: list[str], gaze_motion: dict[str, dict[str, float]]) -> dict:
    def state(name: str) -> dict:
        for item in manifest_states:
            if item["name"] == name:
                return item
        return {"applied": {}, "unavailable": []}

    left = state("blink_left_only").get("applied", {})
    right = state("blink_right_only").get("applied", {})
    front = state("gaze_front").get("applied", {})
    turned_left = state("gaze_turned_left").get("applied", {})
    turned_right = state("gaze_turned_right").get("applied", {})
    mix = state("flustered_blink").get("applied", {})

    independent = (
        left.get("blink_left", 0.0) >= 0.9 and left.get("blink_right", 1.0) <= 0.1
        and right.get("blink_right", 0.0) >= 0.9 and right.get("blink_left", 1.0) <= 0.1
    )
    gaze = (
        abs(front.get("gaze_left", -1.0)) <= 0.1
        and abs(front.get("gaze_right", -1.0)) <= 0.1
        and turned_left.get("gaze_left", 0.0) >= 0.9
        and turned_left.get("gaze_right", 1.0) <= 0.1
        and turned_right.get("gaze_right", 0.0) >= 0.9
        and turned_right.get("gaze_left", 1.0) <= 0.1
    )
    motion_ok = all(
        len(motion) >= 2 and min(motion.values()) > 1e-5 for motion in gaze_motion.values()
    ) if gaze_motion else None
    mixed = (mix.get("flustered", 0.0) >= 0.9
             and min(mix.get("blink_left", 0.0), mix.get("blink_right", 0.0)) >= 0.4)
    missing_required = [
        name for name in REQUIRED_CHANNELS if name not in channels or not channels[name].available
    ]
    failed_states = [
        item["name"] for item in manifest_states
        if item["required"] and (item["unavailable"] or item["mismatched"])
    ]
    ok = (not missing_required and not missing_objects
          and independent and gaze and mixed and not failed_states and motion_ok is not False)
    return {
        "ok": ok,
        "missing_objects": missing_objects,
        "missing_required_channels": missing_required,
        "independent_left_right_blink": independent,
        "front_and_turned_gaze": gaze,
        "both_eyeballs_moved": motion_ok,
        "gaze_vertex_displacements": gaze_motion,
        "flustered_with_blink": mixed,
        "failed_required_states": failed_states,
    }


def main() -> int:
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description="Headless Blender facial-rig review")
    parser.add_argument("--input", required=True, help="local .blend to review; never saved")
    parser.add_argument("--output", required=True, help="directory for PNGs and manifest.json")
    parser.add_argument("--mapping", help="optional JSON name mapping")
    parser.add_argument("--no-render", action="store_true", help="validate and write manifest only")
    parser.add_argument("--scene-render", action="store_true",
                        help="use the input scene's render engine, materials and lighting")
    parser.add_argument("--allow-incomplete", action="store_true",
                        help="return 0 even when required controls are missing")
    args = parser.parse_args(argv)

    input_path = Path(args.input)
    if not input_path.is_file():
        print(f"ERROR: input .blend does not exist: {input_path}", file=sys.stderr)
        return 2
    out_dir = Path(args.output)
    out_dir.mkdir(parents=True, exist_ok=True)

    try:
        bpy.ops.wm.open_mainfile(filepath=str(input_path))
    except Exception as exc:  # Blender raises RuntimeError for unreadable files
        print(f"ERROR: could not open {input_path}: {exc}", file=sys.stderr)
        return 2

    try:
        mapping = _load_mapping(args.mapping)
        channels, resolved = _resolve(mapping)
    except (OSError, ValueError, TypeError, AttributeError) as exc:
        print(f"ERROR: invalid review mapping: {exc}", file=sys.stderr)
        return 2
    for channel in channels.values():
        channel.missing = [] if channel.available else ["no matching target"]
    _reset(channels)

    front = three = None
    if not args.no_render:
        front, three = _setup_render(resolved, mapping, args.scene_render)

    manifest_states: list[dict] = []
    gaze_motion = {}
    track_eyes = bool(mapping["objects"]["eyes"]) and any(
        target.kind == "bone"
        for name in ("gaze_left", "gaze_right") if name in channels
        for target in channels[name].targets
    )
    if track_eyes:
        _apply({}, channels)
        neutral_eyes = _eye_vertices(resolved)
    for name, values, required in STATES:
        result = _apply(values, channels)
        item = {
            "name": name,
            "required": required,
            **result,
            "status": "unavailable" if result["unavailable"] else "applied",
        }
        if result["mismatched"] or (required and result["unavailable"]):
            item["status"] = "failed"
        if track_eyes and name in ("gaze_turned_left", "gaze_turned_right"):
            posed_eyes = _eye_vertices(resolved)
            gaze_motion[name] = {
                eye: max((after - before).length for before, after in zip(vertices, posed_eyes[eye]))
                for eye, vertices in neutral_eyes.items() if vertices and posed_eyes.get(eye)
            }
        if front is not None and three is not None and not result["unavailable"]:
            item["renders"] = _render_state(name, out_dir, front, three)
        manifest_states.append(item)

    _reset(channels)
    missing_objects = [key for key in ("face", "armature") if not resolved.get(key)]
    validation = _validate(channels, manifest_states, missing_objects, gaze_motion)
    manifest = _manifest(args, channels, resolved, manifest_states, validation)
    manifest_path = out_dir / "manifest.json"
    manifest_path.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")

    print(f"Review manifest: {manifest_path}")
    print(json.dumps({
        "ok": manifest["ok"],
        "missing_objects": manifest["rig"]["missing_objects"],
        "missing_required_channels": manifest["missing_required_channels"],
        "validation": validation,
        "states": len(manifest_states),
    }, indent=2))
    if not manifest["ok"] and not args.allow_incomplete:
        return 2
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

