"""Bake the unit glTF rigs into instancing-ready battle poses."""
import math
import os
from pathlib import Path
import struct
import sys

import bpy

UNITS = ("legionary", "triarii", "velites", "centurion", "militia")
# Walk pose density is overridable for the gaited cavalry re-bake (AW_WALK_POSES=16);
# every other unit keeps the long-standing 8-pose sampling.
WALK_POSES = int(os.environ.get("AW_WALK_POSES", "8"))
POSES = (("idle", 4), ("walk", WALK_POSES), ("attack", 6))
# 1800 left ~4% of each silhouette as culled back faces on the armored units; 3000 keeps the
# silhouette within ~1% of the source rig while staying near 1.4M triangles for a full battle.
TRIANGLE_TARGET = 3000
# Remade rigs are authored at their final budget (see build_legionary_hd.py) and must keep their
# authored detail instead of being collapsed down to the shared low-poly target.
TRIANGLE_TARGETS = {
    "legionary": 8000,
    "hoplite": 4999,
    "spartan_royal_guard": 4999,
    "peltast": 4999,
    "companion_cavalry": 4999,
    "thessalian_cavalry": 4999,
    "greek_heavy_cavalry": 4999,
    "greek_archers": 4999,
    "strategos": 4999,
    "parthian_horse_archer": 4999,
    "parthian_cataphract": 4999,
    "parthian_noble_cavalry": 4999,
    "median_spearmen": 4999,
    "eastern_hillman": 4999,
    "parthian_foot_archers": 4999,
    "surena": 4999,
    "epirote_phalangite": 4999,
    "molossian_guard": 4999,
    "corinthian_hoplite": 4999,
    "tarentine_cavalry": 4999,
    "molossian_cavalry": 4999,
    "cretan_archers": 4999,
    "acarnanian_javelinmen": 4999,
    "war_elephant": 4999,
    "pyrrhus": 4999,
    "torsion_ballista": 4999,
    "seleucid_phalangite": 4999,
    "silver_shield": 6499,
    "principes": 14999,
    "gallic_spearmen": 4999,
    "antiochian_hoplite": 4999,
    "seleucid_cataphract": 4999,
    "companion_lancer": 4999,
    "cretan_bowmen": 4999,
    "javelin_skirmisher": 4999,
    "camel_archer": 4999,
    "scythed_chariot": 4999,
    "antiochus": 4999,
    "seleucid_ballista": 4999,
    "libyan_spearmen": 6499,
    "sacred_band": 6499,
    "numidian_cavalry": 6499,
    "carthaginian_cavalry": 6499,
    "phoenician_archers": 6499,
    "balearic_slingers": 6499,
    "iberian_swordsmen": 6499,
    "hannibal": 6499,
    "ptolemaic_phalangite": 6499,
    "machimoi": 6499,
    "galatian_mercenary": 6499,
    "ptolemaic_companion_cavalry": 6499,
    "egyptian_archers": 6499,
    "egyptian_slingers": 6499,
    "african_elephant": 6499,
    "ptolemy": 6499,
}


def pose_mesh(body, rig, clip, progress):
    # The glTF importer leaves the last exported clip as the active action, and an active action
    # overrides the NLA stack: without clearing it every pose is sampled from "attack".
    rig.animation_data.action = None
    for track in rig.animation_data.nla_tracks:
        track.mute = track.name != clip
        if not track.mute:
            strip = track.strips[0]
            frame = strip.frame_start + progress * (strip.frame_end - strip.frame_start)
    bpy.context.scene.frame_set(math.floor(frame), subframe=frame % 1)
    bpy.context.view_layer.update()
    evaluated = body.evaluated_get(bpy.context.evaluated_depsgraph_get())
    copied = evaluated.to_mesh()
    copied.calc_loop_triangles()
    return evaluated, copied


def material_color(material):
    node = next(node for node in material.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    rgb = node.inputs["Base Color"].default_value[:3]
    team = "red" in material.name.lower() or "cloth" in material.name.lower()
    return tuple(round(max(0, min(1, value)) * 255) for value in rgb) + (255 if team else 0,)


def bake(source, output):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(source))
    rig = next(obj for obj in bpy.context.scene.objects if obj.type == "ARMATURE")
    body = next(obj for obj in bpy.context.scene.objects
                if obj.type == "MESH" and any(mod.type == "ARMATURE" for mod in obj.modifiers))
    matrix = body.matrix_world.copy()
    normal_transform = matrix.to_3x3().inverted().transposed()
    colors = [material_color(slot.material) for slot in body.material_slots]
    evaluated, rest = pose_mesh(body, rig, "idle", 0)
    floor = min((matrix @ v.co).z for v in rest.vertices)
    evaluated.to_mesh_clear()

    bpy.context.view_layer.objects.active = body
    # Decimate once in bind pose so every subsequent frame has the same silhouette and topology.
    body.data.calc_loop_triangles()
    target = TRIANGLE_TARGETS.get(source.stem, TRIANGLE_TARGET)
    if len(body.data.loop_triangles) > target:
        decimate = body.modifiers.new("Battle mesh", "DECIMATE")
        decimate.ratio = target / len(body.data.loop_triangles)
        decimate.use_collapse_triangulate = True
        bpy.ops.object.modifier_move_up(modifier=decimate.name)
        bpy.ops.object.modifier_apply(modifier=decimate.name)

    with output.open("wb") as target:
        target.write(struct.pack("<4s3B", b"AWM1", *(count for _, count in POSES)))
        total = 0
        for clip, count in POSES:
            for index in range(count):
                # idle and walk are loops, so the last sample must not repeat the first; attack
                # starts and ends on its guard pose and is sampled end to end.
                progress = index / count if clip in ("idle", "walk") else index / max(1, count - 1)
                evaluated, mesh = pose_mesh(body, rig, clip, progress)
                vertices = {}
                triangles = []
                for triangle in mesh.loop_triangles:
                    rgba = colors[mesh.polygons[triangle.polygon_index].material_index]
                    for loop in triangle.loops:
                        vid = mesh.loops[loop].vertex_index
                        normal = (normal_transform @ mesh.corner_normals[loop].vector).normalized()
                        key = (vid, rgba, tuple(round(value, 4) for value in normal))
                        if key not in vertices:
                            pos = matrix @ mesh.vertices[vid].co
                            vertices[key] = (len(vertices), struct.pack(
                                "<6f4B", pos.x, pos.z - floor, -pos.y,
                                normal.x, normal.z, -normal.y, *rgba))
                        triangles.append(vertices[key][0])
                target.write(struct.pack("<HI", len(vertices), len(triangles)))
                target.write(b"".join(encoded for _, encoded in vertices.values()))
                target.write(struct.pack(f"<{len(triangles)}H", *triangles))
                total = len(triangles) // 3
                evaluated.to_mesh_clear()
        print(f"{source.stem}: {total} triangles per pose, {output.stat().st_size} bytes", flush=True)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:]
    source_root, output_root = Path(args[0]), Path(args[1])
    # With no explicit list, bake every <source_root>/<unit>/<unit>.glb rig.
    units = args[2:] or sorted(rig.parent.name for rig in source_root.glob("*/*.glb"))
    output_root.mkdir(parents=True, exist_ok=True)
    for unit in units:
        bake(source_root / unit / f"{unit}.glb", output_root / f"{unit}.bytes")
