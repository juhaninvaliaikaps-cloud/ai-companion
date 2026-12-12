"""Build a disposable synthetic face rig for the headless review command.

The fixture is deliberately local and disposable. It has the same control
names the current `Happi Face Rig` uses, so the review tool can be exercised
without putting any private face asset in the repository.

    blender --background --python tools/blender-review/make_fixture.py -- \
        --output C:/temp/synthetic-face.blend
"""
from __future__ import annotations

import argparse
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

OMIT_KEYS = {
    "blink_right": ["eyeBlinkRight"],
    "flustered": ["flusteredFbxTransfer", "Flustered"],
}


def material(name: str, color: tuple[float, float, float, float]) -> bpy.types.Material:
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = color
    return mat


def add_sphere(name: str, location, scale, mat) -> bpy.types.Object:
    bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=12, radius=1.0, location=location)
    obj = bpy.context.object
    obj.name = name
    obj.scale = scale
    obj.data.materials.append(mat)
    return obj


def add_box(name: str, location, scale, mat) -> bpy.types.Object:
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=location)
    obj = bpy.context.object
    obj.name = name
    obj.scale = scale
    obj.data.materials.append(mat)
    return obj


def join(objects: list[bpy.types.Object], name: str) -> bpy.types.Object:
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.object.join()
    joined = bpy.context.object
    joined.name = name
    return joined


def vertices_for_material(obj: bpy.types.Object, mat: bpy.types.Material) -> set[int]:
    index = next((i for i, item in enumerate(obj.data.materials) if item == mat), None)
    if index is None:
        return set()
    vertices = set()
    for polygon in obj.data.polygons:
        if polygon.material_index == index:
            vertices.update(polygon.vertices)
    return vertices


def deform_near_eye(co: Vector, side: int, amount: float) -> Vector:
    # The mask already selects the lid mesh; move the whole lid on this side so
    # the box does not stretch into spikes at its outer corners.
    if co.x * side > -0.08:
        center_z = 1.58
        co.z = center_z + (co.z - center_z) * max(0.0, 1.0 - amount)
    return co


def deform_iris(co: Vector, side: int, dx: float = 0.0, dz: float = 0.0) -> Vector:
    cx = side * 0.16
    if abs(co.x - cx) < 0.10 and co.y < -0.43 and abs(co.z - 1.58) < 0.13:
        co.x += dx
        co.z += dz
    return co


def deform_mouth_corner(co: Vector, side: int, dz: float) -> Vector:
    if co.x * side > 0.10 and abs(co.x) < 0.27 and co.y < -0.35 and 1.30 < co.z < 1.43:
        target = 0.10 + min(abs(co.x), 0.27)
        co.z += dz * ((abs(co.x) - target) + 0.08) / 0.25
    return co


def deform_cheek(co: Vector, side: int, dz: float) -> Vector:
    if co.x * side > 0.10 and abs(co.x) < 0.42 and co.y < -0.18 and 1.45 < co.z < 1.70:
        co.z += dz
        co.x *= 1.025
    return co


def deform_jaw(co: Vector) -> Vector:
    if co.z < 1.36 and abs(co.x) < 0.24 and co.y < -0.32:
        co.z -= 0.07
    return co


def deform_spread(co: Vector) -> Vector:
    if co.z < 1.42 and co.y < -0.30:
        co.x *= 1.18
    return co


def add_shape_key(face: bpy.types.Object, name: str, change, omit: set[str], mask=None) -> None:
    key = face.shape_key_add(name=name, from_mix=False)
    key.value = 0.0
    if name in omit:
        return
    for i, vertex in enumerate(face.data.vertices):
        if mask is not None and i not in mask:
            continue
        key.data[i].co = change(vertex.co.copy())


def main() -> int:
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", required=True)
    parser.add_argument("--omit", choices=sorted(OMIT_KEYS), action="append", default=[])
    parser.add_argument("--eye-bones", action="store_true", help="bind framing eye meshes to the eye bones")
    args = parser.parse_args(argv)
    omit = set()
    for item in args.omit:
        omit.update(OMIT_KEYS[item])

    bpy.ops.wm.read_factory_settings(use_empty=True)
    skin = material("Synthetic skin", (0.62, 0.44, 0.36, 1))
    white = material("Synthetic eye white", (0.92, 0.92, 0.88, 1))
    iris = material("Synthetic chestnut iris", (0.28, 0.12, 0.055, 1))
    mouth = material("Synthetic mouth", (0.20, 0.035, 0.045, 1))
    lid = material("Synthetic lid", (0.52, 0.34, 0.27, 1))

    bpy.ops.mesh.primitive_uv_sphere_add(segments=32, ring_count=18, radius=1.0, location=(0, 0, 1.55))
    head = bpy.context.object
    head.name = "Synthetic head"
    head.scale = (0.46, 0.38, 0.62)
    head.data.materials.append(skin)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    parts = [head]
    for side, suffix in ((-1, "Left"), (1, "Right")):
        eye = add_sphere("Synthetic eye " + suffix, (side * 0.16, -0.40, 1.58),
                         (0.105, 0.075, 0.105), white)
        parts.append(eye)
        iris_obj = add_sphere("Synthetic iris " + suffix, (side * 0.16, -0.475, 1.58),
                              (0.052, 0.025, 0.052), iris)
        parts.append(iris_obj)
        upper = add_box("Synthetic upper lid " + suffix, (side * 0.16, -0.465, 1.68),
                        (0.26, 0.035, 0.055), lid)
        lower = add_box("Synthetic lower lid " + suffix, (side * 0.16, -0.465, 1.48),
                        (0.24, 0.03, 0.035), lid)
        parts.extend([upper, lower])

    nose = add_sphere("Synthetic nose", (0, -0.48, 1.53), (0.055, 0.09, 0.11), skin)
    parts.append(nose)
    upper_lip = add_box("Synthetic upper lip", (0, -0.43, 1.38), (0.30, 0.045, 0.035), mouth)
    lower_lip = add_box("Synthetic lower lip", (0, -0.43, 1.33), (0.28, 0.045, 0.04), mouth)
    parts.extend([upper_lip, lower_lip])

    face = join(parts, "Happi Body")
    face.shape_key_add(name="Basis", from_mix=False)
    lid_mask = vertices_for_material(face, lid)
    iris_mask = vertices_for_material(face, iris)
    mouth_mask = vertices_for_material(face, mouth)
    skin_mask = vertices_for_material(face, skin)

    add_shape_key(face, "eyeBlinkLeft", lambda co: deform_near_eye(co, -1, 0.92), omit, lid_mask)
    add_shape_key(face, "eyeBlinkRight", lambda co: deform_near_eye(co, 1, 0.92), omit, lid_mask)
    add_shape_key(face, "eyeLookInLeft", lambda co: deform_iris(co, -1, dx=0.05), omit, iris_mask)
    add_shape_key(face, "eyeLookOutRight", lambda co: deform_iris(co, 1, dx=0.05), omit, iris_mask)
    add_shape_key(face, "eyeLookOutLeft", lambda co: deform_iris(co, -1, dx=-0.05), omit, iris_mask)
    add_shape_key(face, "eyeLookInRight", lambda co: deform_iris(co, 1, dx=-0.05), omit, iris_mask)
    add_shape_key(face, "eyeLookUpLeft", lambda co: deform_iris(co, -1, dz=0.045), omit, iris_mask)
    add_shape_key(face, "eyeLookUpRight", lambda co: deform_iris(co, 1, dz=0.045), omit, iris_mask)
    add_shape_key(face, "eyeLookDownLeft", lambda co: deform_iris(co, -1, dz=-0.045), omit, iris_mask)
    add_shape_key(face, "eyeLookDownRight", lambda co: deform_iris(co, 1, dz=-0.045), omit, iris_mask)
    add_shape_key(face, "flusteredFbxTransfer", lambda co: deform_cheek(co, -1, 0.018) if co.x < 0 else deform_cheek(co, 1, 0.018), omit)
    add_shape_key(face, "jawOpenLips", deform_jaw, omit, mouth_mask)
    add_shape_key(face, "lipCornerSmileLeft", lambda co: deform_mouth_corner(co, -1, 0.06), omit, mouth_mask)
    add_shape_key(face, "lipCornerSmileRight", lambda co: deform_mouth_corner(co, 1, 0.06), omit, mouth_mask)
    add_shape_key(face, "cheekLiftLeft", lambda co: deform_cheek(co, -1, 0.03), omit)
    add_shape_key(face, "cheekLiftRight", lambda co: deform_cheek(co, 1, 0.03), omit)
    add_shape_key(face, "lipSpread", deform_spread, omit, mouth_mask)
    for key_name in list(omit):
        key = face.data.shape_keys.key_blocks.get(key_name)
        if key is not None:
            face.shape_key_remove(key)

    # Framing eyes are hidden duplicates; the review uses them to find the face
    # without needing a camera in the fixture.
    framing_eyes = []
    for side, suffix in ((-1, "Left"), (1, "Right")):
        eye = add_sphere("Happi Eye" + suffix, (side * 0.16, -0.40, 1.58),
                         (0.05, 0.05, 0.05), white)
        eye.hide_render = True
        framing_eyes.append(eye)

    arm_data = bpy.data.armatures.new("Happi humanoid rig")
    rig = bpy.data.objects.new("Happi Face Rig", arm_data)
    bpy.context.scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    for name, head_co, tail_co in (
        ("Head", (0, 0, 1.45), (0, 0, 1.90)),
        ("Jaw", (0, -0.30, 1.40), (0, -0.42, 1.30)),
        ("EyeLeft", (-0.16, -0.40, 1.58), (-0.16, -0.52, 1.58)),
        ("EyeRight", (0.16, -0.40, 1.58), (0.16, -0.52, 1.58)),
    ):
        bone = arm_data.edit_bones.new(name)
        bone.head = head_co
        bone.tail = tail_co
    bpy.ops.object.mode_set(mode="OBJECT")
    rig["Flustered"] = 0.0
    if "Flustered" in omit:
        rig.pop("Flustered", None)
    else:
        key = face.data.shape_keys.key_blocks["flusteredFbxTransfer"]
        driver = key.driver_add("value").driver
        variable = driver.variables.new()
        variable.name = "amount"
        variable.type = "SINGLE_PROP"
        variable.targets[0].id = rig
        variable.targets[0].data_path = '["Flustered"]'
        driver.expression = "amount"

    face.parent = rig
    for eye in framing_eyes:
        world_matrix = eye.matrix_world.copy()
        eye.parent = rig
        if args.eye_bones:
            eye.parent_type = "BONE"
            eye.parent_bone = eye.name.replace("Happi Eye", "Eye")
            bpy.context.view_layer.update()
            eye.matrix_world = world_matrix

    controls = bpy.data.objects.new("Facial Shape Controls", None)
    bpy.context.scene.collection.objects.link(controls)
    controls.location = (0, 0.32, 1.1)
    for name in ("Jaw Open", "Lip Corner Smile Left", "Lip Corner Smile Right", "Lip Spread"):
        controls[name] = 0.0

    camera_data = bpy.data.cameras.new("Face Study Camera")
    camera_data.type = "ORTHO"
    camera_data.ortho_scale = 0.72
    camera = bpy.data.objects.new("Face Study Camera", camera_data)
    bpy.context.scene.collection.objects.link(camera)
    camera.location = (0, -2.5, 1.55)
    camera.rotation_euler = (math.radians(90), 0, 0)
    bpy.context.scene.camera = camera

    output = Path(args.output)
    output.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(output))
    print("FIXTURE", output)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())



