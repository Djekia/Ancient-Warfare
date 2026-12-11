"""Build detailed (<5,000 triangle) Epirote League (10) and Seleucid Empire (11) unit rigs.

Reuses HDBuilder and the anatomical human/horse parts from build_greek_parthian.py, and adds
Hellenistic Phrygian/Attic/horned-Pyrrhus helmets, Silver Shield kits, plus four bespoke
animated rigs: War Elephant (with howdah), Dromedary Camel Archer, Scythed Chariot, and
Hellenistic Torsion Ballista with crew.

Usage:
  blender -b --python tools/art/build_epirote_seleucid.py -- <out_dir> [unit ...]
"""
import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import bmesh  # noqa: E402
import bpy  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

import build_greek_parthian as gp  # noqa: E402
import generate_units as gu  # noqa: E402
import hd_builder  # noqa: E402

PI = math.pi
MAX_TRIS = 4999

gu.PALETTE.update({
    "silver": (0.80, 0.82, 0.86),
    "silver_dark": (0.58, 0.61, 0.66),
    "elephant_skin": (0.38, 0.36, 0.34),
    "elephant_dark": (0.26, 0.24, 0.23),
    "ivory": (0.90, 0.86, 0.74),
    "camel_coat": (0.66, 0.52, 0.34),
    "camel_dark": (0.46, 0.34, 0.20),
    "rope": (0.64, 0.54, 0.36),
})

# --------------------------------------------------------------------------------------------
# Unit Specifications (10 Epirote + 11 Seleucid = 21 units)
# --------------------------------------------------------------------------------------------

EPIROTE_UNITS = {
    "epirote_phalangite": dict(
        faction="epirote", archetype="human", helmet="phrygian", cuirass="linothorax",
        shield="pelte_macedonian", weapon="sarissa", legs="bare_greaves", skirt="pteruges",
        hair="hair_dark", scabbard=True,
    ),
    "molossian_guard": dict(
        faction="epirote", archetype="human", helmet="phrygian_crest", cuirass="muscle_bronze",
        shield="pelte_gold", weapon="sarissa", legs="bare_greaves_gold", skirt="pteruges",
        cloak="cloth_bright", hair="hair_dark", scabbard=True,
    ),
    "corinthian_hoplite": dict(
        faction="epirote", archetype="human", helmet="corinthian_crest", cuirass="linothorax",
        shield="hoplon", weapon="spear", legs="bare_greaves", skirt="pteruges",
        hair="hair_dark", scabbard=True,
    ),
    "tarentine_cavalry": dict(
        faction="epirote", archetype="mounted", mounted=True, helmet="boeotian",
        cuirass="tunic_belted", shield="round_greek", weapon="javelin", legs="bare",
        skirt="tunic", cloak="cloth", horse="horse_bay", horse_armor="none", hair="hair_dark",
    ),
    "molossian_cavalry": dict(
        faction="epirote", archetype="mounted", mounted=True, helmet="phrygian_crest",
        cuirass="muscle_bronze", shield="round_bronze", weapon="lance", legs="bare_greaves",
        skirt="pteruges", cloak="cloth_bright", horse="horse_dark", horse_armor="half",
        hair="hair_dark",
    ),
    "cretan_archers": dict(
        faction="epirote", archetype="human", helmet="pilos", cuirass="linen_jerkin",
        shield="none", weapon="recurve_bow", legs="bare", skirt="tunic",
        hair="hair_dark", quiver=True,
    ),
    "acarnanian_javelinmen": dict(
        faction="epirote", archetype="human", helmet="pilos_leather", cuirass="tunic_belted",
        shield="pelta", weapon="javelin", legs="bare", skirt="tunic",
        hair="hair_dark", spare_javelins=True,
    ),
    "war_elephant": dict(
        faction="epirote", archetype="elephant",
    ),
    "pyrrhus": dict(
        faction="epirote", archetype="human", helmet="pyrrhus_horned", cuirass="muscle_gold",
        shield="hoplon_gold", weapon="spear", legs="bare_greaves_gold", skirt="pteruges",
        cloak="cloth_bright", hair="hair_dark", beard="hair_dark", general=True,
    ),
    "torsion_ballista": dict(
        faction="epirote", archetype="ballista", trim_mat="bronze_bright",
    ),
}

SELEUCID_UNITS = {
    "seleucid_phalangite": dict(
        faction="seleucid", archetype="human", helmet="phrygian", cuirass="linothorax",
        shield="pelte_seleucid", weapon="sarissa", legs="bare_greaves", skirt="pteruges",
        hair="hair_dark", scabbard=True,
    ),
    "silver_shield": dict(
        faction="seleucid", archetype="human", helmet="phrygian_silver", cuirass="muscle_silver",
        shield="silver_shield", weapon="sarissa", legs="bare_greaves_silver", skirt="pteruges",
        cloak="cloth_bright", hair="hair_dark", scabbard=True,
    ),
    "antiochian_hoplite": dict(
        faction="seleucid", archetype="human", helmet="attic_crest", cuirass="scale_bronze",
        shield="hoplon_bronze", weapon="spear", legs="bare_greaves", skirt="pteruges",
        hair="hair_dark", scabbard=True,
    ),
    "seleucid_cataphract": dict(
        faction="seleucid", archetype="mounted", mounted=True, helmet="attic_mask",
        cuirass="cataphract_scale", shield="round_bronze", weapon="kontos",
        legs="armored_trousers", skirt="lamellar_skirt", horse="horse_dark",
        horse_armor="full_cataphract", hair="hair_dark",
    ),
    "companion_lancer": dict(
        faction="seleucid", archetype="mounted", mounted=True, helmet="boeotian_plume",
        cuirass="muscle_bronze", shield="round_bronze", weapon="lance", legs="bare_greaves",
        skirt="pteruges", cloak="cloth_bright", horse="horse_chestnut", horse_armor="half",
        hair="hair_dark",
    ),
    "cretan_bowmen": dict(
        faction="seleucid", archetype="human", helmet="pilos", cuirass="linen_jerkin",
        shield="none", weapon="recurve_bow", legs="bare", skirt="tunic",
        hair="hair_dark", quiver=True,
    ),
    "javelin_skirmisher": dict(
        faction="seleucid", archetype="human", helmet="pilos_leather", cuirass="leather_vest",
        shield="pelta", weapon="javelin", legs="bare", skirt="tunic",
        hair="hair_dark", spare_javelins=True,
    ),
    "camel_archer": dict(
        faction="seleucid", archetype="camel",
    ),
    "scythed_chariot": dict(
        faction="seleucid", archetype="chariot",
    ),
    "antiochus": dict(
        faction="seleucid", archetype="human", helmet="attic_royal", cuirass="muscle_gold",
        shield="hoplon_gold", weapon="spear", legs="bare_greaves_gold", skirt="pteruges",
        cloak="cloth_bright", hair="hair_dark", beard="hair_dark", general=True,
    ),
    "seleucid_ballista": dict(
        faction="seleucid", archetype="ballista", trim_mat="gold",
    ),
}

ALL_UNITS = {**EPIROTE_UNITS, **SELEUCID_UNITS}


# --------------------------------------------------------------------------------------------
# Hellenistic Extensions (Phrygian/Attic/Pyrrhus helmets, Silver Shield, Sarissa)
# --------------------------------------------------------------------------------------------

def build_hellenistic_head(b, joints, spec):
    helmet = spec.get("helmet", "none")
    if helmet in ("corinthian", "corinthian_crest", "boeotian", "boeotian_plume",
                  "pilos", "pilos_leather", "turban"):
        gp.build_head_and_helmet(b, joints, spec)
        return

    # Build base head & face via gp with helmet="none", then add Hellenistic helmet
    base_spec = dict(spec, helmet="none")
    gp.build_head_and_helmet(b, joints, base_spec)
    mounted = spec.get("mounted", False)
    seg = 10 if mounted else 14
    neck = Vector(joints["head"])
    c = neck + Vector((0, -0.006, 0.15))

    if helmet in ("phrygian", "phrygian_crest", "phrygian_silver"):
        h_mat = {"phrygian": "bronze", "phrygian_crest": "bronze_bright",
                 "phrygian_silver": "silver"}[helmet]
        trim = "gold" if helmet != "phrygian" else "bronze_dark"
        # Iconic forward-curving Macedonian Phrygian helmet
        b.loft("helmet", [
            (c + Vector((0, 0.0, 0.015)), 0.106, 0.120),
            (c + Vector((0, -0.005, 0.085)), 0.098, 0.110),
            (c + Vector((0, -0.025, 0.160)), 0.068, 0.076),
            (c + Vector((0, -0.080, 0.220)), 0.036, 0.042),
            (c + Vector((0, -0.115, 0.195)), 0.0, 0.0),
        ], h_mat, "head", seg=seg, tip1=True)
        # Flared brim + cheek guards
        b.loft("brim", [
            (c + Vector((0, 0.0, 0.005)), 0.122, 0.136),
            (c + Vector((0, 0.0, 0.028)), 0.108, 0.122),
        ], trim, "head", seg=seg)
        for sign in (-1, 1):
            spans = ([(0.015, -0.34 * PI, 0.08 * PI), (-0.085, -0.24 * PI, -0.02 * PI)]
                     if sign > 0 else
                     [(0.015, 0.92 * PI, 1.34 * PI), (-0.085, 1.02 * PI, 1.24 * PI)])
            gp.arc_rows(b, "cheek", c, [(z, 0.104, 0.118, p0, p1) for z, p0, p1 in spans],
                        h_mat, "head", seg=4)
        if helmet in ("phrygian_crest", "phrygian_silver"):
            b.tube("plume", c + Vector((0, -0.07, 0.22)), c + Vector((0, 0.12, 0.25)),
                   0.028, 0.018, "cloth_bright", "head", seg=6)
            b.tube("plume", c + Vector((0, 0.12, 0.25)), c + Vector((0, 0.20, 0.08)),
                   0.022, 0.010, "cloth_bright", "head", seg=6)

    elif helmet in ("attic_crest", "attic_royal", "attic_mask", "pyrrhus_horned"):
        h_mat = {"attic_crest": "bronze_bright", "attic_royal": "gold",
                 "attic_mask": "steel", "pyrrhus_horned": "gold"}[helmet]
        b.loft("helmet", [
            (c + Vector((0, 0, 0.020)), 0.106, 0.120),
            (c + Vector((0, 0, 0.085)), 0.102, 0.114),
            (c + Vector((0, 0, 0.145)), 0.060, 0.068),
            (c + Vector((0, 0, 0.168)), 0.0, 0.0),
        ], h_mat, "head", seg=seg, tip1=True)
        # Attic brow diadem / peak
        b.loft("diadem", [
            (c + Vector((0, -0.008, 0.015)), 0.116, 0.130),
            (c + Vector((0, -0.006, 0.048)), 0.110, 0.124),
        ], "cloth_bright" if helmet == "attic_royal" else "gold", "head", seg=seg)
        if helmet == "attic_mask":
            # Full iron face-mask + mail neck guard for Seleucid Cataphract
            b.loft("mask", [
                (neck + Vector((0, 0.005, -0.03)), 0.114, 0.120),
                (c + Vector((0, -0.005, -0.06)), 0.104, 0.116),
                (c + Vector((0, -0.005, 0.02)), 0.108, 0.120),
            ], "steel", "head", seg=seg)
            b.tube("plume", c + Vector((0, 0, 0.17)), c + Vector((0, 0.12, 0.24)),
                   0.024, 0.010, "cloth_bright", "head", seg=6)
        else:
            # Tall Hellenistic crest
            sections = []
            for i in range(7):
                t = -1 + 2 * i / 6
                base_z = 0.06 + 0.115 * (1 - 0.65 * t * t)
                h = 0.055 + 0.060 * (1 - t * t)
                sections.append((c + Vector((0, 0.01 + t * 0.14, base_z + h * 0.6)),
                                 0.026 + 0.008 * (1 - t * t), h))
            b.loft("crest", sections, "cloth_bright", "head", seg=8,
                   frame=(Vector((1, 0, 0)), Vector((0, 0, 1))), cap0=True, cap1=True)
        if helmet == "pyrrhus_horned":
            # Pyrrhus's famous twin curved goat horns on his royal helmet
            for sign in (-1, 1):
                p0 = c + Vector((sign * 0.095, -0.01, 0.09))
                p1 = c + Vector((sign * 0.175, 0.02, 0.19))
                p2 = c + Vector((sign * 0.145, 0.11, 0.26))
                b.tube("horn", p0, p1, 0.026, 0.018, "ivory", "head", seg=6)
                b.tube("horn", p1, p2, 0.018, 0.005, "ivory", "head", seg=6)


def build_hellenistic_human(b, joints, spec):
    # Support silver armor & greaves smoothly
    legs_spec = dict(spec)
    if spec.get("legs") == "bare_greaves_silver":
        legs_spec["legs"] = "bare"
    gp.build_legs(b, joints, legs_spec)
    if spec.get("legs") == "bare_greaves_silver":
        for side in ("L", "R"):
            hip, knee, ankle = (Vector(joints[f"thigh.{side}"]), Vector(joints[f"shin.{side}"]),
                                Vector(joints[f"foot.{side}"]))
            x = hip.x
            b.loft("greave", [
                (ankle + Vector((0, -0.006, 0.05)), 0.049, 0.055),
                (Vector((x, -0.002, 0.24)), 0.058, 0.067),
                (Vector((x, -0.004, 0.39)), 0.064, 0.072),
                (knee + Vector((0, -0.012, 0.02)), 0.062, 0.068),
            ], "silver", f"shin.{side}", seg=10)

    cuirass = spec.get("cuirass", "linothorax")
    if cuirass == "muscle_silver":
        gp.build_torso_and_armor(b, joints, dict(spec, cuirass="tunic_belted"))
        chest, spine = Vector(joints["chest"]), Vector(joints["spine"])
        b.loft("cuirass", [
            (spine + Vector((0, 0, -0.02)), 0.204, 0.162),
            (chest + Vector((0, 0, -0.06)), 0.214, 0.170),
            (chest + Vector((0, 0, 0.08)), 0.232, 0.182),
            (chest + Vector((0, 0, 0.19)), 0.222, 0.170),
        ], "silver", "chest", seg=14, cap0=True, cap1=True)
        for sign in (-1, 1):
            b.sphere("pectoral", chest + Vector((sign * 0.080, -0.152, 0.095)), 0.072,
                     "silver", "chest", seg=8, rings=4, squash=(1.15, 0.24, 0.78))
            b.box("shoulder_plate", chest + Vector((sign * 0.15, 0.0, 0.205)),
                  (0.11, 0.22, 0.036), "gold", "chest", rot=Matrix.Rotation(sign * -0.22, 3, "Y"))
    else:
        gp.build_torso_and_armor(b, joints, spec)

    gp.build_arms(b, joints, spec)
    build_hellenistic_head(b, joints, spec)

    # Shield extensions (Macedonian pelte / Silver Shield)
    shield = spec.get("shield", "none")
    hand_l = Vector(joints["hand.L"])
    c = hand_l + Vector((0.09, -0.10, 0.16))
    if shield == "pelte_macedonian":
        gp.build_round_shield(b, c, 0.34, "cloth_bright", "bronze_bright", "gold", "hand.L",
                              seg=14, dish=0.055)
    elif shield == "pelte_gold":
        gp.build_round_shield(b, c, 0.36, "bronze_bright", "gold", "gold", "hand.L",
                              seg=14, dish=0.06)
    elif shield == "pelte_seleucid":
        gp.build_round_shield(b, c, 0.34, "cloth_bright", "gold", "gold", "hand.L",
                              seg=14, dish=0.055)
    elif shield == "silver_shield":
        gp.build_round_shield(b, c, 0.42, "silver", "gold", "gold", "hand.L",
                              seg=14, dish=0.065)
    else:
        gp.build_shield(b, joints, spec)

    # Weapon extensions (Sarissa long Macedonian pike)
    if spec.get("weapon") == "sarissa":
        hand_r = Vector(joints["hand.R"])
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
        # Royal gold binding collar
        b.tube("sarissa_band", p1 + Vector((0, 0, -0.16)), p1 + Vector((0, 0, -0.04)),
               0.024, 0.024, "gold", "hand.R", seg=6)
        if spec.get("scabbard"):
            hips = Vector(joints["hips"])
            b.tube("scabbard", hips + Vector((0.21, 0.04, 0.02)),
                   hips + Vector((0.23, 0.26, -0.42)), 0.025, 0.019, "leather_dark", "hips", seg=6)
    else:
        gp.build_weapon(b, joints, spec)


# --------------------------------------------------------------------------------------------
# Bespoke Rig 1: War Elephant + Howdah + Mahout & Guard
# --------------------------------------------------------------------------------------------

def elephant_joints():
    return {
        "el_body": (0, 0.0, 1.55),
        "el_head": (0, -1.05, 1.88),
        "el_trunk_u": (0, -1.48, 1.62),
        "el_trunk_l": (0, -1.68, 1.05),
        "el_tail": (0, 1.15, 1.52),
        "el_fl_u": (0.38, -0.68, 1.18), "el_fl_l": (0.38, -0.68, 0.56),
        "el_fr_u": (-0.38, -0.68, 1.18), "el_fr_l": (-0.38, -0.68, 0.56),
        "el_hl_u": (0.38, 0.72, 1.18), "el_hl_l": (0.38, 0.76, 0.56),
        "el_hr_u": (-0.38, 0.72, 1.18), "el_hr_l": (-0.38, 0.76, 0.56),
    }

ELEPHANT_PARENTS = {
    "el_head": "el_body", "el_trunk_u": "el_head", "el_trunk_l": "el_trunk_u",
    "el_tail": "el_body",
    "el_fl_u": "el_body", "el_fl_l": "el_fl_u",
    "el_fr_u": "el_body", "el_fr_l": "el_fr_u",
    "el_hl_u": "el_body", "el_hl_l": "el_hl_u",
    "el_hr_u": "el_body", "el_hr_l": "el_hr_u",
}


def build_war_elephant(b, joints):
    body = Vector(joints["el_body"])
    head = Vector(joints["el_head"])
    tu = Vector(joints["el_trunk_u"])
    tl = Vector(joints["el_trunk_l"])
    tail = Vector(joints["el_tail"])
    skin = "elephant_skin"

    # Massive sculpted elephant barrel
    b.loft("el_barrel", [
        (body + Vector((0, 1.18, -0.06)), 0.34, 0.38),
        (body + Vector((0, 0.85, 0.04)), 0.62, 0.64),
        (body + Vector((0, 0.15, 0.12)), 0.68, 0.72),
        (body + Vector((0, -0.58, 0.16)), 0.64, 0.70),
        (body + Vector((0, -0.96, 0.10)), 0.50, 0.54),
    ], skin, "el_body", seg=12, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))),
        cap0=True, cap1=True)

    # Sculpted domed elephant head + bronze brow plate
    b.sphere("el_head", head, 0.48, skin, "el_head", seg=10, rings=6, squash=(0.95, 1.05, 1.15))
    b.box("el_brow", head + Vector((0, -0.44, 0.12)), (0.44, 0.08, 0.42), "bronze_bright", "el_head",
          rot=Matrix.Rotation(0.22, 3, "X"))

    # Broad flapping ears
    for sign in (-1, 1):
        b.sphere("el_ear", head + Vector((sign * 0.52, 0.06, 0.08)), 0.36, "elephant_dark", "el_head",
                 seg=8, rings=4, squash=(0.22, 0.85, 1.10))

    # Ivory war tusks (curved forward-upward) + bronze tusk tips
    for sign in (-1, 1):
        t0 = head + Vector((sign * 0.24, -0.34, -0.18))
        t1 = head + Vector((sign * 0.28, -0.88, -0.34))
        t2 = head + Vector((sign * 0.26, -1.36, -0.12))
        b.tube("tusk", t0, t1, 0.072, 0.052, "ivory", "el_head", seg=7)
        b.tube("tusk", t1, t2, 0.052, 0.012, "ivory", "el_head", seg=7)
        b.tube("tusk_band", t1, t1 + (t2 - t1) * 0.30, 0.056, 0.048, "bronze", "el_head", seg=7)

    # Articulated trunk (upper + lower)
    b.tube("trunk", head + Vector((0, -0.36, -0.12)), tu, 0.17, 0.13, skin, "el_trunk_u", seg=8)
    b.tube("trunk", tu, tl, 0.13, 0.095, skin, "el_trunk_u", seg=8)
    b.tube("trunk", tl, tl + Vector((0, -0.10, -0.48)), 0.092, 0.058, skin, "el_trunk_l", seg=8)

    # Tail
    b.tube("tail", tail, tail + Vector((0, 0.16, -0.58)), 0.055, 0.032, "elephant_dark", "el_tail", seg=6)

    # Four thick columnar legs + broad feet
    for prefix in ("fl", "fr", "hl", "hr"):
        u = Vector(joints[f"el_{prefix}_u"])
        lo = Vector(joints[f"el_{prefix}_l"])
        foot = Vector((lo.x, lo.y, 0.06))
        b.sphere("el_hip", u + Vector((0, 0, 0.14)), 0.22, skin, f"el_{prefix}_u", seg=8, rings=4)
        b.tube("el_leg", u + Vector((0, 0, 0.14)), lo, 0.22, 0.18, skin, f"el_{prefix}_u", seg=8)
        b.tube("el_leg", lo, foot, 0.17, 0.17, skin, f"el_{prefix}_l", seg=8)
        b.tube("el_foot", foot, foot + Vector((0, 0, -0.06)), 0.19, 0.20, "elephant_dark",
               f"el_{prefix}_l", seg=8)

    # Team-colored war caparison blanket draped over the back
    b.loft("caparison", [
        (body + Vector((0, 0.78, 0.08)), 0.71, 0.70),
        (body + Vector((0, 0.10, 0.14)), 0.72, 0.74),
        (body + Vector((0, -0.56, 0.16)), 0.69, 0.71),
    ], "cloth_bright", "el_body", seg=12, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))))

    # Timber & bronze Howdah battle tower on elephant's back
    hz = body.z + 0.94
    b.box("howdah_base", Vector((0, 0.12, hz - 0.14)), (0.98, 1.14, 0.12), "dark_wood", "el_body")
    # Four crenellated tower walls + corner posts + round shields mounted on sides
    b.box("howdah_wall", Vector((0, -0.42, hz + 0.22)), (0.98, 0.08, 0.66), "wood", "el_body")
    b.box("howdah_wall", Vector((0, 0.66, hz + 0.22)), (0.98, 0.08, 0.66), "wood", "el_body")
    for sign in (-1, 1):
        b.box("howdah_wall", Vector((sign * 0.46, 0.12, hz + 0.22)), (0.08, 1.12, 0.66),
              "wood", "el_body")
        b.box("howdah_trim", Vector((sign * 0.49, 0.12, hz + 0.56)), (0.06, 1.16, 0.07),
              "gold", "el_body")
        # Mounted bronze shield on tower flank
        b.sphere("howdah_shield", Vector((sign * 0.54, 0.12, hz + 0.22)), 0.26, "bronze_bright",
                 "el_body", seg=10, rings=4, squash=(0.25, 1.0, 1.0))

    # Mahout driver seated on elephant neck + armored Epirote spearman inside howdah
    for cx, cy, cz, helm_mat, has_spear in (
        (0.0, -0.78, body.z + 0.78, "cloth_bright", False),
        (0.0, 0.14, hz + 0.26, "bronze_bright", True),
    ):
        base = Vector((cx, cy, cz))
        b.loft("crew_torso", [
            (base, 0.16, 0.13),
            (base + Vector((0, 0, 0.38)), 0.18, 0.14),
            (base + Vector((0, 0, 0.44)), 0.08, 0.08),
        ], "bronze" if has_spear else "cloth", "el_body", seg=8, cap0=True, cap1=True)
        b.tube("crew_neck", base + Vector((0, 0, 0.38)), base + Vector((0, 0, 0.50)),
               0.055, 0.050, "skin", "el_body", seg=8)
        b.sphere("crew_head", base + Vector((0, 0, 0.52)), 0.095, "skin", "el_body", seg=8, rings=4)
        b.loft("crew_helm", [
            (base + Vector((0, 0, 0.52)), 0.105, 0.115),
            (base + Vector((0, 0, 0.66)), 0.0, 0.0),
        ], helm_mat, "el_body", seg=8, tip1=True)
        if has_spear:
            b.tube("crew_spear", base + Vector((-0.24, -0.10, 0.10)),
                   base + Vector((-0.24, -0.30, 1.65)), 0.018, 0.016, "wood", "el_body", seg=6)
            b.loft("crew_spear_tip", [
                (base + Vector((-0.24, -0.30, 1.65)), 0.028, 0.014),
                (base + Vector((-0.24, -0.33, 1.92)), 0.0, 0.0),
            ], "steel", "el_body", seg=5, tip1=True)


def elephant_pose(kind, t):
    a = 2 * PI * t
    s, c = math.sin(a), math.cos(a)
    if kind == "idle":
        return {
            "el_head": (3.0 * s, 0, 2.5 * c),
            "el_trunk_u": (10.0 * s, 0, 4.0 * c),
            "el_trunk_l": (14.0 * math.sin(a + 0.6), 0, 0),
            "el_tail": (5.0 * s, 0, 8.0 * c),
        }
    if kind == "walk":
        return {
            "el_body": (2.5 * s, 1.8 * c, 0),
            "el_head": (-3.0 * s, 0, 0),
            "el_trunk_u": (8.0 * s, 0, 0),
            "el_fl_u": (-22 * s, 0, 0), "el_fl_l": (22 * max(0, c), 0, 0),
            "el_fr_u": (22 * s, 0, 0), "el_fr_l": (22 * max(0, -c), 0, 0),
            "el_hl_u": (22 * s, 0, 0), "el_hl_l": (22 * max(0, -c), 0, 0),
            "el_hr_u": (-22 * s, 0, 0), "el_hr_l": (22 * max(0, c), 0, 0),
        }
    # Attack: tusk gore & trumpeting trunk raise
    rear = gu.pulse(t, 0.10, 0.45, 0.90)
    return {
        "el_body": (-6 * rear, 0, 0),
        "el_head": (-22 * rear, 0, 0),
        "el_trunk_u": (-42 * rear, 0, 0),
        "el_trunk_l": (-30 * rear, 0, 0),
        "el_fl_u": (-24 * rear, 0, 0),
        "el_fr_u": (-18 * rear, 0, 0),
    }


# --------------------------------------------------------------------------------------------
# Bespoke Rig 2: Dromedary Camel Archer
# --------------------------------------------------------------------------------------------

def build_camel(b, joints):
    coat = "camel_coat"
    body = Vector(joints["horse_body"])
    neck_base = Vector(joints["horse_neck"])
    head_base = Vector(joints["horse_head"])
    tail = Vector(joints["horse_tail"])

    # Lean barrel + prominent single dromedary hump
    b.loft("camel_barrel", [
        (body + Vector((0, 0.72, -0.02)), 0.16, 0.20),
        (body + Vector((0, 0.42, 0.04)), 0.27, 0.30),
        (body + Vector((0, 0.02, 0.08)), 0.28, 0.34),
        (body + Vector((0, -0.44, 0.04)), 0.26, 0.28),
        (body + Vector((0, -0.68, -0.04)), 0.18, 0.20),
    ], coat, "horse_body", seg=10, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))),
        cap0=True, cap1=True)
    # Dromedary hump
    b.sphere("camel_hump", body + Vector((0, 0.06, 0.34)), 0.28, "camel_dark", "horse_body",
             seg=10, rings=5, squash=(0.78, 1.15, 0.95))

    # Signature S-curved camel neck (dips forward-down then sweeps up to head)
    dip = neck_base + Vector((0, -0.24, -0.14))
    b.tube("camel_neck", neck_base + Vector((0, 0.10, -0.10)), dip, 0.18, 0.14,
           coat, "horse_neck", seg=8, squash=(0.72, 1.0))
    b.sphere("camel_neck_bend", dip, 0.138, coat, "horse_neck", seg=8, rings=4, squash=(0.74, 1.0, 1.0))
    b.tube("camel_neck", dip, head_base + Vector((0, 0.04, -0.05)), 0.14, 0.11,
           coat, "horse_neck", seg=8, squash=(0.72, 1.0))

    # Narrow camel head & muzzle
    b.loft("camel_head", [
        (head_base + Vector((0, 0.05, 0.02)), 0.095, 0.115),
        (head_base + Vector((0, -0.22, -0.02)), 0.078, 0.092),
        (head_base + Vector((0, -0.42, -0.05)), 0.062, 0.068),
    ], coat, "horse_head", seg=8, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))),
        cap0=True, cap1=True)
    for sign in (-1, 1):
        b.sphere("camel_ear", head_base + Vector((sign * 0.08, 0.02, 0.09)), 0.032,
                 "camel_dark", "horse_head", seg=6, rings=3)
    b.tube("tail", tail, tail + Vector((0, 0.14, -0.44)), 0.042, 0.022, "camel_dark", "horse_tail", seg=6)

    # Slender camel legs + padded desert feet
    for prefix in ("fl", "fr", "hl", "hr"):
        upper = Vector(joints[f"horse_{prefix}_u"])
        lower = Vector(joints[f"horse_{prefix}_l"])
        foot = lower + Vector((0, 0.02 if prefix.startswith("f") else -0.08, -0.54))
        b.sphere("camel_hip", upper + Vector((0, 0, 0.08)), 0.085, coat, f"horse_{prefix}_u", seg=6, rings=3)
        b.tube("camel_leg", upper + Vector((0, 0, 0.08)), lower, 0.080, 0.050, coat, f"horse_{prefix}_u", seg=7)
        b.sphere("camel_knee", lower, 0.052, "camel_dark", f"horse_{prefix}_u", seg=6, rings=3)
        b.tube("camel_leg", lower, foot, 0.048, 0.038, coat, f"horse_{prefix}_l", seg=7)
        b.tube("camel_foot", foot, foot + Vector((0, -0.02, -0.06)), 0.068, 0.076, "camel_dark",
               f"horse_{prefix}_l", seg=7)

    # Desert saddle blanket + bridle
    b.loft("saddle_cloth", [
        (body + Vector((0, 0.42, 0.05)), 0.30, 0.34),
        (body + Vector((0, 0.04, 0.10)), 0.31, 0.38),
        (body + Vector((0, -0.34, 0.06)), 0.29, 0.32),
    ], "cloth_bright", "horse_body", seg=10, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))))
    b.tube("bridle", head_base + Vector((0, -0.14, -0.02)), head_base + Vector((0, -0.19, -0.03)),
           0.094, 0.090, "leather", "horse_head", seg=8, cap=False)


# --------------------------------------------------------------------------------------------
# Bespoke Rig 3: Seleucid Scythed Chariot
# --------------------------------------------------------------------------------------------

def chariot_joints():
    j = gu.horse_joints()
    # Shift horse forward so chariot box trails behind at y = +0.85..+1.75
    shifted = {k: (v[0], v[1] - 0.95, v[2]) for k, v in j.items()}
    shifted["chariot_body"] = (0, 0.95, 0.72)
    shifted["wheel_l"] = (0.76, 0.95, 0.56)
    shifted["wheel_r"] = (-0.76, 0.95, 0.56)
    return shifted

CHARIOT_PARENTS = dict(gu.HORSE_PARENTS, **{
    "horse_body": "chariot_body",
    "wheel_l": "chariot_body",
    "wheel_r": "chariot_body",
})


def build_scythed_chariot(b, joints):
    # Heavy barded chariot warhorse in front
    gp.build_horse(b, joints, {"horse": "horse_dark", "horse_armor": "half"})

    cb = Vector(joints["chariot_body"])
    # Draft pole & yoke connecting chariot to horse
    b.tube("draft_pole", cb + Vector((0, -0.25, -0.06)), cb + Vector((0, -1.75, 0.38)),
           0.045, 0.038, "dark_wood", "chariot_body", seg=6)
    b.box("yoke", cb + Vector((0, -1.58, 0.48)), (0.68, 0.08, 0.08), "bronze_bright", "chariot_body")

    # Bronze-plated curved chariot cab
    b.box("cab_floor", cb + Vector((0, 0.05, -0.12)), (1.12, 0.95, 0.09), "dark_wood", "chariot_body")
    b.loft("cab_front", [
        (cb + Vector((0, 0.05, -0.08)), 0.58, 0.50),
        (cb + Vector((0, 0.05, 0.34)), 0.60, 0.52),
        (cb + Vector((0, 0.05, 0.66)), 0.56, 0.48),
    ], "bronze_bright", "chariot_body", seg=10)
    b.loft("cab_trim", [
        (cb + Vector((0, 0.05, 0.62)), 0.58, 0.50),
        (cb + Vector((0, 0.05, 0.70)), 0.58, 0.50),
    ], "gold", "chariot_body", seg=10)
    # Axle
    b.tube("axle", Vector((-0.82, cb.y, 0.56)), Vector((0.82, cb.y, 0.56)),
           0.055, 0.055, "dark_wood", "chariot_body", seg=8)

    # Spoked wheels + iconic curved steel wheel-scythes
    for side, bone in ((1, "wheel_l"), (-1, "wheel_r")):
        wc = Vector(joints[bone])
        # Rim
        b.loft("wheel_rim", [
            (wc + Vector((side * -0.04, 0, 0)), 0.56, 0.56),
            (wc + Vector((side * 0.04, 0, 0)), 0.56, 0.56),
        ], "dark_wood", bone, seg=14, frame=(Vector((0, 1, 0)), Vector((0, 0, 1))))
        # Hub
        b.tube("wheel_hub", wc + Vector((side * -0.08, 0, 0)), wc + Vector((side * 0.16, 0, 0)),
               0.11, 0.08, "bronze_bright", bone, seg=8)
        # 6 spokes
        for s in range(6):
            phi = PI * s / 3.0
            p_end = wc + Vector((0, math.cos(phi) * 0.54, math.sin(phi) * 0.54))
            b.tube("spoke", wc, p_end, 0.022, 0.018, "wood", bone, seg=5)
        # Curved steel scythe blade projecting outward & forward from hub
        sc0 = wc + Vector((side * 0.14, 0, 0))
        sc1 = wc + Vector((side * 0.62, -0.08, 0))
        sc2 = wc + Vector((side * 0.96, -0.34, 0))
        b.tube("scythe", sc0, sc1, 0.036, 0.028, "steel", bone, seg=5)
        b.tube("scythe", sc1, sc2, 0.028, 0.006, "steel", bone, seg=5)

    # Armored Seleucid charioteer standing inside the cab
    dr = cb + Vector((0, 0.12, 0.58))
    b.loft("driver_torso", [
        (dr, 0.18, 0.15),
        (dr + Vector((0, 0, 0.44)), 0.20, 0.16),
        (dr + Vector((0, 0, 0.50)), 0.09, 0.09),
    ], "scale_bronze", "chariot_body", seg=10, cap0=True, cap1=True)
    b.tube("driver_neck", dr + Vector((0, 0, 0.46)), dr + Vector((0, 0, 0.58)),
           0.055, 0.050, "skin", "chariot_body", seg=8)
    b.sphere("driver_head", dr + Vector((0, 0, 0.62)), 0.095, "skin", "chariot_body", seg=8, rings=4)
    b.loft("driver_helm", [
        (dr + Vector((0, 0, 0.64)), 0.108, 0.120),
        (dr + Vector((0, 0, 0.80)), 0.0, 0.0),
    ], "bronze_bright", "chariot_body", seg=10, tip1=True)
    b.tube("driver_crest", dr + Vector((0, 0, 0.80)), dr + Vector((0, 0.14, 0.78)),
           0.026, 0.014, "cloth_bright", "chariot_body", seg=6)
    # Arms + reins held forward
    for sign in (-1, 1):
        sh = dr + Vector((sign * 0.21, 0.0, 0.40))
        hd = dr + Vector((sign * 0.18, -0.32, 0.24))
        b.sphere("driver_sh", sh, 0.065, "scale_bronze", "chariot_body", seg=6, rings=3)
        b.tube("driver_arm", sh, hd, 0.054, 0.038, "skin", "chariot_body", seg=6)
        b.tube("reins", hd, Vector((sign * 0.12, -1.78, 1.78)), 0.010, 0.010,
               "leather", "chariot_body", seg=4)


def chariot_pose(kind, t):
    if kind == "idle":
        return gu.idle_pose(t, {"mounted": True})
    if kind == "walk":
        p = gu.walk_pose(t, {"mounted": True})
        p.pop("hips", None)
        p.pop("chest", None)
        p.pop("upper_arm.L", None)
        p.pop("upper_arm.R", None)
        p.pop("forearm.L", None)
        p.pop("forearm.R", None)
        p.pop("hips_loc", None)
        spin = -360.0 * t
        p["wheel_l"] = (spin, 0, 0)
        p["wheel_r"] = (spin, 0, 0)
        return p
    # Attack: rearing charge with spinning scythes
    rear = gu.pulse(t, 0.15, 0.45, 0.85)
    return {
        "horse_body": (-8 * rear, 0, 0),
        "horse_neck": (6 * rear, 0, 0),
        "horse_fl_u": (-28 * rear, 0, 0), "horse_fl_l": (36 * rear, 0, 0),
        "horse_fr_u": (-22 * rear, 0, 0), "horse_fr_l": (30 * rear, 0, 0),
        "wheel_l": (-180.0 * t, 0, 0),
        "wheel_r": (-180.0 * t, 0, 0),
    }


# --------------------------------------------------------------------------------------------
# Bespoke Rig 4: Hellenistic Torsion Ballista + Operator
# --------------------------------------------------------------------------------------------

def ballista_joints():
    return {
        "bal_base": (0, 0.0, 0.65),
        "arm_l": (0.42, -0.42, 0.96),
        "arm_r": (-0.42, -0.42, 0.96),
        "bolt": (0, -0.05, 0.98),
        "crew_body": (0.58, 0.45, 0.92),
    }

BALLISTA_PARENTS = {
    "arm_l": "bal_base", "arm_r": "bal_base", "bolt": "bal_base", "crew_body": "bal_base",
}


def build_ballista(b, joints, trim_mat):
    base = Vector(joints["bal_base"])
    # Heavy tripod / wheeled timber stand
    b.tube("post", Vector((0, 0.0, 0.04)), Vector((0, 0.0, 0.86)), 0.09, 0.08, "dark_wood", "bal_base", seg=8)
    for dx, dy in ((0.44, -0.40), (-0.44, -0.40), (0.0, 0.56)):
        b.tube("strut", Vector((0, 0.0, 0.42)), Vector((dx, dy, 0.04)), 0.055, 0.045, "dark_wood", "bal_base", seg=6)
    # Grooved timber stock / slider
    b.box("stock", Vector((0, 0.02, 0.92)), (0.18, 1.48, 0.14), "wood", "bal_base")
    b.box("winch", Vector((0, 0.72, 0.94)), (0.34, 0.12, 0.16), trim_mat, "bal_base")

    # Twin bronze-bound torsion spring housings (front frame)
    b.box("frame_top", Vector((0, -0.42, 1.18)), (1.10, 0.24, 0.07), "dark_wood", "bal_base")
    b.box("frame_bot", Vector((0, -0.42, 0.74)), (1.10, 0.24, 0.07), "dark_wood", "bal_base")
    for sign in (-1, 1):
        b.tube("spring_coil", Vector((sign * 0.42, -0.42, 0.74)), Vector((sign * 0.42, -0.42, 1.18)),
               0.11, 0.11, "rope", "bal_base", seg=10)
        b.tube("spring_cap", Vector((sign * 0.42, -0.42, 1.16)), Vector((sign * 0.42, -0.42, 1.24)),
               0.125, 0.125, trim_mat, "bal_base", seg=10)
        b.box("frame_stanchion", Vector((sign * 0.55, -0.42, 0.96)), (0.06, 0.22, 0.46),
              "dark_wood", "bal_base")

    # Bow arms (animated on release)
    for sign, bone in ((1, "arm_l"), (-1, "arm_r")):
        a0 = Vector(joints[bone])
        a1 = a0 + Vector((sign * 0.56, 0.18, 0.0))
        b.tube("bow_arm", a0, a1, 0.046, 0.026, "wood", bone, seg=6)
        b.tube("bowstring", a1, Vector((0, 0.42, 0.98)), 0.012, 0.012, "rope", bone, seg=4)

    # Heavy iron-tipped siege bolt
    b0 = Vector(joints["bolt"]) + Vector((0, 0.45, 0))
    b1 = Vector(joints["bolt"]) + Vector((0, -0.78, 0))
    b.tube("bolt_shaft", b0, b1, 0.022, 0.020, "wood", "bolt", seg=6)
    b.loft("bolt_head", [
        (b1, 0.036, 0.036),
        (b1 + Vector((0, -0.22, 0)), 0.0, 0.0),
    ], "steel", "bolt", seg=5, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))), tip1=True)

    # Hellenistic artillery engineer standing beside the ballista
    c = Vector(joints["crew_body"])
    for sx in (-0.10, 0.10):
        b.tube("crew_leg", Vector((c.x + sx, c.y, 0.04)), Vector((c.x + sx, c.y, 0.88)),
               0.065, 0.082, "skin", "crew_body", seg=8)
        b.box("crew_foot", Vector((c.x + sx, c.y - 0.05, 0.04)), (0.09, 0.22, 0.06), "leather_dark", "crew_body")
    b.loft("crew_tunic", [
        (Vector((c.x, c.y, 0.62)), 0.21, 0.17),
        (Vector((c.x, c.y, 0.95)), 0.18, 0.15),
        (Vector((c.x, c.y, 1.38)), 0.20, 0.16),
        (Vector((c.x, c.y, 1.44)), 0.09, 0.09),
    ], "cloth_bright", "crew_body", seg=10, cap0=True, cap1=True)
    b.loft("crew_armour", [
        (Vector((c.x, c.y, 1.02)), 0.20, 0.16),
        (Vector((c.x, c.y, 1.36)), 0.21, 0.17),
    ], "linen", "crew_body", seg=10)
    b.tube("crew_neck", Vector((c.x, c.y, 1.40)), Vector((c.x, c.y, 1.54)),
           0.055, 0.050, "skin", "crew_body", seg=8)
    b.sphere("crew_head", Vector((c.x, c.y, 1.56)), 0.092, "skin", "crew_body", seg=8, rings=4)
    b.loft("crew_helm", [
        (Vector((c.x, c.y, 1.58)), 0.102, 0.114),
        (Vector((c.x, c.y, 1.74)), 0.0, 0.0),
    ], trim_mat, "crew_body", seg=10, tip1=True)
    # Crew shoulders & arms reaching toward winch
    b.sphere("crew_sh", Vector((c.x - 0.20, c.y, 1.32)), 0.062, "cloth_bright", "crew_body", seg=6, rings=3)
    b.sphere("crew_sh", Vector((c.x + 0.20, c.y, 1.32)), 0.062, "cloth_bright", "crew_body", seg=6, rings=3)
    b.tube("crew_arm", Vector((c.x - 0.20, c.y, 1.32)), Vector((0.20, 0.66, 0.98)),
           0.054, 0.038, "skin", "crew_body", seg=6)
    b.tube("crew_arm", Vector((c.x + 0.20, c.y, 1.32)), Vector((c.x + 0.22, c.y - 0.10, 0.96)),
           0.054, 0.038, "skin", "crew_body", seg=6)


def ballista_pose(kind, t):
    a = 2 * PI * t
    if kind == "idle":
        return {"crew_body": (0, 0, 2.5 * math.sin(a))}
    if kind == "walk":
        return {
            "bal_base": (1.5 * math.sin(a), 1.5 * math.cos(a), 0),
            "crew_body": (3.0 * math.sin(a), 0, 3.0 * math.cos(a)),
        }
    # Attack: torsion arms snap forward and recoil
    snap = gu.pulse(t, 0.15, 0.35, 0.90)
    return {
        "arm_l": (0, 0, 26.0 * snap),
        "arm_r": (0, 0, -26.0 * snap),
        "crew_body": (-8.0 * snap, 0, 0),
    }


# --------------------------------------------------------------------------------------------
# Scene Assembly & Export
# --------------------------------------------------------------------------------------------

def animate_custom(rig, pose_fn):
    rig.animation_data_create()
    for name, length, loop in (("idle", 48, True), ("walk", 32, True), ("attack", 20, False)):
        action = bpy.data.actions.new(name)
        rig.animation_data.action = action
        for frame in range(1, length + 1):
            t = (frame - 1) / length if loop else (frame - 1) / (length - 1)
            pose = {b.name: (0, 0, 0) for b in rig.pose.bones}
            for k, v in pose_fn(name, t).items():
                if k in rig.pose.bones or (k == "hips_loc" and "hips" in rig.pose.bones):
                    pose[k] = v
            gu.set_pose(rig, frame, pose)
        track = rig.animation_data.nla_tracks.new()
        track.name = name
        track.strips.new(name, 1, action)
    rig.animation_data.action = None


def build_unit(unit, spec):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    builder = hd_builder.HDBuilder()
    archetype = spec["archetype"]

    if archetype == "elephant":
        all_joints = elephant_joints()
        parents = dict(ELEPHANT_PARENTS)
        build_war_elephant(builder, all_joints)
    elif archetype == "chariot":
        all_joints = chariot_joints()
        parents = dict(CHARIOT_PARENTS)
        build_scythed_chariot(builder, all_joints)
    elif archetype == "ballista":
        all_joints = ballista_joints()
        parents = dict(BALLISTA_PARENTS)
        build_ballista(builder, all_joints, spec.get("trim_mat", "bronze_bright"))
    elif archetype == "camel":
        rider_spec = dict(
            faction="seleucid", mounted=True, helmet="turban", cuirass="parthian_tunic",
            shield="none", weapon="recurve_bow", legs="trousers", skirt="parthian_coat",
            hair="hair_dark", beard="hair_dark", quiver=True,
        )
        joints = gu.mounted_joints()
        # Lift rider slightly onto the camel's higher back
        joints = {k: (v[0], v[1], v[2] + 0.14) for k, v in joints.items()}
        gp.build_legs(builder, joints, rider_spec)
        gp.build_torso_and_armor(builder, joints, rider_spec)
        gp.build_arms(builder, joints, rider_spec)
        gp.build_head_and_helmet(builder, joints, rider_spec)
        gp.build_weapon(builder, joints, rider_spec)
        camel = gu.horse_joints()
        build_camel(builder, camel)
        all_joints = dict(joints, **camel)
        parents = dict(gu.HUMAN_PARENTS, **gu.HORSE_PARENTS)
        parents["hips"] = "horse_body"
    else:
        mounted = spec.get("mounted", False)
        joints = gu.mounted_joints() if mounted else gu.infantry_joints()
        build_hellenistic_human(builder, joints, spec)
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

    if archetype == "elephant":
        animate_custom(rig, elephant_pose)
    elif archetype == "chariot":
        animate_custom(rig, chariot_pose)
    elif archetype == "ballista":
        animate_custom(rig, ballista_pose)
    elif archetype == "camel":
        gu.animate(rig, {"mounted": True, "weapon": "bow"})
    else:
        gu.animate(rig, gp.anim_spec(dict(spec, weapon="spear" if spec.get("weapon") == "sarissa" else spec.get("weapon", "spear"))))

    return body, rig, tris


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    out_dir = Path(args[0])
    selected = args[1:] or list(ALL_UNITS)
    for unit in selected:
        spec = ALL_UNITS[unit]
        body, rig, tris = build_unit(unit, spec)
        path = gu.export(unit, out_dir / unit)
        print(f"UNIT {unit:24s} tris={tris:4d} verts={len(body.data.vertices):4d} "
              f"bones={len(rig.data.bones):2d} mats={len(body.data.materials):2d} -> {path}",
              flush=True)


if __name__ == "__main__":
    main()
