"""Build detailed (<5,000 triangle) Greek (8) and Parthian (7) unit rigs for Ancient Warfare.

Uses the project's HDBuilder geometry primitives, shared 16-bone human / 28-bone mounted
armature, and NLA idle/walk/attack clips from generate_units.py. Every unit is authored to
sit cleanly between ~3,000 and 4,850 triangles (strictly under 5,000) with smooth anatomical
limbs, sculpted faces, distinctive historical helmets, armor, shields, weapons, and horses.

Usage:
  blender -b --python tools/art/build_greek_parthian.py -- <out_dir> [unit ...]
"""
import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import bmesh  # noqa: E402
import bpy  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

import generate_units as gu  # noqa: E402
import hd_builder  # noqa: E402

PI = math.pi
MAX_TRIS = 4999

# Extended palette (any material containing "cloth" or "red" is team-tinted by the runtime shader).
gu.PALETTE.update({
    "leather_dark": (0.20, 0.12, 0.06),
    "bronze_bright": (0.78, 0.58, 0.20),
    "bronze_dark": (0.48, 0.34, 0.12),
    "iron_dark": (0.28, 0.29, 0.32),
    "scale_iron": (0.40, 0.42, 0.46),
    "scale_bronze": (0.64, 0.48, 0.20),
    "cloth_bright": (0.72, 0.68, 0.60),
    "linen_trim": (0.62, 0.56, 0.44),
    "wicker": (0.58, 0.46, 0.26),
    "horse_chestnut": (0.42, 0.19, 0.10),
    "feather": (0.86, 0.84, 0.78),
})

GREEK_UNITS = {
    "hoplite": dict(
        faction="greeks", helmet="corinthian_crest", cuirass="linothorax",
        shield="hoplon", weapon="spear", legs="bare_greaves", skirt="pteruges",
        hair="hair_dark", scabbard=True,
    ),
    "spartan_royal_guard": dict(
        faction="greeks", helmet="corinthian_transverse", cuirass="muscle_bronze",
        shield="hoplon_bronze", weapon="spear", legs="bare_greaves", skirt="pteruges",
        cloak="cloth_bright", hair="hair_dark", scabbard=True,
    ),
    "peltast": dict(
        faction="greeks", helmet="pilos", cuirass="tunic_belted",
        shield="pelta", weapon="javelin", legs="bare", skirt="tunic",
        hair="hair_dark", spare_javelins=True,
    ),
    "companion_cavalry": dict(
        faction="greeks", mounted=True, helmet="boeotian", cuirass="muscle_bronze",
        shield="round_bronze", weapon="lance", legs="bare_greaves", skirt="pteruges",
        cloak="cloth_bright", horse="horse_dark", horse_armor="light", hair="hair_dark",
    ),
    "thessalian_cavalry": dict(
        faction="greeks", mounted=True, helmet="boeotian_plume", cuirass="linothorax",
        shield="round_greek", weapon="lance", legs="bare_greaves", skirt="pteruges",
        cloak="cloth", horse="horse_gray", horse_armor="none", hair="hair_dark",
    ),
    "greek_heavy_cavalry": dict(
        faction="greeks", mounted=True, helmet="corinthian", cuirass="scale_bronze",
        shield="hoplon", weapon="lance", legs="bare_greaves", skirt="pteruges",
        horse="horse_bay", horse_armor="half", hair="hair_dark",
    ),
    "greek_archers": dict(
        faction="greeks", helmet="pilos_leather", cuirass="linen_jerkin",
        shield="none", weapon="bow", legs="bare", skirt="tunic",
        hair="hair_dark", quiver=True,
    ),
    "strategos": dict(
        faction="greeks", helmet="corinthian_general", cuirass="muscle_gold",
        shield="hoplon_gold", weapon="kopis", legs="bare_greaves_gold", skirt="pteruges",
        cloak="cloth_bright", hair="hair_gray", beard="hair_gray", general=True,
    ),
}

PARTHIAN_UNITS = {
    "parthian_horse_archer": dict(
        faction="parthia", mounted=True, helmet="bashlyk", cuirass="parthian_tunic",
        shield="none", weapon="recurve_bow", legs="trousers", skirt="parthian_coat",
        horse="horse_dun", horse_armor="none", hair="hair_dark", beard="hair_dark",
        quiver=True,
    ),
    "parthian_cataphract": dict(
        faction="parthia", mounted=True, helmet="cataphract_helm", cuirass="cataphract_scale",
        shield="round_iron", weapon="kontos", legs="armored_trousers", skirt="lamellar_skirt",
        horse="horse_dark", horse_armor="full_cataphract", hair="hair_dark",
    ),
    "parthian_noble_cavalry": dict(
        faction="parthia", mounted=True, helmet="spangen_plume", cuirass="scale_bronze",
        shield="round_parthian", weapon="lance", legs="trousers", skirt="parthian_coat",
        cloak="cloth_bright", horse="horse_chestnut", horse_armor="half", hair="hair_dark",
        beard="hair_dark",
    ),
    "median_spearmen": dict(
        faction="parthia", helmet="median_tiara", cuirass="scale_iron",
        shield="gerron", weapon="spear", legs="trousers", skirt="parthian_coat",
        hair="hair_dark", beard="hair_dark",
    ),
    "eastern_hillman": dict(
        faction="parthia", helmet="turban", cuirass="leather_vest",
        shield="buckler", weapon="sagaris", legs="trousers", skirt="tunic",
        hair="hair_dark", beard="hair_dark",
    ),
    "parthian_foot_archers": dict(
        faction="parthia", helmet="bashlyk", cuirass="parthian_tunic",
        shield="none", weapon="recurve_bow", legs="trousers", skirt="parthian_coat",
        hair="hair_dark", beard="hair_dark", quiver=True,
    ),
    "surena": dict(
        faction="parthia", helmet="royal_parthian", cuirass="royal_scale",
        shield="round_gold", weapon="shamshir", legs="armored_trousers", skirt="parthian_coat",
        cloak="cloth_bright", hair="hair_dark", beard="hair_dark", general=True,
    ),
}

ALL_UNITS = {**GREEK_UNITS, **PARTHIAN_UNITS}


# --------------------------------------------------------------------------------------------
# Helpers
# --------------------------------------------------------------------------------------------

def arc_rows(b, label, centre, rows, mat, bone, seg=8, smooth=True):
    grid = [[centre + Vector((math.cos(p) * rx, math.sin(p) * ry, z))
             for p in (phi0 + (phi1 - phi0) * s / seg for s in range(seg + 1))]
            for z, rx, ry, phi0, phi1 in rows]
    b.patch(label, grid, mat, bone, smooth)


def seg_for(mounted, inf_seg, mnt_seg):
    return mnt_seg if mounted else inf_seg


# --------------------------------------------------------------------------------------------
# Anatomy: Legs, Torso, Arms, Head
# --------------------------------------------------------------------------------------------

def build_legs(b, joints, spec):
    mounted = spec.get("mounted", False)
    legs_style = spec.get("legs", "bare")
    seg = seg_for(mounted, 10, 8)
    skin = spec.get("skin", "skin")

    for side in ("L", "R"):
        hip = Vector(joints[f"thigh.{side}"])
        knee = Vector(joints[f"shin.{side}"])
        ankle = Vector(joints[f"foot.{side}"])

        if legs_style == "trousers":
            thigh_mat, shin_mat = "cloth_dark", "cloth_dark"
        elif legs_style == "armored_trousers":
            thigh_mat, shin_mat = "scale_iron", "scale_iron"
        else:
            thigh_mat, shin_mat = skin, skin

        if mounted:
            # Mounted rider: thighs angle forward-outward to knees, shins drop down to stirrup/foot.
            b.tube("thigh", hip, knee, 0.095, 0.072, thigh_mat, f"thigh.{side}", seg=seg)
            b.sphere("knee", knee, 0.064, thigh_mat, f"thigh.{side}", seg=8, rings=4)
            b.tube("shin", knee, ankle, 0.068, 0.048, shin_mat, f"shin.{side}", seg=seg)
        else:
            x = hip.x
            r_mult = 1.12 if legs_style in ("trousers", "armored_trousers") else 1.0
            b.loft("thigh", [
                (knee + Vector((0, 0, -0.02)), 0.056 * r_mult, 0.060 * r_mult),
                (Vector((x, -0.005, 0.68)), 0.080 * r_mult, 0.088 * r_mult),
                (Vector((x, -0.003, 0.83)), 0.092 * r_mult, 0.100 * r_mult),
                (Vector((x, 0, 0.93)), 0.096 * r_mult, 0.104 * r_mult),
            ], thigh_mat, f"thigh.{side}", seg=seg, cap0=True)
            b.sphere("knee", knee + Vector((0, -0.005, 0)), 0.056 * r_mult, thigh_mat,
                     f"thigh.{side}", seg=8, rings=4)
            b.loft("shin", [
                (ankle + Vector((0, 0, 0.02)), 0.042 * r_mult, 0.048 * r_mult),
                (Vector((x, 0.006, 0.24)), 0.052 * r_mult, 0.060 * r_mult),
                (Vector((x, 0.010, 0.37)), 0.058 * r_mult, 0.066 * r_mult),
                (knee + Vector((0, 0, 0.02)), 0.056 * r_mult, 0.060 * r_mult),
            ], shin_mat, f"shin.{side}", seg=seg)

        # Greaves (Greek heavy infantry/cavalry)
        if legs_style in ("bare_greaves", "bare_greaves_gold"):
            g_mat = "gold" if legs_style == "bare_greaves_gold" else "bronze"
            if mounted:
                b.tube("greave", ankle + Vector((0, -0.01, 0.05)), knee + Vector((0, -0.01, -0.02)),
                       0.056, 0.074, g_mat, f"shin.{side}", seg=8, cap=False)
            else:
                x = hip.x
                b.loft("greave", [
                    (ankle + Vector((0, -0.006, 0.05)), 0.049, 0.055),
                    (Vector((x, -0.002, 0.24)), 0.058, 0.067),
                    (Vector((x, -0.004, 0.39)), 0.064, 0.072),
                    (knee + Vector((0, -0.012, 0.02)), 0.062, 0.068),
                ], g_mat, f"shin.{side}", seg=10)

        # Footwear: leather riding boots (Parthia) or strapped sandals (Greece)
        bone = f"foot.{side}"
        if legs_style in ("trousers", "armored_trousers"):
            boot_mat = "leather_dark"
            b.box("boot_sole", ankle + Vector((0, -0.055, -0.055)), (0.105, 0.25, 0.024), "dark", bone)
            b.loft("boot", [
                (ankle + Vector((0, 0.055, -0.025)), 0.044, 0.036),
                (ankle + Vector((0, -0.03, -0.022)), 0.052, 0.042),
                (ankle + Vector((0, -0.14, -0.036)), 0.044, 0.026),
            ], boot_mat, bone, seg=8, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))),
                cap0=True, cap1=True)
            if not mounted:
                b.tube("boot_cuff", ankle + Vector((0, 0, 0.0)), ankle + Vector((0, 0, 0.14)),
                       0.054, 0.060, boot_mat, f"shin.{side}", seg=8, cap=False)
        else:
            b.box("sole", ankle + Vector((0, -0.055, -0.058)), (0.098, 0.255, 0.022), "dark", bone)
            b.loft("sandal", [
                (ankle + Vector((0, 0.050, -0.028)), 0.040, 0.030),
                (ankle + Vector((0, -0.035, -0.026)), 0.048, 0.036),
                (ankle + Vector((0, -0.125, -0.038)), 0.046, 0.024),
            ], "leather_dark", bone, seg=8, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))),
                cap0=True, cap1=True)
            b.box("toes", ankle + Vector((0, -0.155, -0.038)), (0.088, 0.060, 0.026), skin, bone)


def build_torso_and_armor(b, joints, spec):
    mounted = spec.get("mounted", False)
    seg = seg_for(mounted, 14, 10)
    hips = Vector(joints["hips"])
    spine = Vector(joints["spine"])
    chest = Vector(joints["chest"])
    neck = Vector(joints["head"])
    cuirass = spec.get("cuirass", "tunic_belted")
    skirt = spec.get("skirt", "tunic")

    # Base tunic / waist / upper torso
    tunic_mat = "cloth"
    if not mounted:
        skirt_sections = [
            (hips + Vector((0, 0, -0.30)), 0.225, 0.185),
            (hips + Vector((0, 0, -0.16)), 0.210, 0.175),
            (hips + Vector((0, 0, 0.02)), 0.192, 0.154),
        ]
        weights = []
        for centre, rx, _ in skirt_sections:
            for s in range(seg):
                x = math.cos(2 * PI * s / seg) * rx
                if centre.z > hips.z - 0.14 or abs(x) < 0.02:
                    weights.append("hips")
                else:
                    weights.append("thigh.L" if x > 0 else "thigh.R")
        b.loft("skirt", skirt_sections, tunic_mat, "hips", seg=seg, weights=weights)
    else:
        b.loft("skirt", [
            (hips + Vector((0, 0, -0.16)), 0.215, 0.175),
            (hips + Vector((0, 0, 0.03)), 0.192, 0.152),
        ], tunic_mat, "hips", seg=seg)

    b.loft("waist", [
        (hips + Vector((0, 0, 0.0)), 0.186, 0.148),
        (spine + Vector((0, 0, 0.0)), 0.184, 0.146),
        (chest + Vector((0, 0, -0.08)), 0.192, 0.152),
    ], tunic_mat, "spine", seg=seg)

    b.loft("chest", [
        (chest + Vector((0, 0, -0.06)), 0.198, 0.156),
        (chest + Vector((0, 0, 0.08)), 0.210, 0.162),
        (chest + Vector((0, 0, 0.19)), 0.205, 0.156),
        (neck + Vector((0, 0, -0.02)), 0.086, 0.082),
    ], tunic_mat, "chest", seg=seg, cap0=True)

    # Skirt overlays (pteruges / lamellar / Parthian belted coat)
    if skirt == "pteruges":
        n_strips = 10 if mounted else 12
        for i in range(n_strips):
            phi = 2 * PI * i / n_strips
            c = hips + Vector((math.cos(phi) * 0.218, math.sin(phi) * 0.178, -0.11))
            b.box("pteruges", c, (0.048, 0.022, 0.20), "linen" if cuirass == "linothorax" else "leather_light",
                  "hips", rot=Matrix.Rotation(phi + PI * 0.5, 3, "Z"))
    elif skirt == "lamellar_skirt":
        b.loft("lamellar_skirt", [
            (hips + Vector((0, 0, -0.22)), 0.238, 0.195),
            (hips + Vector((0, 0, -0.08)), 0.222, 0.180),
            (hips + Vector((0, 0, 0.04)), 0.208, 0.168),
        ], "scale_iron", "hips", seg=seg)
    elif skirt == "parthian_coat":
        # Belted long Iranian riding coat with decorative gold hem trim
        b.loft("coat_trim", [
            (hips + Vector((0, 0, -0.26 if not mounted else -0.15)), 0.232, 0.190),
            (hips + Vector((0, 0, -0.22 if not mounted else -0.11)), 0.228, 0.186),
        ], "gold", "hips", seg=seg)

    # Belt
    b.loft("belt", [
        (spine + Vector((0, 0, -0.03)), 0.202, 0.162),
        (spine + Vector((0, 0, 0.03)), 0.202, 0.162),
    ], "leather_dark", "spine", seg=seg)
    b.box("buckle", spine + Vector((0, -0.164, 0.0)), (0.065, 0.022, 0.055), "gold", "spine")

    # Cuirass styles
    if cuirass == "linothorax":
        b.loft("linothorax", [
            (chest + Vector((0, 0, -0.12)), 0.214, 0.170),
            (chest + Vector((0, 0, 0.04)), 0.226, 0.178),
            (chest + Vector((0, 0, 0.18)), 0.220, 0.170),
        ], "linen", "chest", seg=seg, cap0=True, cap1=True)
        # Shoulder yokes (epomides)
        for sign in (-1, 1):
            b.box("yoke", chest + Vector((sign * 0.135, -0.02, 0.21)), (0.105, 0.25, 0.042),
                  "linen", "chest", rot=Matrix.Rotation(sign * -0.18, 3, "Y"))
            b.box("yoke_trim", chest + Vector((sign * 0.135, -0.145, 0.13)), (0.075, 0.024, 0.15),
                  "bronze", "chest")
        # Bronze waist band
        b.loft("lino_band", [
            (chest + Vector((0, 0, -0.11)), 0.220, 0.174),
            (chest + Vector((0, 0, -0.06)), 0.222, 0.176),
        ], "bronze", "chest", seg=seg)

    elif cuirass in ("muscle_bronze", "muscle_gold"):
        mat = "bronze_bright" if cuirass == "muscle_gold" else "bronze"
        b.loft("cuirass", [
            (spine + Vector((0, 0, -0.02)), 0.204, 0.162),
            (chest + Vector((0, 0, -0.06)), 0.214, 0.170),
            (chest + Vector((0, 0, 0.08)), 0.232, 0.182),
            (chest + Vector((0, 0, 0.19)), 0.222, 0.170),
        ], mat, "chest", seg=seg, cap0=True, cap1=True)
        # Sculpted pectorals (subtle anatomical relief)
        for sign in (-1, 1):
            b.sphere("pectoral", chest + Vector((sign * 0.080, -0.152, 0.095)), 0.072, mat, "chest",
                     seg=8, rings=4, squash=(1.15, 0.24, 0.78))
            b.box("shoulder_plate", chest + Vector((sign * 0.15, 0.0, 0.205)), (0.11, 0.22, 0.036),
                  "gold" if cuirass == "muscle_gold" else mat, "chest",
                  rot=Matrix.Rotation(sign * -0.22, 3, "Y"))

    elif cuirass in ("scale_bronze", "scale_iron", "cataphract_scale", "royal_scale"):
        s_mat = {"scale_bronze": "scale_bronze", "scale_iron": "scale_iron",
                 "cataphract_scale": "scale_iron", "royal_scale": "gold"}[cuirass]
        # Overlapping lamellar/scale tiers for crisp silhouette
        tiers = 4 if cuirass == "cataphract_scale" else 3
        for idx in range(tiers):
            z0 = chest.z - 0.12 + idx * (0.30 / tiers)
            z1 = z0 + (0.31 / tiers)
            r = 0.215 + 0.015 * math.sin(PI * idx / max(1, tiers - 1))
            b.loft("scale_tier", [
                (Vector((0, 0, z0)), r + 0.008, (r + 0.008) * 0.80),
                (Vector((0, 0, z1)), r, r * 0.80),
            ], s_mat, "chest", seg=seg)
        if cuirass in ("cataphract_scale", "royal_scale"):
            # Tall armored gorget / collar
            b.loft("gorget", [
                (neck + Vector((0, 0, -0.05)), 0.115, 0.110),
                (neck + Vector((0, 0, 0.02)), 0.100, 0.096),
            ], "steel" if cuirass == "cataphract_scale" else "gold", "chest", seg=10)
            for sign in (-1, 1):
                b.box("pauldron", chest + Vector((sign * 0.20, 0.0, 0.19)), (0.12, 0.18, 0.06),
                      "steel" if cuirass == "cataphract_scale" else "gold", "chest",
                      rot=Matrix.Rotation(sign * -0.35, 3, "Y"))

    elif cuirass == "linen_jerkin":
        b.loft("jerkin", [
            (chest + Vector((0, 0, -0.10)), 0.212, 0.168),
            (chest + Vector((0, 0, 0.06)), 0.222, 0.174),
            (chest + Vector((0, 0, 0.18)), 0.212, 0.164),
        ], "linen", "chest", seg=seg)

    elif cuirass == "leather_vest":
        b.loft("vest", [
            (chest + Vector((0, 0, -0.09)), 0.210, 0.166),
            (chest + Vector((0, 0, 0.08)), 0.220, 0.172),
            (chest + Vector((0, 0, 0.18)), 0.208, 0.162),
        ], "leather", "chest", seg=seg)

    elif cuirass == "parthian_tunic":
        # Embroidered central chest panel (distinctive Iranian V-band)
        b.box("chest_band", chest + Vector((0, -0.162, 0.05)), (0.075, 0.020, 0.28), "gold", "chest")

    # Cloak
    cloak_mat = spec.get("cloak")
    if cloak_mat:
        top_z = neck.z - 0.03
        bot_z = hips.z - (0.35 if mounted else 0.52)
        back_top = chest.y + 0.17
        back_bot = chest.y + (0.42 if mounted else 0.28)
        rows = 3
        cols = 5
        grid = []
        for r in range(rows + 1):
            t = r / rows
            z = top_z + (bot_z - top_z) * t
            y = back_top + (back_bot - back_top) * (t ** 1.15)
            half_w = 0.21 + 0.13 * t
            row = []
            for c in range(cols + 1):
                u = -1.0 + 2.0 * c / cols
                curve_y = y - 0.04 * (1.0 - u * u)
                row.append(Vector((u * half_w, curve_y, z)))
            grid.append(row)
        b.patch("cloak", grid, cloak_mat, "chest", smooth=True)
        # Brooch clasps
        for sign in (-1, 1):
            b.sphere("clasp", chest + Vector((sign * 0.14, -0.08, 0.20)), 0.026, "gold", "chest",
                     seg=6, rings=3)


def build_arms(b, joints, spec):
    mounted = spec.get("mounted", False)
    seg = seg_for(mounted, 10, 8)
    skin = spec.get("skin", "skin")
    cuirass = spec.get("cuirass", "tunic_belted")
    long_sleeves = spec.get("faction") == "parthia"
    armored_arms = cuirass in ("cataphract_scale", "royal_scale")

    for side in ("L", "R"):
        shoulder = Vector(joints[f"upper_arm.{side}"])
        elbow = Vector(joints[f"forearm.{side}"])
        wrist = Vector(joints[f"hand.{side}"])

        up_mat = "scale_iron" if armored_arms else ("cloth" if long_sleeves else skin)
        fore_mat = "scale_iron" if armored_arms else ("cloth" if long_sleeves else skin)
        if cuirass == "royal_scale":
            up_mat, fore_mat = "gold", "scale_bronze"

        b.sphere("shoulder", shoulder + Vector((0, 0, 0.01)), 0.070,
                 "cloth" if not armored_arms else up_mat, f"upper_arm.{side}", seg=8, rings=4)
        b.tube("upper_arm", shoulder + Vector((0, 0, 0.01)), elbow, 0.066, 0.052,
               up_mat, f"upper_arm.{side}", seg=seg)
        if not long_sleeves:
            b.tube("sleeve", shoulder + Vector((0, 0, 0.04)), shoulder + Vector((0, 0, -0.10)),
                   0.076, 0.074, "cloth", f"upper_arm.{side}", seg=seg, cap=False)
        b.sphere("elbow", elbow, 0.050, up_mat, f"upper_arm.{side}", seg=8, rings=4)
        b.tube("forearm", elbow, wrist, 0.050, 0.036, fore_mat, f"forearm.{side}", seg=seg)
        # Hand (fist)
        b.sphere("hand", wrist + Vector((0, -0.01, -0.045)), 0.044, skin, f"hand.{side}",
                 seg=8, rings=4, squash=(0.9, 1.0, 1.15))


def build_head_and_helmet(b, joints, spec):
    mounted = spec.get("mounted", False)
    seg = seg_for(mounted, 14, 10)
    skin = spec.get("skin", "skin")
    neck = Vector(joints["head"])
    hc = neck + Vector((0, -0.01, 0.15))

    # Neck + sculpted skull
    b.loft("neck", [
        (neck + Vector((0, 0, -0.05)), 0.058, 0.060),
        (neck + Vector((0, -0.004, 0.06)), 0.052, 0.055),
    ], skin, "head", seg=10)
    b.loft("skull", [
        (hc + Vector((0, -0.005, -0.125)), 0.048, 0.058),
        (hc + Vector((0, -0.005, -0.060)), 0.078, 0.090),
        (hc + Vector((0, 0.0, 0.005)), 0.088, 0.100),
        (hc + Vector((0, 0.005, 0.075)), 0.086, 0.098),
        (hc + Vector((0, 0.006, 0.135)), 0.0, 0.0),
    ], skin, "head", seg=seg, cap0=True, tip1=True)

    # Facial features (nose, eyes, brow)
    b.tube("face", hc + Vector((0, -0.095, 0.016)), hc + Vector((0, -0.122, -0.025)),
           0.013, 0.018, skin, "head", seg=6)
    for sign in (-1, 1):
        b.box("face", hc + Vector((sign * 0.036, -0.096, 0.016)), (0.028, 0.012, 0.016), "dark", "head")

    # Beard (Strategos, Parthians)
    beard_mat = spec.get("beard")
    if beard_mat:
        b.loft("beard", [
            (hc + Vector((0, -0.055, -0.145)), 0.038, 0.034),
            (hc + Vector((0, -0.055, -0.085)), 0.068, 0.056),
            (hc + Vector((0, -0.040, -0.035)), 0.082, 0.062),
        ], beard_mat, "head", seg=10, cap0=True)

    helmet = spec.get("helmet", "none")
    c = hc + Vector((0, 0.004, 0))

    if helmet in ("corinthian", "corinthian_crest", "corinthian_transverse", "corinthian_general"):
        h_mat = "gold" if helmet == "corinthian_general" else "bronze_bright"
        # Iconic Corinthian dome + deep cheek/face plates + nasal bar
        b.loft("helmet", [
            (c + Vector((0, 0, -0.015)), 0.106, 0.120),
            (c + Vector((0, 0, 0.040)), 0.108, 0.122),
            (c + Vector((0, 0, 0.100)), 0.096, 0.110),
            (c + Vector((0, 0, 0.145)), 0.052, 0.060),
            (c + Vector((0, 0, 0.162)), 0.0, 0.0),
        ], h_mat, "head", seg=seg, tip1=True)
        # Nasal guard
        b.box("nasal", c + Vector((0, -0.120, -0.005)), (0.024, 0.022, 0.095), h_mat, "head")
        # Deep curved Corinthian cheek guards
        for sign in (-1, 1):
            if sign > 0:
                spans = [(0.015, -0.38 * PI, 0.08 * PI), (-0.045, -0.34 * PI, 0.02 * PI),
                         (-0.105, -0.26 * PI, -0.04 * PI)]
            else:
                spans = [(0.015, 0.92 * PI, 1.38 * PI), (-0.045, 0.98 * PI, 1.34 * PI),
                         (-0.105, 1.04 * PI, 1.26 * PI)]
            rows = [(z, 0.106 - 0.018 * (0.015 - z) / 0.12, 0.120 - 0.018 * (0.015 - z) / 0.12, p0, p1)
                    for z, p0, p1 in spans]
            arc_rows(b, "cheek", c, rows, h_mat, "head", seg=5)
        # Neck guard flare
        arc_rows(b, "neck_guard", c, [
            (0.010, 0.106, 0.120, 0.10 * PI, 0.90 * PI),
            (-0.075, 0.120, 0.138, 0.15 * PI, 0.85 * PI),
        ], h_mat, "head", seg=8)

        # Crests
        if helmet in ("corinthian_crest", "corinthian_general"):
            crest_mat = "cloth_bright"
            sections = []
            for i in range(7):
                t = -1 + 2 * i / 6
                base_z = 0.055 + 0.115 * (1 - 0.65 * t * t)
                h = 0.055 + 0.055 * (1 - t * t)
                sections.append((c + Vector((0, 0.015 + t * 0.14, base_z + h * 0.6)),
                                 0.026 + 0.008 * (1 - t * t), h))
            b.loft("crest", sections, crest_mat, "head", seg=8,
                   frame=(Vector((1, 0, 0)), Vector((0, 0, 1))), cap0=True, cap1=True)
            b.box("crest_holder", c + Vector((0, 0.0, 0.162)), (0.036, 0.11, 0.042), "bronze", "head")
            if helmet == "corinthian_general":
                # Extra dramatic flowing horsehair tail down the back
                b.tube("crest_tail", c + Vector((0, 0.15, 0.12)), c + Vector((0, 0.21, -0.06)),
                       0.034, 0.016, "cloth_bright", "head", seg=6)
        elif helmet == "corinthian_transverse":
            # Iconic Spartan transverse crest (left-to-right sweep)
            sections = []
            for i in range(7):
                t = -1 + 2 * i / 6
                base_z = 0.085 + 0.095 * (1 - 0.55 * t * t)
                h = 0.050 + 0.048 * (1 - t * t)
                sections.append((c + Vector((t * 0.175, 0.0, base_z + h * 0.6)),
                                 0.030, h))
            b.loft("crest", sections, "cloth_bright", "head", seg=8,
                   frame=(Vector((0, 1, 0)), Vector((0, 0, 1))), cap0=True, cap1=True)
            b.box("crest_holder", c + Vector((0, 0.0, 0.162)), (0.12, 0.036, 0.042), "gold", "head")

    elif helmet in ("boeotian", "boeotian_plume"):
        # Open-faced Greek cavalry Boeotian helmet with wide folded brim
        b.loft("helmet", [
            (c + Vector((0, 0, 0.025)), 0.104, 0.118),
            (c + Vector((0, 0, 0.090)), 0.098, 0.110),
            (c + Vector((0, 0, 0.145)), 0.054, 0.062),
            (c + Vector((0, 0, 0.162)), 0.0, 0.0),
        ], "bronze_bright", "head", seg=seg, tip1=True)
        b.loft("brim", [
            (c + Vector((0, 0.015, 0.002)), 0.142, 0.155),
            (c + Vector((0, 0.005, 0.030)), 0.106, 0.118),
        ], "bronze_bright", "head", seg=seg)
        if helmet == "boeotian_plume":
            b.tube("plume", c + Vector((0, 0.02, 0.16)), c + Vector((0, 0.18, 0.04)),
                   0.032, 0.016, "cloth_bright", "head", seg=6)

    elif helmet in ("pilos", "pilos_leather"):
        mat = "bronze" if helmet == "pilos" else "leather_light"
        b.loft("helmet", [
            (c + Vector((0, 0, 0.025)), 0.106, 0.118),
            (c + Vector((0, 0, 0.095)), 0.088, 0.098),
            (c + Vector((0, 0, 0.175)), 0.032, 0.036),
            (c + Vector((0, 0, 0.215)), 0.0, 0.0),
        ], mat, "head", seg=seg, tip1=True)
        b.loft("brim", [
            (c + Vector((0, 0, 0.018)), 0.115, 0.126),
            (c + Vector((0, 0, 0.035)), 0.106, 0.118),
        ], "bronze_dark" if helmet == "pilos" else "leather_dark", "head", seg=seg)

    elif helmet == "bashlyk":
        # Iconic Parthian soft pointed felt hood (bashlyk / Phrygian cap) with forward flop & ear flaps
        b.loft("bashlyk", [
            (c + Vector((0, 0.01, 0.020)), 0.102, 0.116),
            (c + Vector((0, 0.00, 0.090)), 0.094, 0.104),
            (c + Vector((0, -0.02, 0.165)), 0.062, 0.068),
            (c + Vector((0, -0.075, 0.225)), 0.032, 0.036),
            (c + Vector((0, -0.105, 0.195)), 0.0, 0.0),
        ], "cloth_bright", "head", seg=seg, tip1=True)
        # Ear/neck flaps
        for sign in (-1, 1):
            b.box("flap", c + Vector((sign * 0.096, 0.015, -0.055)), (0.026, 0.078, 0.145),
                  "cloth", "head")
        b.loft("headband", [
            (c + Vector((0, 0, 0.022)), 0.106, 0.120),
            (c + Vector((0, 0, 0.052)), 0.104, 0.118),
        ], "gold", "head", seg=seg)

    elif helmet == "cataphract_helm":
        # Heavy Parthian conical spangenhelm + mail aventail + iron faceplate
        b.loft("helmet", [
            (c + Vector((0, 0, 0.025)), 0.108, 0.120),
            (c + Vector((0, 0, 0.095)), 0.094, 0.104),
            (c + Vector((0, 0, 0.175)), 0.048, 0.054),
            (c + Vector((0, 0, 0.225)), 0.0, 0.0),
        ], "steel", "head", seg=seg, tip1=True)
        # Iron brow band & vertical spangen ribs
        b.loft("brow", [
            (c + Vector((0, 0, 0.015)), 0.114, 0.126),
            (c + Vector((0, 0, 0.045)), 0.110, 0.122),
        ], "bronze", "head", seg=seg)
        # Mail aventail draping around neck & chin
        b.loft("aventail", [
            (neck + Vector((0, 0.01, -0.04)), 0.118, 0.122),
            (c + Vector((0, 0.01, -0.06)), 0.110, 0.118),
            (c + Vector((0, 0.01, 0.018)), 0.108, 0.120),
        ], "mail", "head", seg=seg)
        # Top plume
        b.tube("plume", c + Vector((0, 0, 0.22)), c + Vector((0, 0.08, 0.29)),
               0.022, 0.008, "cloth_bright", "head", seg=6)

    elif helmet in ("spangen_plume", "royal_parthian"):
        h_mat = "gold" if helmet == "royal_parthian" else "steel"
        trim = "bronze_bright" if helmet == "royal_parthian" else "gold"
        b.loft("helmet", [
            (c + Vector((0, 0, 0.025)), 0.106, 0.118),
            (c + Vector((0, 0, 0.095)), 0.092, 0.102),
            (c + Vector((0, 0, 0.175)), 0.046, 0.052),
            (c + Vector((0, 0, 0.225)), 0.0, 0.0),
        ], h_mat, "head", seg=seg, tip1=True)
        b.loft("diadem", [
            (c + Vector((0, 0, 0.018)), 0.114, 0.126),
            (c + Vector((0, 0, 0.055)), 0.112, 0.124),
        ], "cloth_bright" if helmet == "royal_parthian" else trim, "head", seg=seg)
        # Neck curtain
        arc_rows(b, "neck_guard", c, [
            (0.020, 0.108, 0.120, 0.05 * PI, 0.95 * PI),
            (-0.085, 0.116, 0.128, 0.08 * PI, 0.92 * PI),
        ], "mail", "head", seg=8)
        # Flowing royal plume
        b.tube("plume", c + Vector((0, 0.0, 0.22)), c + Vector((0, 0.14, 0.27)),
               0.026, 0.012, "cloth_bright", "head", seg=6)
        b.tube("plume", c + Vector((0, 0.14, 0.27)), c + Vector((0, 0.22, 0.14)),
               0.020, 0.008, "cloth_bright", "head", seg=6)

    elif helmet == "median_tiara":
        b.loft("tiara", [
            (c + Vector((0, 0, 0.020)), 0.104, 0.116),
            (c + Vector((0, 0, 0.105)), 0.094, 0.104),
            (c + Vector((0, 0.02, 0.185)), 0.072, 0.078),
            (c + Vector((0, 0.03, 0.205)), 0.0, 0.0),
        ], "cloth", "head", seg=seg, tip1=True)
        b.loft("band", [
            (c + Vector((0, 0, 0.022)), 0.108, 0.120),
            (c + Vector((0, 0, 0.055)), 0.106, 0.118),
        ], "bronze", "head", seg=seg)
        arc_rows(b, "neck_flap", c, [
            (0.020, 0.104, 0.116, 0.05 * PI, 0.95 * PI),
            (-0.085, 0.112, 0.124, 0.10 * PI, 0.90 * PI),
        ], "cloth_dark", "head", seg=8)

    elif helmet == "turban":
        b.loft("turban", [
            (c + Vector((0, 0, 0.015)), 0.112, 0.124),
            (c + Vector((0, 0, 0.075)), 0.124, 0.136),
            (c + Vector((0, 0, 0.135)), 0.102, 0.112),
            (c + Vector((0, 0, 0.165)), 0.0, 0.0),
        ], "linen", "head", seg=seg, tip1=True)
        b.loft("turban_wrap", [
            (c + Vector((0, 0, 0.045)), 0.128, 0.140),
            (c + Vector((0, 0, 0.095)), 0.126, 0.138),
        ], "cloth", "head", seg=seg)


# --------------------------------------------------------------------------------------------
# Shields & Weapons
# --------------------------------------------------------------------------------------------

def build_round_shield(b, centre, radius, face_mat, rim_mat, boss_mat, bone, seg=14, dish=0.07):
    """Concave bronze-rimmed round shield (hoplon / cavalry shield) facing -Y."""
    # Outer dish surface + back surface
    b.loft("shield", [
        (centre + Vector((0, -dish, 0)), 0.0, 0.0),
        (centre + Vector((0, -dish * 0.72, 0)), radius * 0.55, radius * 0.55),
        (centre + Vector((0, -0.015, 0)), radius * 0.92, radius * 0.92),
        (centre + Vector((0, 0.0, 0)), radius, radius),
        (centre + Vector((0, 0.025, 0)), radius * 0.94, radius * 0.94),
        (centre + Vector((0, 0.020, 0)), 0.0, 0.0),
    ], face_mat, bone, seg=seg, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))),
        tip0=True, tip1=True)
    # Metallic rim ring
    b.loft("shield_rim", [
        (centre + Vector((0, -0.018, 0)), radius * 0.93, radius * 0.93),
        (centre + Vector((0, 0.0, 0)), radius * 1.03, radius * 1.03),
        (centre + Vector((0, 0.028, 0)), radius * 0.96, radius * 0.96),
    ], rim_mat, bone, seg=seg, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))))
    # Central boss / emblem
    b.sphere("shield_boss", centre + Vector((0, -dish - 0.01, 0)), radius * 0.22, boss_mat, bone,
             seg=8, rings=4, squash=(1.0, 0.55, 1.0))


def build_shield(b, joints, spec):
    shield = spec.get("shield", "none")
    if shield == "none":
        return
    hand_l = Vector(joints["hand.L"])
    c = hand_l + Vector((0.09, -0.10, 0.16))
    seg = 12 if spec.get("mounted") else 14

    if shield == "hoplon":
        build_round_shield(b, c, 0.44, "cloth_bright", "bronze_bright", "bronze", "hand.L", seg=seg)
    elif shield == "hoplon_bronze":
        build_round_shield(b, c, 0.45, "bronze_bright", "gold", "cloth_bright", "hand.L", seg=seg)
    elif shield == "hoplon_gold":
        build_round_shield(b, c, 0.46, "gold", "bronze_bright", "cloth_bright", "hand.L", seg=seg)
    elif shield == "round_bronze":
        build_round_shield(b, c, 0.34, "bronze_bright", "gold", "bronze", "hand.L", seg=seg, dish=0.05)
    elif shield == "round_greek":
        build_round_shield(b, c, 0.33, "cloth_bright", "bronze", "bronze_bright", "hand.L", seg=seg, dish=0.05)
    elif shield == "round_iron":
        build_round_shield(b, c, 0.34, "iron_dark", "steel", "bronze", "hand.L", seg=seg, dish=0.05)
    elif shield == "round_parthian":
        build_round_shield(b, c, 0.33, "cloth_bright", "gold", "gold", "hand.L", seg=seg, dish=0.05)
    elif shield == "round_gold":
        build_round_shield(b, c, 0.38, "gold", "cloth_bright", "bronze_bright", "hand.L", seg=seg, dish=0.06)
    elif shield == "buckler":
        build_round_shield(b, c + Vector((0, 0.02, -0.02)), 0.25, "leather", "iron", "iron", "hand.L",
                           seg=10, dish=0.04)
    elif shield == "pelta":
        # Crescent Thracian/Greek pelta shield
        grid = []
        for r in range(3):
            rad = 0.18 + 0.16 * (r / 2.0)
            row = []
            for s in range(9):
                phi = -0.15 * PI + 1.30 * PI * (s / 8.0)  # crescent arc (open on top)
                y_off = -0.04 * math.sin(PI * r / 2.0)
                row.append(c + Vector((math.cos(phi) * rad, y_off, -math.sin(phi) * rad)))
            grid.append(row)
        b.patch("pelta", grid, "wicker", "hand.L", smooth=True)
        b.sphere("pelta_boss", c + Vector((0, -0.05, -0.10)), 0.055, "bronze", "hand.L",
                 seg=8, rings=4, squash=(1.0, 0.5, 1.0))
    elif shield == "gerron":
        # Tall Persian/Median wicker-and-leather oval/rectangular shield
        b.loft("gerron", [
            (c + Vector((0, -0.04, 0)), 0.0, 0.0),
            (c + Vector((0, -0.02, 0)), 0.30, 0.48),
            (c + Vector((0, 0.02, 0)), 0.32, 0.50),
            (c + Vector((0, 0.03, 0)), 0.0, 0.0),
        ], "wicker", "hand.L", seg=12, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))),
            tip0=True, tip1=True)
        b.loft("gerron_rim", [
            (c + Vector((0, -0.02, 0)), 0.31, 0.49),
            (c + Vector((0, 0.025, 0)), 0.33, 0.51),
        ], "leather_dark", "hand.L", seg=12, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))))
        b.sphere("gerron_boss", c + Vector((0, -0.055, 0)), 0.085, "bronze", "hand.L",
                 seg=8, rings=4, squash=(1.0, 0.5, 1.0))


def build_weapon(b, joints, spec):
    weapon = spec.get("weapon", "spear")
    hand_r = Vector(joints["hand.R"])
    hand_l = Vector(joints["hand.L"])
    hips = Vector(joints["hips"])

    if weapon in ("spear", "lance", "kontos"):
        length_up = {"spear": 1.38, "lance": 1.72, "kontos": 2.10}[weapon]
        length_dn = {"spear": 0.90, "lance": 0.85, "kontos": 0.95}[weapon]
        r = 0.022 if weapon == "kontos" else 0.019
        p0 = hand_r + Vector((0, 0.02, -length_dn))
        p1 = hand_r + Vector((0, -0.02, length_up))
        b.tube("weapon_shaft", p0, p1, r, r, "wood", "hand.R", seg=6)
        # Leaf-shaped spearhead
        b.loft("weapon_head", [
            (p1, r * 1.1, r * 1.1),
            (p1 + Vector((0, 0, 0.08)), 0.038, 0.014),
            (p1 + Vector((0, 0, 0.34)), 0.0, 0.0),
        ], "steel", "hand.R", seg=6, tip1=True)
        # Bronze sauroter (butt-spike)
        b.loft("weapon_butt", [
            (p0, r * 1.1, r * 1.1),
            (p0 + Vector((0, 0, -0.14)), 0.0, 0.0),
        ], "bronze", "hand.R", seg=6, tip1=True)

    elif weapon == "javelin":
        p0 = hand_r + Vector((0, 0.02, -0.58))
        p1 = hand_r + Vector((0, -0.02, 0.92))
        b.tube("weapon_shaft", p0, p1, 0.014, 0.014, "wood", "hand.R", seg=6)
        b.loft("weapon_head", [
            (p1, 0.018, 0.012),
            (p1 + Vector((0, 0, 0.22)), 0.0, 0.0),
        ], "iron", "hand.R", seg=6, tip1=True)
        if spec.get("spare_javelins"):
            for dx in (-0.03, 0.03):
                j0 = hand_l + Vector((dx, 0.05, -0.42))
                j1 = hand_l + Vector((dx, 0.02, 0.78))
                b.tube("spare_jav", j0, j1, 0.011, 0.011, "wood", "hand.L", seg=5)

    elif weapon in ("kopis", "shamshir"):
        # Curved blade (Greek kopis / Parthian shamshir)
        b.tube("grip", hand_r + Vector((0, 0, -0.07)), hand_r + Vector((0, 0, 0.09)),
               0.020, 0.020, "leather_dark", "hand.R", seg=6)
        b.box("guard", hand_r + Vector((0, 0, 0.10)), (0.045, 0.13, 0.024), "gold", "hand.R")
        b.sphere("pommel", hand_r + Vector((0, 0, -0.085)), 0.028, "gold", "hand.R", seg=6, rings=3)
        curve = -0.08 if weapon == "kopis" else 0.11
        b.loft("blade", [
            (hand_r + Vector((0, 0.0, 0.11)), 0.012, 0.036),
            (hand_r + Vector((0, curve * 0.4, 0.36)), 0.012, 0.044 if weapon == "kopis" else 0.034),
            (hand_r + Vector((0, curve, 0.62)), 0.008, 0.032),
            (hand_r + Vector((0, curve * 1.15, 0.78)), 0.0, 0.0),
        ], "steel", "hand.R", seg=6, tip1=True)

    elif weapon == "sagaris":
        # Eastern sagaris battle-axe (curved axe blade + rear piercing spike)
        p0 = hand_r + Vector((0, 0, -0.22))
        p1 = hand_r + Vector((0, 0, 0.66))
        b.tube("axe_haft", p0, p1, 0.018, 0.018, "dark_wood", "hand.R", seg=6)
        b.box("axe_socket", p1 + Vector((0, 0, -0.03)), (0.045, 0.055, 0.075), "iron", "hand.R")
        b.box("axe_blade", p1 + Vector((0, -0.10, -0.02)), (0.018, 0.16, 0.15), "steel", "hand.R")
        b.loft("axe_spike", [
            (p1 + Vector((0, 0.025, -0.03)), 0.018, 0.024),
            (p1 + Vector((0, 0.16, -0.03)), 0.0, 0.0),
        ], "steel", "hand.R", seg=5, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))), tip1=True)

    elif weapon in ("bow", "recurve_bow"):
        c = hand_l + Vector((0.02, -0.10, 0.04))
        recurve = weapon == "recurve_bow"
        span = 0.56 if recurve else 0.60
        pts = []
        n = 8
        for i in range(n + 1):
            t = -1.0 + 2.0 * i / n
            if recurve:
                # Classic double-curved Parthian composite bow profile
                y = -0.14 * math.cos(PI * 0.5 * t) + 0.055 * math.cos(1.5 * PI * t)
            else:
                y = -0.17 * (1.0 - t * t)
            pts.append(c + Vector((0, y, t * span)))
        for p_a, p_b in zip(pts, pts[1:]):
            b.tube("bow", p_a, p_b, 0.016, 0.015, "dark_wood" if recurve else "wood", "hand.L", seg=5)
        b.tube("bowstring", pts[0], pts[-1], 0.005, 0.005, "linen", "hand.L", seg=4)
        # Nocked arrow in right hand
        b.tube("arrow", hand_r + Vector((0, 0.18, 0.02)), hand_r + Vector((0, -0.42, 0.02)),
               0.007, 0.007, "wood", "hand.R", seg=4)

    # Optional quiver / gorytos
    if spec.get("quiver"):
        q_top = hips + Vector((0.18, 0.12, 0.06))
        q_bot = hips + Vector((0.20, 0.22, -0.34))
        b.tube("quiver", q_bot, q_top, 0.048, 0.058, "leather", "hips", seg=8)
        for dx, dy in ((-0.018, -0.01), (0.018, 0.01), (0.0, 0.018)):
            b.tube("quiver_arrow", q_top + Vector((dx, dy, -0.02)), q_top + Vector((dx, dy - 0.03, 0.11)),
                   0.008, 0.014, "feather", "hips", seg=4)

    # Optional sidearm scabbard
    if spec.get("scabbard") and not spec.get("mounted"):
        s0 = hips + Vector((0.21, 0.04, 0.02))
        s1 = hips + Vector((0.23, 0.26, -0.42))
        b.tube("scabbard", s0, s1, 0.026, 0.020, "leather_dark", "hips", seg=6)
        b.sphere("scabbard_pommel", s0 + Vector((0, -0.04, 0.06)), 0.024, "bronze", "hips", seg=6, rings=3)


# --------------------------------------------------------------------------------------------
# Sculpted Warhorse + Barding (Light / Half / Full Cataphract)
# --------------------------------------------------------------------------------------------

def build_horse(b, joints, spec):
    coat = spec.get("horse", "horse_bay")
    armor = spec.get("horse_armor", "none")
    body = Vector(joints["horse_body"])
    neck_base = Vector(joints["horse_neck"])
    head_base = Vector(joints["horse_head"])
    tail = Vector(joints["horse_tail"])

    # Sculpted barrel (chest, waist, croup)
    b.loft("horse_barrel", [
        (body + Vector((0, 0.78, -0.04)), 0.16, 0.18),
        (body + Vector((0, 0.56, 0.02)), 0.29, 0.28),
        (body + Vector((0, 0.10, -0.02)), 0.28, 0.27),
        (body + Vector((0, -0.42, 0.02)), 0.29, 0.29),
        (body + Vector((0, -0.68, -0.02)), 0.20, 0.22),
        (body + Vector((0, -0.78, -0.05)), 0.0, 0.0),
    ], coat, "horse_body", seg=10, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))),
        cap0=True, tip1=True)

    # Arched neck
    neck_mid = (neck_base + head_base) * 0.5 + Vector((0, 0.04, 0.07))
    b.tube("horse_neck", neck_base + Vector((0, 0.12, -0.10)), neck_mid, 0.21, 0.16,
           coat, "horse_neck", seg=8, squash=(0.74, 1.0))
    b.tube("horse_neck", neck_mid, head_base + Vector((0, 0.02, -0.04)), 0.16, 0.125,
           coat, "horse_neck", seg=8, squash=(0.74, 1.0))

    # Sculpted head + muzzle + ears
    b.loft("horse_head", [
        (head_base + Vector((0, 0.06, 0.02)), 0.115, 0.135),
        (head_base + Vector((0, -0.14, -0.04)), 0.098, 0.112),
        (head_base + Vector((0, -0.36, -0.12)), 0.068, 0.078),
        (head_base + Vector((0, -0.44, -0.15)), 0.054, 0.062),
    ], coat, "horse_head", seg=8, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))),
        cap0=True, cap1=True)
    for sign in (-1, 1):
        b.loft("horse_ear", [
            (head_base + Vector((sign * 0.065, 0.02, 0.10)), 0.028, 0.032),
            (head_base + Vector((sign * 0.085, 0.04, 0.23)), 0.0, 0.0),
        ], coat, "horse_head", seg=5, tip1=True)

    # Mane (follows neck crest smoothly) & Tail
    mane_a = neck_base + Vector((0, 0.16, 0.14))
    mane_b = neck_mid + Vector((0, 0.12, 0.14))
    mane_c = head_base + Vector((0, 0.10, 0.10))
    b.tube("mane", mane_a, mane_b, 0.048, 0.044, "mane", "horse_neck", seg=6, squash=(0.55, 1.0))
    b.tube("mane", mane_b, mane_c, 0.044, 0.032, "mane", "horse_neck", seg=6, squash=(0.55, 1.0))
    t_mid = tail + Vector((0, 0.17, -0.26))
    b.tube("tail", tail, t_mid, 0.062, 0.048, "mane", "horse_tail", seg=6)
    b.tube("tail", t_mid, t_mid + Vector((0, 0.07, -0.36)), 0.048, 0.020, "mane", "horse_tail", seg=6)

    # Legs + Hooves
    for prefix in ("fl", "fr", "hl", "hr"):
        upper = Vector(joints[f"horse_{prefix}_u"])
        lower = Vector(joints[f"horse_{prefix}_l"])
        hoof = lower + Vector((0, 0.02 if prefix.startswith("f") else -0.08, -0.52))
        b.sphere("horse_hip", upper + Vector((0, 0, 0.08)), 0.098, coat, f"horse_{prefix}_u", seg=7, rings=4)
        b.tube("horse_leg", upper + Vector((0, 0, 0.08)), lower, 0.095, 0.060,
               coat, f"horse_{prefix}_u", seg=7)
        b.sphere("horse_knee", lower, 0.058, coat, f"horse_{prefix}_u", seg=6, rings=3)
        b.tube("horse_leg", lower, hoof, 0.056, 0.042, coat, f"horse_{prefix}_l", seg=7)
        b.tube("hoof", hoof, hoof + Vector((0, -0.02, -0.08)), 0.056, 0.066,
               "dark", f"horse_{prefix}_l", seg=7)

    # Saddle + Curved Draped Saddle Cloth + Bridle
    b.box("saddle", body + Vector((0, 0.02, 0.27)), (0.38, 0.56, 0.09), "leather_dark", "horse_body")
    # Draped saddle cloth wrapping over the horse's barrel
    b.loft("saddle_cloth", [
        (body + Vector((0, 0.38, -0.01)), 0.305, 0.295),
        (body + Vector((0, 0.04, -0.01)), 0.305, 0.295),
        (body + Vector((0, -0.32, -0.01)), 0.305, 0.295),
    ], "cloth_bright", "horse_body", seg=12, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))))
    b.tube("bridle", head_base + Vector((0, -0.12, -0.05)), head_base + Vector((0, -0.17, -0.07)),
           0.115, 0.112, "leather", "horse_head", seg=8, cap=False)

    # Horse Barding
    if armor in ("half", "full_cataphract"):
        b_mat = "scale_iron" if armor == "full_cataphract" else "bronze"
        # Chamfron (armored horse face plate)
        b.box("chamfron", head_base + Vector((0, -0.22, -0.01)), (0.140, 0.34, 0.068),
              "steel" if armor == "full_cataphract" else "bronze_bright", "horse_head",
              rot=Matrix.Rotation(0.32, 3, "X"))
        # Peytral (armored chest apron)
        b.loft("peytral", [
            (body + Vector((0, -0.52, -0.18)), 0.31, 0.26),
            (body + Vector((0, -0.60, 0.02)), 0.32, 0.26),
            (body + Vector((0, -0.66, 0.18)), 0.25, 0.21),
        ], b_mat, "horse_body", seg=10, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))))

    if armor == "full_cataphract":
        # Full Parthian cataphract horse armor: scale crinet (neck) + contoured barrel barding & croup
        b.tube("crinet", neck_base + Vector((0, 0.10, -0.06)), head_base + Vector((0, 0.03, -0.04)),
               0.222, 0.142, "scale_iron", "horse_neck", seg=8, squash=(0.76, 1.0), cap=False)
        b.loft("barding_barrel", [
            (body + Vector((0, 0.78, -0.06)), 0.20, 0.22),
            (body + Vector((0, 0.56, -0.03)), 0.32, 0.32),
            (body + Vector((0, 0.08, -0.04)), 0.32, 0.32),
            (body + Vector((0, -0.44, -0.03)), 0.32, 0.32),
            (body + Vector((0, -0.64, -0.05)), 0.24, 0.25),
        ], "scale_iron", "horse_body", seg=12, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))))
        # Gold trim band along lower barding edge
        for sign in (-1, 1):
            b.tube("barding_trim", body + Vector((sign * 0.29, -0.54, -0.26)),
                   body + Vector((sign * 0.29, 0.62, -0.26)), 0.024, 0.024,
                   "bronze", "horse_body", seg=6)


# --------------------------------------------------------------------------------------------
# Scene Assembly & Export
# --------------------------------------------------------------------------------------------

def build_scene(unit, spec):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    builder = hd_builder.HDBuilder()
    mounted = spec.get("mounted", False)
    joints = gu.mounted_joints() if mounted else gu.infantry_joints()

    build_legs(builder, joints, spec)
    build_torso_and_armor(builder, joints, spec)
    build_arms(builder, joints, spec)
    build_head_and_helmet(builder, joints, spec)
    build_shield(builder, joints, spec)
    build_weapon(builder, joints, spec)

    all_joints = dict(joints)
    parents = dict(gu.HUMAN_PARENTS)
    if mounted:
        horse = gu.horse_joints()
        build_horse(builder, horse, spec)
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
    return body, rig, builder


def anim_spec(spec):
    """Map extended weapon names to generate_units.py clip archetypes."""
    mapped = dict(spec)
    w = spec.get("weapon", "spear")
    mapped["weapon"] = {
        "kontos": "lance",
        "recurve_bow": "bow",
        "shamshir": "kopis",
        "sagaris": "axe",
    }.get(w, w)
    return mapped


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    out_dir = Path(args[0])
    selected = args[1:] or list(ALL_UNITS)
    for unit in selected:
        spec = ALL_UNITS[unit]
        body, rig, builder = build_scene(unit, spec)
        body.data.calc_loop_triangles()
        tris = len(body.data.loop_triangles)
        assert tris <= MAX_TRIS, f"{unit} exceeded poly budget: {tris} > {MAX_TRIS}"
        gu.animate(rig, anim_spec(spec))
        path = gu.export(unit, out_dir / unit)
        print(f"UNIT {unit:24s} tris={tris:4d} verts={len(body.data.vertices):4d} "
              f"bones={len(rig.data.bones):2d} mats={len(body.data.materials):2d} -> {path}",
              flush=True)


if __name__ == "__main__":
    main()
