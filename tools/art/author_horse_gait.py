"""Author a trot gait into generated horse rigs lacking leg animation.

Usage:
  blender -b --python tools/art/author_horse_gait.py -- <src_root> <dst_root> [unit ...]

For every rig that carries the generated horse_* leg bones, the existing
"walk" action keeps its rider/human channels; the eight horse leg bones
get a diagonal-pair trot cycle (FL+HR in phase, FR+HL opposite), the body
bobs subtly, and the neck nods with the stride. Rigs without the expected
bones are skipped. Output mirrors the source layout: <dst>/<unit>/<unit>.glb.
"""
import math
import sys
from pathlib import Path

import bpy

LEGS = ("horse_fl_u", "horse_fr_u", "horse_hl_u", "horse_hr_u")
LOWERS = ("horse_fl_l", "horse_fr_l", "horse_hl_l", "horse_hr_l")
FRONT = {"horse_fl_u", "horse_fr_u", "horse_fl_l", "horse_fr_l"}
# Trot phase per upper leg: diagonal pairs together.
PHASE = {"horse_fl_u": 0.0, "horse_hr_u": 0.0, "horse_fr_u": math.pi, "horse_hl_u": math.pi}
SWING = 0.48       # upper-leg swing amplitude, radians
FOLD = 0.55        # lower-leg fold amplitude while swinging forward
PERIOD = 16.0      # frames per stride cycle
BOB = 0.02         # body bob amplitude, metres


def author_gait(rig):
    bones = rig.data.bones
    if any(not bones.get(name) for name in LEGS + LOWERS):
        return False
    rig.animation_data_create()
    action = bpy.data.actions.get("walk")
    if action is None:
        action = bpy.data.actions.new("walk")
    rig.animation_data.action = action

    # Clear any existing channels for the bones we (re)author.
    owned = set(LEGS + LOWERS + ("horse_body", "horse_neck"))

    def all_fcurves(act):
        found = []
        legacy = getattr(act, "fcurves", None)
        if legacy:
            found.extend(list(legacy))
        for layer in getattr(act, "layers", []):
            for strip in getattr(layer, "strips", []):
                for bag in getattr(strip, "channelbags", []) or []:
                    curves = getattr(bag, "fcurves", None)
                    if curves:
                        found.extend(list(curves))
        # NLA strips carry their own fcurves in Blender 5.x.
        ad = rig.animation_data
        if ad:
            for track in ad.nla_tracks:
                for st in track.strips:
                    if getattr(st, "action", None) == act:
                        curves = getattr(st, "fcurves", None)
                        if curves:
                            found.extend(list(curves))
        return found

    def _contains(curves, fc):
        return any(c is fc for c in curves)

    def remove_fcurve(act, fc):
        legacy = getattr(act, "fcurves", None)
        if legacy and _contains(legacy, fc):
            legacy.remove(fc)
            return
        for layer in getattr(act, "layers", []):
            for strip in getattr(layer, "strips", []):
                for bag in getattr(strip, "channelbags", []) or []:
                    curves = getattr(bag, "fcurves", None)
                    if curves and _contains(curves, fc):
                        curves.remove(fc)
                        return
        ad = rig.animation_data
        if ad:
            for track in ad.nla_tracks:
                for st in track.strips:
                    curves = getattr(st, "fcurves", None)
                    if curves and _contains(curves, fc):
                        curves.remove(fc)
                        return

    for fc in all_fcurves(action):
        if any(f'pose.bones["{name}"]' in fc.data_path for name in owned):
            remove_fcurve(action, fc)

    scene = bpy.context.scene
    start, end = 1, 32
    # glTF-imported bones are QUATERNION; author in XYZ euler so the swing
    # keyframes survive export (euler keys on quaternion bones are dropped).
    for name in LEGS + LOWERS + ("horse_neck",):
        pb = rig.pose.bones.get(name)
        if pb:
            pb.rotation_mode = "XYZ"
    for frame in range(start, end + 1):
        scene.frame_set(frame)
        t = (frame - start) / PERIOD * 2.0 * math.pi
        for name in LEGS:
            pb = rig.pose.bones[name]
            phase = PHASE[name]
            pb.rotation_euler.x = SWING * math.sin(t + phase)
            pb.keyframe_insert("rotation_euler", index=0, frame=frame)
        for name in LOWERS:
            upper = name.replace("_l", "_u")
            pb = rig.pose.bones[upper]
            low = rig.pose.bones[name]
            # Fold the lower leg while its upper leg swings forward through the air.
            forward = math.cos(t + PHASE[upper])
            low.rotation_euler.x = FOLD * max(0.0, forward) * (1.0 if name in FRONT else 0.7)
            low.keyframe_insert("rotation_euler", index=0, frame=frame)
        body = rig.pose.bones.get("horse_body")
        if body:
            body.location.z = BOB * math.sin(2.0 * t)
            body.keyframe_insert("location", index=2, frame=frame)
        neck = rig.pose.bones.get("horse_neck")
        if neck:
            neck.rotation_euler.x = 0.06 * math.sin(t + 0.6)
            neck.keyframe_insert("rotation_euler", index=0, frame=frame)

    # Loopable stride: linear interpolation keeps the cycle even.
    for fc in all_fcurves(action):
        if any(f'pose.bones["{name}"]' in fc.data_path for name in owned):
            for kp in fc.keyframe_points:
                kp.interpolation = "LINEAR"
    return True


def process(source: Path, dest_root: Path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(source))
    rig = next((o for o in bpy.context.scene.objects if o.type == "ARMATURE"), None)
    if rig is None or not author_gait(rig):
        print(f"SKIP {source.stem}: no horse leg bones")
        return False
    out_dir = dest_root / source.stem
    out_dir.mkdir(parents=True, exist_ok=True)
    out = out_dir / f"{source.stem}.glb"
    bpy.ops.export_scene.gltf(filepath=str(out), export_format="GLB",
                              export_animations=True, export_nla_strips=True)
    print(f"GAIT {source.stem}: -> {out}")
    return True


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:]
    src_root, dst_root = Path(args[0]), Path(args[1])
    units = args[2:] or sorted(p.parent.name for p in src_root.glob("*/*.glb"))
    done = 0
    for unit in units:
        if process(src_root / unit / f"{unit}.glb", dst_root):
            done += 1
    print(f"AUTHOR_DONE {done}/{len(units)} rigs gaited")
