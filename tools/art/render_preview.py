"""Render preview images of a unit rig (rest pose or a sampled clip frame).

Usage:
  blender -b --python tools/art/render_preview.py -- <rig.glb> <out_dir> [clip] [progress]
"""
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

VIEWS = {"front": ((0, -1, 0.05), (0.05, 0.0, 0.98), 5.2),
         "back": ((0, 1, 0.05), (0.05, 0.0, 0.98), 5.2),
         "left": ((1, 0, 0.05), (0.05, 0.0, 0.98), 5.2),
         "right": ((-1, 0, 0.05), (0.05, 0.0, 0.98), 5.2),
         "three_quarter": ((0.72, -0.69, 0.18), (0.05, 0.0, 0.98), 5.2)}
DETAIL = {"detail_head": ((0.55, -0.83, 0.05), (0.0, 0.0, 1.50), 1.9),
          "detail_feet": ((0.6, -0.8, 0.35), (0.0, -0.05, 0.14), 1.5),
          "detail_shield": ((0.3, -0.95, 0.05), (0.30, -0.15, 1.10), 2.6)}
# Rome's FactionColor (Assets/Data/ArmyPresets.cs); pass another faction's colour as argv[5].
TEAM = (0.78, 0.16, 0.16)


def apply_team_tint(team):
    """Mirror InstancedSoldier.shader: team materials blend 55% toward team * 0.68."""
    for material in bpy.data.materials:
        name = material.name.lower()
        if not material.use_nodes or ("red" not in name and "cloth" not in name):
            continue
        node = next(n for n in material.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        base = node.inputs["Base Color"].default_value
        node.inputs["Base Color"].default_value = tuple(
            base[i] * 0.45 + team[i] * 0.68 * 0.55 for i in range(3)) + (1.0,)


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    source, out_dir = Path(args[0]), Path(args[1])
    clip = args[2] if len(args) > 2 and args[2] != "-" else None
    progress = float(args[3]) if len(args) > 3 else 0.0
    out_dir.mkdir(parents=True, exist_ok=True)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(source))
    rig = next(obj for obj in bpy.context.scene.objects if obj.type == "ARMATURE")
    apply_team_tint(tuple(float(v) for v in args[5].split(",")) if len(args) > 5 else TEAM)
    if clip:
        rig.animation_data.action = None
        for track in rig.animation_data.nla_tracks:
            track.mute = track.name != clip
            if not track.mute:
                strip = track.strips[0]
                frame = strip.frame_start + progress * (strip.frame_end - strip.frame_start)
        bpy.context.scene.frame_set(math.floor(frame), subframe=frame % 1)

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "MATERIAL"
    scene.display.shading.show_cavity = True
    scene.display.shading.show_shadows = False
    scene.render.resolution_x, scene.render.resolution_y = 760, 1000
    scene.render.film_transparent = False
    world = bpy.data.worlds.new("Preview")
    world.color = (0.16, 0.17, 0.19)
    scene.world = world

    camera_data = bpy.data.cameras.new("Preview")
    camera_data.lens = 60
    camera = bpy.data.objects.new("Preview", camera_data)
    scene.collection.objects.link(camera)
    scene.camera = camera
    suffix = f"_{clip}_{int(progress * 100):02d}" if clip else ""
    views = dict(DETAIL) if args[4:] == ["detail"] else dict(VIEWS)
    for name, (direction, target, distance) in views.items():
        target = Vector(target)
        camera.location = target + Vector(direction).normalized() * distance
        camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(out_dir / f"{source.stem}_{name}{suffix}.png")
        bpy.ops.render.render(write_still=True)
        print(f"RENDERED {scene.render.filepath}", flush=True)


if __name__ == "__main__":
    main()
