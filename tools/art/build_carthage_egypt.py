"""Build detailed (<6,500 triangle) Carthage (8) and Ptolemaic Egypt (8) unit rigs.

Reuses HDBuilder, build_greek_parthian.py, and build_epirote_seleucid.py, adding Punic
conical helmets, Egyptian nemes/klaft headcloths, Egyptian arched shields, Galatian oval
shields, braided slings, and a bespoke African War Elephant with larger flaring ears.

Usage:
  blender -b --python tools/art/build_carthage_egypt.py -- <out_dir> [unit ...]
"""
import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import bmesh  # noqa: E402
import bpy  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

import build_epirote_seleucid as es  # noqa: E402
import build_greek_parthian as gp  # noqa: E402
import generate_units as gu  # noqa: E402
import hd_builder  # noqa: E402

PI = math.pi
MAX_TRIS = 6499

gu.PALETTE.update({
    "african_elephant": (0.34, 0.31, 0.28),
    "african_dark": (0.22, 0.20, 0.18),
    "nemes_gold": (0.78, 0.62, 0.24),
})

CARTHAGE_UNITS = {
    "libyan_spearmen": dict(
        faction="carthage", archetype="human", helmet="punic", cuirass="scale_bronze",
        shield="hoplon", weapon="spear", legs="bare_greaves", skirt="pteruges",
        hair="hair_dark", scabbard=True,
    ),
    "sacred_band": dict(
        faction="carthage", archetype="human", helmet="punic_crest", cuirass="muscle_bronze",
        shield="hoplon_gold", weapon="spear", legs="bare_greaves_gold", skirt="pteruges",
        cloak="white", hair="hair_dark", scabbard=True,
    ),
    "numidian_cavalry": dict(
        faction="carthage", archetype="mounted", mounted=True, helmet="headband",
        cuirass="tunic_belted", shield="buckler", weapon="javelin", legs="bare",
        skirt="tunic", horse="horse_dun", horse_armor="none", hair="hair_dark",
        skin="skin_dark",
    ),
    "carthaginian_cavalry": dict(
        faction="carthage", archetype="mounted", mounted=True, helmet="punic",
        cuirass="scale_iron", shield="round_bronze", weapon="lance", legs="bare_greaves",
        skirt="pteruges", cloak="white", horse="horse_dark", horse_armor="half",
        hair="hair_dark",
    ),
    "phoenician_archers": dict(
        faction="carthage", archetype="human", helmet="punic", cuirass="linen_jerkin",
        shield="none", weapon="recurve_bow", legs="bare", skirt="tunic",
        hair="hair_dark", quiver=True,
    ),
    "balearic_slingers": dict(
        faction="carthage", archetype="human", helmet="headband", cuirass="tunic_belted",
        shield="none", weapon="sling", legs="bare", skirt="tunic",
        hair="hair_dark",
    ),
    "iberian_swordsmen": dict(
        faction="carthage", archetype="human", helmet="pilos_leather", cuirass="linen_jerkin",
        shield="buckler", weapon="kopis", legs="bare", skirt="tunic",
        hair="hair_dark",
    ),
    "hannibal": dict(
        faction="carthage", archetype="human", helmet="punic_royal", cuirass="muscle_gold",
        shield="hoplon_gold", weapon="kopis", legs="bare_greaves_gold", skirt="pteruges",
        cloak="cloth_bright", hair="hair_dark", beard="hair_dark", general=True,
    ),
}

EGYPT_UNITS = {
    "ptolemaic_phalangite": dict(
        faction="egypt", archetype="human", helmet="phrygian", cuirass="linothorax",
        shield="pelte_gold", weapon="sarissa", legs="bare_greaves", skirt="pteruges",
        hair="hair_dark", scabbard=True,
    ),
    "machimoi": dict(
        faction="egypt", archetype="human", helmet="nemes", cuirass="linen_jerkin",
        shield="egyptian_shield", weapon="spear", legs="bare", skirt="tunic",
        hair="hair_dark", skin="skin_dark",
    ),
    "galatian_mercenary": dict(
        faction="egypt", archetype="human", helmet="galatian_hair", cuirass="tunic_belted",
        shield="celtic_oval", weapon="long_sword", legs="trousers", skirt="tunic",
        hair="hair_blond", beard="hair_blond",
    ),
    "ptolemaic_companion_cavalry": dict(
        faction="egypt", archetype="mounted", mounted=True, helmet="boeotian_plume",
        cuirass="muscle_bronze", shield="round_bronze", weapon="lance", legs="bare_greaves",
        skirt="pteruges", cloak="cloth_bright", horse="horse_bay", horse_armor="half",
        hair="hair_dark",
    ),
    "egyptian_archers": dict(
        faction="egypt", archetype="human", helmet="nemes", cuirass="tunic_belted",
        shield="none", weapon="recurve_bow", legs="bare", skirt="tunic",
        hair="hair_dark", skin="skin_dark", quiver=True,
    ),
    "egyptian_slingers": dict(
        faction="egypt", archetype="human", helmet="nemes", cuirass="tunic_belted",
        shield="none", weapon="sling", legs="bare", skirt="tunic",
        hair="hair_dark", skin="skin_dark",
    ),
    "african_elephant": dict(
        faction="egypt", archetype="african_elephant",
    ),
    "ptolemy": dict(
        faction="egypt", archetype="human", helmet="ptolemy_royal", cuirass="muscle_gold",
        shield="hoplon_gold", weapon="spear", legs="bare_greaves_gold", skirt="pteruges",
        cloak="cloth_bright", hair="hair_dark", beard="hair_dark", general=True,
    ),
}

ALL_UNITS = {**CARTHAGE_UNITS, **EGYPT_UNITS}


# --------------------------------------------------------------------------------------------
# Punic, Egyptian & Galatian Headgear / Shields / Weapons
# --------------------------------------------------------------------------------------------

def build_custom_head(b, joints, spec):
    helmet = spec.get("helmet", "none")
    if helmet in ("phrygian", "boeotian_plume", "pilos_leather"):
        es.build_hellenistic_head(b, joints, spec)
        return

    gp.build_head_and_helmet(b, joints, dict(spec, helmet="none"))
    mounted = spec.get("mounted", False)
    seg = 12 if mounted else 14
    neck = Vector(joints["head"])
    c = neck + Vector((0, -0.006, 0.15))

    if helmet in ("punic", "punic_crest", "punic_royal"):
        h_mat = "gold" if helmet == "punic_royal" else "bronze_bright"
        b.loft("helmet", [
            (c + Vector((0, 0, 0.015)), 0.106, 0.120),
            (c + Vector((0, 0, 0.095)), 0.092, 0.104),
            (c + Vector((0, 0, 0.180)), 0.048, 0.054),
            (c + Vector((0, 0, 0.230)), 0.0, 0.0),
        ], h_mat, "head", seg=seg, tip1=True)
        b.loft("brim", [
            (c + Vector((0, 0, 0.006)), 0.122, 0.136),
            (c + Vector((0, 0, 0.032)), 0.108, 0.122),
        ], "gold" if helmet != "punic" else "bronze_dark", "head", seg=seg)
        for sign in (-1, 1):
            spans = ([(0.015, -0.34 * PI, 0.08 * PI), (-0.085, -0.24 * PI, -0.02 * PI)]
                     if sign > 0 else
                     [(0.015, 0.92 * PI, 1.34 * PI), (-0.085, 1.02 * PI, 1.24 * PI)])
            gp.arc_rows(b, "cheek", c, [(z, 0.104, 0.118, p0, p1) for z, p0, p1 in spans],
                        h_mat, "head", seg=4)
        if helmet in ("punic_crest", "punic_royal"):
            plume_mat = "cloth_bright" if helmet == "punic_royal" else "white"
            b.tube("plume", c + Vector((0, 0, 0.225)), c + Vector((0, 0.14, 0.28)),
                   0.030, 0.018, plume_mat, "head", seg=6)
            b.tube("plume", c + Vector((0, 0.14, 0.28)), c + Vector((0, 0.22, 0.10)),
                   0.022, 0.008, plume_mat, "head", seg=6)

    elif helmet == "headband":
        b.loft("hair", [
            (c + Vector((0, 0.01, 0.03)), 0.095, 0.108),
            (c + Vector((0, 0.01, 0.11)), 0.085, 0.096),
            (c + Vector((0, 0.01, 0.145)), 0.0, 0.0),
        ], spec.get("hair", "hair_dark"), "head", seg=12, tip1=True)
        b.loft("headband", [
            (c + Vector((0, 0, 0.028)), 0.100, 0.114),
            (c + Vector((0, 0, 0.062)), 0.098, 0.112),
        ], "cloth_bright", "head", seg=12)

    elif helmet == "nemes":
        # Egyptian linen nemes / klaft headcloth with twin shoulder lappets & gold brow band
        b.loft("nemes", [
            (c + Vector((0, 0.01, 0.02)), 0.105, 0.118),
            (c + Vector((0, 0.02, 0.10)), 0.100, 0.112),
            (c + Vector((0, 0.01, 0.15)), 0.055, 0.064),
            (c + Vector((0, 0.01, 0.165)), 0.0, 0.0),
        ], "linen", "head", seg=seg, tip1=True)
        b.loft("nemes_band", [
            (c + Vector((0, 0, 0.025)), 0.110, 0.122),
            (c + Vector((0, 0, 0.055)), 0.108, 0.120),
        ], "cloth_bright", "head", seg=seg)
        for sign in (-1, 1):
            b.box("nemes_lappet", c + Vector((sign * 0.105, 0.005, -0.065)),
                  (0.036, 0.095, 0.175), "linen", "head")
        gp.arc_rows(b, "nemes_back", c, [
            (0.02, 0.106, 0.120, 0.10 * PI, 0.90 * PI),
            (-0.11, 0.116, 0.132, 0.15 * PI, 0.85 * PI),
        ], "linen", "head", seg=8)

    elif helmet == "galatian_hair":
        h_mat = spec.get("hair", "hair_blond")
        b.loft("hair", [
            (c + Vector((0, 0.01, 0.02)), 0.102, 0.114),
            (c + Vector((0, 0.02, 0.11)), 0.105, 0.118),
            (c + Vector((0, 0.03, 0.18)), 0.068, 0.075),
            (c + Vector((0, 0.04, 0.21)), 0.0, 0.0),
        ], h_mat, "head", seg=12, tip1=True)
        # Lime-spiked Celtic hair tufts
        for dx, dy, dz in ((-0.05, 0.02, 0.22), (0.0, 0.04, 0.25), (0.05, 0.02, 0.22)):
            b.tube("spike", c + Vector((dx * 0.7, dy, 0.14)), c + Vector((dx, dy + 0.05, dz)),
                   0.024, 0.006, h_mat, "head", seg=5)

    elif helmet == "ptolemy_royal":
        es.build_hellenistic_head(b, joints, dict(spec, helmet="attic_royal"))
        # Golden uraeus cobra crest on the front brow
        b.tube("uraeus", c + Vector((0, -0.125, 0.04)), c + Vector((0, -0.148, 0.11)),
               0.014, 0.018, "nemes_gold", "head", seg=6)


def build_custom_shield(b, joints, spec):
    shield = spec.get("shield", "none")
    hand_l = Vector(joints["hand.L"])
    c = hand_l + Vector((0.09, -0.10, 0.16))
    if shield == "egyptian_shield":
        # Arched-top Egyptian wooden/hide shield with bronze boss
        b.loft("eg_shield", [
            (c + Vector((0, -0.04, 0)), 0.0, 0.0),
            (c + Vector((0, -0.02, 0)), 0.28, 0.44),
            (c + Vector((0, 0.02, 0)), 0.30, 0.46),
            (c + Vector((0, 0.03, 0)), 0.0, 0.0),
        ], "wicker", "hand.L", seg=12, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))),
            tip0=True, tip1=True)
        b.loft("eg_rim", [
            (c + Vector((0, -0.02, 0)), 0.29, 0.45),
            (c + Vector((0, 0.025, 0)), 0.31, 0.47),
        ], "cloth_bright", "hand.L", seg=12, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))))
        b.sphere("eg_boss", c + Vector((0, -0.055, 0.05)), 0.075, "gold", "hand.L",
                 seg=8, rings=4, squash=(1.0, 0.5, 1.0))
    elif shield == "celtic_oval":
        # Tall Galatian oval shield with vertical wooden spine & iron umbo boss
        b.loft("celt_shield", [
            (c + Vector((0, -0.05, 0)), 0.0, 0.0),
            (c + Vector((0, -0.02, 0)), 0.30, 0.54),
            (c + Vector((0, 0.02, 0)), 0.32, 0.56),
            (c + Vector((0, 0.03, 0)), 0.0, 0.0),
        ], "cloth_bright", "hand.L", seg=14, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))),
            tip0=True, tip1=True)
        b.box("celt_spine", c + Vector((0, -0.052, 0)), (0.055, 0.035, 0.96), "wood", "hand.L")
        b.sphere("celt_boss", c + Vector((0, -0.068, 0)), 0.095, "iron", "hand.L",
                 seg=8, rings=4, squash=(0.9, 0.55, 1.1))
    else:
        es_sh = shield
        if es_sh == "pelte_gold":
            gp.build_round_shield(b, c, 0.36, "cloth_bright", "gold", "gold", "hand.L", seg=14, dish=0.06)
        else:
            gp.build_shield(b, joints, spec)


def build_custom_weapon(b, joints, spec):
    weapon = spec.get("weapon", "spear")
    hand_r = Vector(joints["hand.R"])
    hips = Vector(joints["hips"])
    if weapon == "sling":
        # Braided leather sling + hip stone pouch
        p0 = hand_r + Vector((0, -0.02, 0.0))
        p1 = hand_r + Vector((0.02, -0.10, -0.44))
        b.tube("sling_cord", p0, p1, 0.008, 0.008, "leather_light", "hand.R", seg=4)
        b.tube("sling_cord", p0 + Vector((0.02, 0, 0)), p1 + Vector((0.02, 0, 0)),
               0.008, 0.008, "leather_light", "hand.R", seg=4)
        b.sphere("sling_pouch", p1 + Vector((0.01, 0, -0.02)), 0.035, "leather_dark", "hand.R",
                 seg=6, rings=3)
        b.sphere("stone_bag", hips + Vector((0.20, -0.06, -0.08)), 0.085, "leather", "hips",
                 seg=8, rings=4, squash=(0.7, 0.9, 1.1))
    elif weapon == "long_sword":
        b.tube("grip", hand_r + Vector((0, 0, -0.08)), hand_r + Vector((0, 0, 0.10)),
               0.020, 0.020, "leather_dark", "hand.R", seg=6)
        b.box("guard", hand_r + Vector((0, 0, 0.11)), (0.045, 0.16, 0.026), "iron", "hand.R")
        b.sphere("pommel", hand_r + Vector((0, 0, -0.095)), 0.028, "bronze", "hand.R", seg=6, rings=3)
        b.loft("blade", [
            (hand_r + Vector((0, 0, 0.12)), 0.012, 0.038),
            (hand_r + Vector((0, 0, 0.68)), 0.010, 0.034),
            (hand_r + Vector((0, 0, 0.88)), 0.0, 0.0),
        ], "steel", "hand.R", seg=6, tip1=True)
    elif weapon == "sarissa":
        p0 = hand_r + Vector((0, 0.03, -0.95))
        p1 = hand_r + Vector((0, -0.05, 2.25))
        b.tube("sarissa_shaft", p0, p1, 0.020, 0.017, "wood", "hand.R", seg=6)
        b.loft("sarissa_head", [
            (p1, 0.022, 0.022),
            (p1 + Vector((0, 0, 0.08)), 0.036, 0.014),
            (p1 + Vector((0, 0, 0.36)), 0.0, 0.0),
        ], "steel", "hand.R", seg=6, tip1=True)
        b.loft("sarissa_butt", [
            (p0, 0.022, 0.022),
            (p0 + Vector((0, 0, -0.16)), 0.0, 0.0),
        ], "bronze", "hand.R", seg=6, tip1=True)
        b.tube("sarissa_band", p1 + Vector((0, 0, -0.16)), p1 + Vector((0, 0, -0.04)),
               0.024, 0.024, "gold", "hand.R", seg=6)
    else:
        gp.build_weapon(b, joints, spec)


def build_african_elephant(b, joints):
    # Reuses the sculpted war elephant with larger flaring African ears & Ptolemaic gold howdah
    es.build_war_elephant(b, joints)
    head = Vector(joints["el_head"])
    for sign in (-1, 1):
        b.sphere("af_ear_flare", head + Vector((sign * 0.58, 0.10, 0.12)), 0.44,
                 "african_dark", "el_head", seg=8, rings=4, squash=(0.18, 0.95, 1.25))


# --------------------------------------------------------------------------------------------
# Scene Assembly & Export
# --------------------------------------------------------------------------------------------

def build_unit(unit, spec):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    builder = hd_builder.HDBuilder()
    archetype = spec["archetype"]

    if archetype == "african_elephant":
        all_joints = es.elephant_joints()
        parents = dict(es.ELEPHANT_PARENTS)
        build_african_elephant(builder, all_joints)
    else:
        mounted = spec.get("mounted", False)
        joints = gu.mounted_joints() if mounted else gu.infantry_joints()
        gp.build_legs(builder, joints, spec)
        gp.build_torso_and_armor(builder, joints, spec)
        gp.build_arms(builder, joints, spec)
        build_custom_head(builder, joints, spec)
        build_custom_shield(builder, joints, spec)
        build_custom_weapon(builder, joints, spec)
        all_joints = dict(joints)
        parents = dict(gu.HUMAN_PARENTS)
        if mounted:
            horse = gu.horse_joints()
            gp.build_horse(builder, horse, spec)
            all_joints.update(horse)
            parents.update(gu.HORSE_PARENTS)
            parents["hips"] = "horse_body"

    mesh = bpy.data.meshes.new(unit)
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

    body = bpy.data.objects.new(unit, mesh)
    bpy.context.scene.collection.objects.link(body)

    armature = bpy.data.armatures.new(f"{unit}_rig")
    rig = bpy.data.objects.new(f"{unit}_rig", armature)
    bpy.context.scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    for name, head in all_joints.items():
        bone = armature.edit_bones.new(name)
        bone.head = Vector(head)
        bone.tail = Vector(head) + Vector((0, 0, 0.12))
        bone.roll = 0.0
    for name, parent in parents.items():
        if name in armature.edit_bones and parent in armature.edit_bones:
            armature.edit_bones[name].parent = armature.edit_bones[parent]
    bpy.ops.object.mode_set(mode="OBJECT")

    groups = {}
    for index, bone in enumerate(builder.weights):
        groups.setdefault(bone, []).append(index)
    for bone, indices in groups.items():
        body.vertex_groups.new(name=bone).add(indices, 1.0, "REPLACE")
    body.parent = rig
    body.modifiers.new("Armature", "ARMATURE").object = rig

    body.data.calc_loop_triangles()
    tris = len(body.data.loop_triangles)
    assert tris <= MAX_TRIS, f"{unit} exceeded poly budget: {tris} > {MAX_TRIS}"

    if archetype == "african_elephant":
        es.animate_custom(rig, es.elephant_pose)
    else:
        w = spec.get("weapon", "spear")
        mapped_w = "spear" if w == "sarissa" else w
        gu.animate(rig, gp.anim_spec(dict(spec, weapon=mapped_w)))

    return body, rig, tris


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    out_dir = Path(args[0])
    selected = args[1:] or list(ALL_UNITS)
    for unit in selected:
        spec = ALL_UNITS[unit]
        body, rig, tris = build_unit(unit, spec)
        path = gu.export(unit, out_dir / unit)
        print(f"UNIT {unit:28s} tris={tris:4d} verts={len(body.data.vertices):4d} "
              f"bones={len(rig.data.bones):2d} mats={len(body.data.materials):2d} -> {path}",
              flush=True)


if __name__ == "__main__":
    main()
