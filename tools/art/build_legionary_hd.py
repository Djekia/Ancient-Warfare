"""Build the high-detail legionary rig: same skeleton and clips as generate_units.py, new geometry.

Usage:
  blender -b --python tools/art/build_legionary_hd.py -- <out_dir>
"""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import bmesh  # noqa: E402
import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

import generate_units as gu  # noqa: E402
import hd_armor  # noqa: E402
import hd_body  # noqa: E402
import hd_builder  # noqa: E402
import hd_head  # noqa: E402
import hd_weapons  # noqa: E402

UNIT = "legionary"
# The bake treats any material whose name contains "cloth" or "red" as team-tinted.
gu.PALETTE.update({
    "leather_dark": (0.20, 0.12, 0.06),
    # Saturated on purpose: InstancedSoldier.shader blends team materials only 55% toward the team
    # colour, so a neutral base washes out to muddy pink instead of Roman red.
    "roman_red": (0.73, 0.09, 0.045),
})


def build_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    builder = hd_builder.HDBuilder()
    joints = gu.infantry_joints()
    hd_body.legs(builder, joints)
    hd_body.torso(builder, joints)
    hd_body.arms(builder, joints)
    centre = hd_head.head(builder, joints)
    hd_head.helmet(builder, centre)
    hd_head.scarf(builder, joints)
    hd_armor.segmentata(builder, joints)
    hd_armor.belt(builder, joints)
    hd_weapons.scutum(builder, joints)
    hd_weapons.gladius(builder, joints)
    hd_weapons.pugio(builder, joints)
    hd_weapons.pilum(builder, joints)

    mesh = bpy.data.meshes.new(UNIT)
    mesh.from_pydata(builder.verts, [], builder.faces)
    mesh.update()
    names = sorted(set(builder.face_mats))
    materials = gu.make_materials(names)
    for name in names:
        mesh.materials.append(materials[name])
    index_of = {name: i for i, name in enumerate(names)}
    for polygon, mat, smooth in zip(mesh.polygons, builder.face_mats, builder.face_smooth):
        polygon.material_index = index_of[mat]
        polygon.use_smooth = smooth
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()

    body = bpy.data.objects.new(UNIT, mesh)
    bpy.context.scene.collection.objects.link(body)

    armature = bpy.data.armatures.new(f"{UNIT}_rig")
    rig = bpy.data.objects.new(f"{UNIT}_rig", armature)
    bpy.context.scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    for name, head in joints.items():
        bone = armature.edit_bones.new(name)
        bone.head = Vector(head)
        bone.tail = Vector(head) + Vector((0, 0, 0.12))
        bone.roll = 0.0
    for name, parent in gu.HUMAN_PARENTS.items():
        armature.edit_bones[name].parent = armature.edit_bones[parent]
    bpy.ops.object.mode_set(mode="OBJECT")

    groups = {}
    for index, bone in enumerate(builder.weights):
        groups.setdefault(bone, []).append(index)
    for bone, indices in groups.items():
        body.vertex_groups.new(name=bone).add(indices, 1.0, "REPLACE")
    body.parent = rig
    body.modifiers.new("Armature", "ARMATURE").object = rig
    return body, rig, builder


def main():
    out_dir = Path(sys.argv[sys.argv.index("--") + 1])
    body, rig, builder = build_scene()
    gu.animate(rig, gu.UNITS[UNIT])
    path = gu.export(UNIT, out_dir / UNIT)
    body.data.calc_loop_triangles()
    xs = [v.co.x for v in body.data.vertices]
    ys = [v.co.y for v in body.data.vertices]
    zs = [v.co.z for v in body.data.vertices]
    print(f"UNIT {UNIT} tris={len(body.data.loop_triangles)} verts={len(body.data.vertices)} "
          f"bones={len(rig.data.bones)} materials={len(body.data.materials)} -> {path}", flush=True)
    print(f"BOUNDS x[{min(xs):.3f},{max(xs):.3f}] y[{min(ys):.3f},{max(ys):.3f}] "
          f"z[{min(zs):.3f},{max(zs):.3f}]", flush=True)
    print(f"BONES used={len(set(builder.weights))}/{len(gu.HUMAN_BONES)}", flush=True)
    for label, count in sorted(builder.stats.items(), key=lambda item: -item[1]):
        print(f"  {label}: {count}", flush=True)


if __name__ == "__main__":
    main()
