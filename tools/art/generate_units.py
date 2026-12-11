"""Generate low-poly Ancient Warfare unit rigs (all factions) and export them as glTF.

Every unit is built from parametric parts on a shared skeleton, with per-unit equipment
(helmet, armour, shield, weapon, cloak) and procedurally authored idle/walk/attack clips.
The output matches the supplied Roman rigs: one mesh bound to one armature, three clips
pushed to NLA tracks, flat palette materials (a material whose name contains "cloth" or
"red" is team-tinted by the runtime shader).

Usage:
  blender -b --python tools/art/generate_units.py -- <out_dir> [unit ...]
"""
import math
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

# --------------------------------------------------------------------------------------------
# Palette
# --------------------------------------------------------------------------------------------

PALETTE = {
    "skin": (0.62, 0.45, 0.33),
    "skin_dark": (0.50, 0.35, 0.25),
    "leather": (0.30, 0.18, 0.09),
    "leather_light": (0.45, 0.31, 0.18),
    "iron": (0.44, 0.45, 0.48),
    "steel": (0.58, 0.60, 0.64),
    "bronze": (0.68, 0.50, 0.16),
    "gold": (0.80, 0.62, 0.22),
    "wood": (0.38, 0.26, 0.13),
    "dark_wood": (0.25, 0.16, 0.08),
    "cloth": (0.55, 0.50, 0.42),        # team-tinted by the runtime
    "cloth_dark": (0.32, 0.29, 0.25),   # team-tinted, darker trim
    "linen": (0.78, 0.74, 0.64),
    "mail": (0.22, 0.23, 0.26),
    "scale": (0.52, 0.45, 0.30),
    "hair_dark": (0.16, 0.11, 0.07),
    "hair_blond": (0.66, 0.52, 0.26),
    "hair_red": (0.45, 0.20, 0.10),
    "hair_gray": (0.55, 0.54, 0.52),
    "horse_bay": (0.33, 0.20, 0.12),
    "horse_dark": (0.16, 0.12, 0.10),
    "horse_gray": (0.55, 0.53, 0.50),
    "horse_dun": (0.52, 0.40, 0.24),
    "mane": (0.10, 0.08, 0.07),
    "dark": (0.05, 0.05, 0.05),
    "white": (0.85, 0.83, 0.78),
    "wolf_fur": (0.26, 0.24, 0.22),
}

# Extra roundness for every primitive; 1.0 keeps the original silhouette, 1.3 spends the spare
# triangle budget (the bake allows 3,000 per pose) on smoother limbs, heads and shields.
SEG_SCALE = 1.3

# --------------------------------------------------------------------------------------------
# Unit specifications
# --------------------------------------------------------------------------------------------

UNITS = {
    # ---- Carthage ----
    "libyan_spearmen": dict(faction="carthage", helmet="punic", cuirass="scale", shield="round",
                            weapon="spear", skirt="tunic", hair="hair_dark"),
    "sacred_band": dict(faction="carthage", helmet="punic_crest", cuirass="bronze", shield="round_large",
                        weapon="spear", skirt="pteruges", cloak="white", hair="hair_dark"),
    "balearic_slingers": dict(faction="carthage", helmet="none", cuirass="bare", shield="none",
                              weapon="sling", skirt="tunic", light=True, hair="hair_dark"),
    "hannibal": dict(faction="carthage", helmet="punic_crest", cuirass="bronze", shield="round_large",
                     weapon="kopis", skirt="pteruges", cloak="cloth", general=True, hair="hair_dark"),
    "numidian_cavalry": dict(faction="carthage", mounted=True, helmet="cap", cuirass="bare",
                             shield="round_small", weapon="lance", skirt="tunic", light=True,
                             horse="horse_dun", hair="hair_dark"),
    "iberian_swordsmen": dict(faction="carthage", helmet="cap", cuirass="mail", shield="round_small",
                              weapon="kopis", skirt="tunic", hair="hair_dark"),
    "phoenician_archers": dict(faction="carthage", helmet="punic", cuirass="linen", shield="none",
                               weapon="bow", skirt="tunic", light=True, hair="hair_dark"),
    "carthaginian_cavalry": dict(faction="carthage", mounted=True, helmet="punic", cuirass="mail",
                                 shield="round", weapon="lance", skirt="tunic", cloak="white",
                                 horse="horse_dark", hair="hair_dark"),
    # ---- Gauls ----
    "gallic_warrior": dict(faction="gauls", helmet="horned", cuirass="mail", shield="oval",
                           weapon="long_sword", skirt="trousers", cloak="cloth_dark", hair="hair_red"),
    "gaesatae": dict(faction="gauls", helmet="none", cuirass="bare", shield="none",
                     weapon="axe", skirt="trousers", light=True, hair="hair_blond", beard="hair_blond"),
    "gallic_archers": dict(faction="gauls", helmet="hood", cuirass="bare", shield="none",
                           weapon="bow", skirt="trousers", light=True, hair="hair_red"),
    "gallic_slingers": dict(faction="gauls", helmet="hood", cuirass="bare", shield="none",
                            weapon="sling", skirt="trousers", light=True, hair="hair_blond"),
    "chieftain": dict(faction="gauls", helmet="horned_crest", cuirass="mail", shield="oval",
                      weapon="long_sword", skirt="trousers", cloak="cloth", general=True,
                      hair="hair_red", beard="hair_red"),
    "gallic_cavalry": dict(faction="gauls", mounted=True, helmet="horned", cuirass="mail",
                           shield="oval", weapon="lance", skirt="trousers", cloak="cloth_dark",
                           horse="horse_bay", hair="hair_red"),
    "gallic_spearmen": dict(faction="gauls", helmet="cap", cuirass="linen", shield="oval",
                            weapon="spear", skirt="trousers", hair="hair_blond", beard="hair_blond"),
    "gallic_noble_cavalry": dict(faction="gauls", mounted=True, helmet="horned", cuirass="bronze",
                                 shield="round", weapon="lance", skirt="trousers", cloak="white",
                                 horse="horse_gray", hair="hair_blond", beard="hair_blond"),
    # ---- Greeks ----
    "hoplite": dict(faction="greeks", helmet="corinthian", cuirass="linothorax", shield="hoplon",
                    weapon="spear", skirt="pteruges", hair="hair_dark"),
    "spartan_royal_guard": dict(faction="greeks", helmet="corinthian_transverse", cuirass="bronze",
                                shield="hoplon", weapon="spear", skirt="pteruges", cloak="cloth",
                                hair="hair_dark"),
    "peltast": dict(faction="greeks", helmet="cap", cuirass="linen", shield="pelta",
                    weapon="javelin", skirt="tunic", light=True, hair="hair_dark"),
    "strategos": dict(faction="greeks", helmet="corinthian_crest", cuirass="bronze", shield="hoplon",
                      weapon="kopis", skirt="pteruges", cloak="cloth", general=True, hair="hair_gray",
                      beard="hair_gray"),
    "companion_cavalry": dict(faction="greeks", mounted=True, helmet="corinthian", cuirass="bronze",
                              shield="round", weapon="lance", skirt="pteruges", cloak="cloth",
                              horse="horse_dark", hair="hair_dark"),
    "thessalian_cavalry": dict(faction="greeks", mounted=True, helmet="corinthian", cuirass="linothorax",
                               shield="round", weapon="lance", skirt="pteruges", cloak="cloth",
                               horse="horse_gray", hair="hair_dark"),
    "greek_archers": dict(faction="greeks", helmet="cap", cuirass="linen", shield="none",
                          weapon="bow", skirt="tunic", light=True, hair="hair_dark"),
    "greek_heavy_cavalry": dict(faction="greeks", mounted=True, helmet="corinthian", cuirass="scale",
                                shield="round_large", weapon="lance", skirt="pteruges",
                                horse="horse_bay", hair="hair_dark"),
    # ---- Rome (regenerated in the shared style; the supplied rigs stay in ../roman-units) ----
    "equites": dict(faction="rome", mounted=True, helmet="montefortino", cuirass="mail",
                    shield="round", weapon="lance", skirt="tunic", cloak="cloth",
                    horse="horse_bay", hair="hair_dark"),
    "legionary": dict(faction="rome", helmet="montefortino", cuirass="segmentata", shield="scutum",
                      weapon="gladius", skirt="pteruges", pilum=True, hair="hair_dark"),
    "triarii": dict(faction="rome", helmet="montefortino", cuirass="mail", shield="scutum",
                    weapon="spear", skirt="pteruges", pilum=True, hair="hair_gray"),
    "velites": dict(faction="rome", helmet="wolf_cap", cuirass="bare", shield="round_small",
                    weapon="javelin", skirt="tunic", light=True, hair="hair_dark"),
    "centurion": dict(faction="rome", helmet="montefortino_transverse", cuirass="bronze",
                      shield="scutum", weapon="gladius", skirt="pteruges", cloak="cloth",
                      general=True, pilum=True, hair="hair_gray"),
    "militia": dict(faction="rome", helmet="cap", cuirass="linen", shield="round",
                    weapon="spear", skirt="tunic", light=True, hair="hair_dark"),
    "sagittarii": dict(faction="rome", helmet="cap", cuirass="mail", shield="none",
                       weapon="bow", skirt="tunic", light=True, hair="hair_dark"),
    "hastati": dict(faction="rome", helmet="montefortino", cuirass="bronze", shield="scutum",
                    weapon="spear", skirt="pteruges", hair="hair_dark"),
    "auxilia": dict(faction="rome", helmet="cap", cuirass="mail", shield="round",
                    weapon="javelin", skirt="tunic", light=True, hair="hair_dark"),
}

# --------------------------------------------------------------------------------------------
# Mesh builder
# --------------------------------------------------------------------------------------------


class Builder:
    """Accumulates flat-shaded parts; every vertex is bound to exactly one bone."""

    def __init__(self):
        self.verts = []
        self.faces = []
        self.face_mats = []
        self.weights = []

    def add(self, points, faces, mat, bone):
        base = len(self.verts)
        self.verts.extend(tuple(p) for p in points)
        self.weights.extend([bone] * len(points))
        for face in faces:
            self.faces.append(tuple(base + i for i in face))
            self.face_mats.append(mat)

    @staticmethod
    def basis(axis):
        axis = Vector(axis).normalized()
        helper = Vector((0, 1, 0)) if abs(axis.y) < 0.9 else Vector((1, 0, 0))
        u = axis.cross(helper).normalized()
        v = axis.cross(u).normalized()
        return axis, u, v

    def tube(self, p0, p1, r0, r1, mat, bone, seg=10, squash=(1.0, 1.0), cap0=True, cap1=True):
        seg = max(6, int(round(seg * SEG_SCALE)))
        p0, p1 = Vector(p0), Vector(p1)
        axis, u, v = self.basis(p1 - p0)
        ring0, ring1 = [], []
        for s in range(seg):
            phi = 2 * math.pi * s / seg
            offset = (u * math.cos(phi) * squash[0] + v * math.sin(phi) * squash[1])
            ring0.append(p0 + offset * r0)
            ring1.append(p1 + offset * r1)
        if r1 <= 1e-6:  # cone: single apex instead of a collapsed ring
            points = ring0 + [p1]
            apex = len(points) - 1
            faces = [(s, (s + 1) % seg, apex) for s in range(seg)]
            if cap0:
                points.append(p0)
                centre = len(points) - 1
                faces += [(centre, (s + 1) % seg, s) for s in range(seg)]
            self.add(points, faces, mat, bone)
            return
        points = ring0 + ring1
        faces = []
        for s in range(seg):
            s1 = (s + 1) % seg
            faces.append((s, s1, seg + s1))
            faces.append((s, seg + s1, seg + s))
        if cap0:
            points.append(p0)
            centre = len(points) - 1
            for s in range(seg):
                faces.append((centre, (s + 1) % seg, s))
        if cap1:
            points.append(p1)
            centre = len(points) - 1
            for s in range(seg):
                faces.append((centre, seg + s, seg + (s + 1) % seg))
        self.add(points, faces, mat, bone)

    def box(self, centre, size, mat, bone, rot=None):
        centre = Vector(centre)
        half = Vector(size) * 0.5
        rot = rot or Matrix.Identity(3)
        corners = []
        for dx in (-1, 1):
            for dy in (-1, 1):
                for dz in (-1, 1):
                    corners.append(centre + rot @ Vector((dx * half.x, dy * half.y, dz * half.z)))
        faces = [
            (0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1),
            (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3),
        ]
        self.add(corners, faces, mat, bone)

    def dome(self, centre, radius, mat, bone, seg=10, rings=3, squash=(1.0, 1.0), height=1.0):
        seg = max(6, int(round(seg * SEG_SCALE)))
        rings = max(2, int(round(rings * SEG_SCALE)))
        centre = Vector(centre)
        points, faces = [], []
        for r in range(rings):
            theta = (math.pi / 2) * r / rings
            ring_radius = radius * math.cos(theta)
            z = radius * height * math.sin(theta)
            for s in range(seg):
                phi = 2 * math.pi * s / seg
                points.append(centre + Vector((math.cos(phi) * ring_radius * squash[0],
                                               math.sin(phi) * ring_radius * squash[1], z)))
        points.append(centre + Vector((0, 0, radius * height)))
        apex = len(points) - 1
        for r in range(rings - 1):
            for s in range(seg):
                s1 = (s + 1) % seg
                a, b = r * seg + s, r * seg + s1
                c, d = (r + 1) * seg + s1, (r + 1) * seg + s
                faces.append((a, b, c))
                faces.append((a, c, d))
        for s in range(seg):
            faces.append(((rings - 1) * seg + s, (rings - 1) * seg + (s + 1) % seg, apex))
        self.add(points, faces, mat, bone)

    def disc(self, centre, rx, ry, mat, bone, seg=14, thickness=0.03, boss=None, boss_mat="bronze"):
        """Shield face in the XZ plane (normal -Y), double sided with a rim."""
        seg = max(8, int(round(seg * SEG_SCALE)))
        centre = Vector(centre)
        front, back = [], []
        for s in range(seg):
            phi = 2 * math.pi * s / seg
            point = Vector((math.cos(phi) * rx, 0, math.sin(phi) * ry))
            front.append(centre + point + Vector((0, -thickness * 0.5, 0)))
            back.append(centre + point + Vector((0, thickness * 0.5, 0)))
        points = front + back + [centre + Vector((0, -thickness * 0.5, 0)),
                                 centre + Vector((0, thickness * 0.5, 0))]
        fc, bc = len(points) - 2, len(points) - 1
        faces = []
        for s in range(seg):
            s1 = (s + 1) % seg
            faces.append((fc, s1, s))
            faces.append((bc, seg + s, seg + s1))
            faces.append((s, s1, seg + s1))
            faces.append((s, seg + s1, seg + s))
        self.add(points, faces, mat, bone)
        if boss:
            self.tube(centre + Vector((0, -thickness * 0.5, 0)),
                      centre + Vector((0, -thickness * 0.5 - 0.06, 0)),
                      boss, boss * 0.45, boss_mat, bone, seg=8, cap0=False)

    def panel(self, corners, mat, bone, thickness=0.03):
        """Flat double-sided panel from four coplanar corners (front faces -Y)."""
        corners = [Vector(c) for c in corners]
        normal = (corners[1] - corners[0]).cross(corners[3] - corners[0]).normalized()
        if normal.y > 0:
            normal = -normal
        front = [c + normal * thickness * 0.5 for c in corners]
        back = [c - normal * thickness * 0.5 for c in corners]
        points = front + back
        faces = [(0, 1, 2, 3), (7, 6, 5, 4)]
        for i in range(4):
            j = (i + 1) % 4
            faces.append((i, j, 4 + j))
            faces.append((i, 4 + j, 4 + i))
        self.add(points, faces, mat, bone)


# --------------------------------------------------------------------------------------------
# Skeletons
# --------------------------------------------------------------------------------------------

HUMAN_BONES = ["hips", "spine", "chest", "head",
               "upper_arm.L", "forearm.L", "hand.L",
               "upper_arm.R", "forearm.R", "hand.R",
               "thigh.L", "shin.L", "foot.L",
               "thigh.R", "shin.R", "foot.R"]
HUMAN_PARENTS = {"spine": "hips", "chest": "spine", "head": "chest",
                 "upper_arm.L": "chest", "forearm.L": "upper_arm.L", "hand.L": "forearm.L",
                 "upper_arm.R": "chest", "forearm.R": "upper_arm.R", "hand.R": "forearm.R",
                 "thigh.L": "hips", "shin.L": "thigh.L", "foot.L": "shin.L",
                 "thigh.R": "hips", "shin.R": "thigh.R", "foot.R": "shin.R"}

HORSE_BONES = ["horse_body", "horse_neck", "horse_head", "horse_tail",
               "horse_fl_u", "horse_fl_l", "horse_fr_u", "horse_fr_l",
               "horse_hl_u", "horse_hl_l", "horse_hr_u", "horse_hr_l"]
HORSE_PARENTS = {"horse_neck": "horse_body", "horse_head": "horse_neck", "horse_tail": "horse_body",
                 "horse_fl_u": "horse_body", "horse_fl_l": "horse_fl_u",
                 "horse_fr_u": "horse_body", "horse_fr_l": "horse_fr_u",
                 "horse_hl_u": "horse_body", "horse_hl_l": "horse_hl_u",
                 "horse_hr_u": "horse_body", "horse_hr_l": "horse_hr_u"}


def infantry_joints():
    return {
        "hips": (0, 0, 0.95), "spine": (0, 0, 1.06), "chest": (0, 0, 1.24), "head": (0, 0, 1.50),
        "upper_arm.L": (0.215, 0, 1.42), "forearm.L": (0.235, 0, 1.15), "hand.L": (0.245, -0.02, 0.90),
        "upper_arm.R": (-0.215, 0, 1.42), "forearm.R": (-0.235, 0, 1.15), "hand.R": (-0.245, -0.02, 0.90),
        "thigh.L": (0.095, 0, 0.92), "shin.L": (0.095, 0, 0.50), "foot.L": (0.095, 0, 0.07),
        "thigh.R": (-0.095, 0, 0.92), "shin.R": (-0.095, 0, 0.50), "foot.R": (-0.095, 0, 0.07),
    }


def mounted_joints():
    # The rider sits on the saddle (barrel top is z = 1.52) with the thighs straddling the barrel.
    return {
        "hips": (0, 0.08, 1.58), "spine": (0, 0.08, 1.69), "chest": (0, 0.08, 1.86), "head": (0, 0.08, 2.12),
        "upper_arm.L": (0.215, 0.08, 2.04), "forearm.L": (0.235, 0.06, 1.77), "hand.L": (0.245, 0.02, 1.52),
        "upper_arm.R": (-0.215, 0.08, 2.04), "forearm.R": (-0.235, 0.06, 1.77), "hand.R": (-0.245, 0.02, 1.52),
        "thigh.L": (0.13, 0.08, 1.56), "shin.L": (0.35, -0.22, 1.34), "foot.L": (0.36, -0.16, 1.00),
        "thigh.R": (-0.13, 0.08, 1.56), "shin.R": (-0.35, -0.22, 1.34), "foot.R": (-0.36, -0.16, 1.00),
    }


def horse_joints():
    return {
        "horse_body": (0, 0.10, 1.22), "horse_neck": (0, -0.62, 1.42), "horse_head": (0, -0.98, 1.86),
        "horse_tail": (0, 0.92, 1.32),
        "horse_fl_u": (0.17, -0.56, 1.10), "horse_fl_l": (0.17, -0.60, 0.62),
        "horse_fr_u": (-0.17, -0.56, 1.10), "horse_fr_l": (-0.17, -0.60, 0.62),
        "horse_hl_u": (0.17, 0.62, 1.10), "horse_hl_l": (0.17, 0.74, 0.64),
        "horse_hr_u": (-0.17, 0.62, 1.10), "horse_hr_l": (-0.17, 0.74, 0.64),
    }


# --------------------------------------------------------------------------------------------
# Humanoid parts
# --------------------------------------------------------------------------------------------


def build_humanoid(b, joints, spec):
    skin = spec.get("skin", "skin")
    light = spec.get("light", False)
    skirt = spec.get("skirt", "tunic")
    cuirass = spec.get("cuirass", "bare")

    # ---- legs ----
    for side in ("L", "R"):
        hip, knee, ankle = (Vector(joints[f"thigh.{side}"]), Vector(joints[f"shin.{side}"]),
                            Vector(joints[f"foot.{side}"]))
        leg_mat = "cloth" if skirt in ("tunic", "pteruges") else "leather"
        if skirt == "trousers":
            leg_mat = "cloth_dark"
        b.tube(knee, hip, 0.085, 0.115, leg_mat, f"thigh.{side}", seg=8)
        b.tube(ankle, knee, 0.062, 0.085, leg_mat if skirt == "trousers" else skin, f"shin.{side}", seg=8)
        if not light and spec.get("greaves", True):
            b.tube(ankle + Vector((0, -0.012, 0.06)), knee + Vector((0, -0.012, -0.04)),
                   0.072, 0.092, "bronze" if cuirass in ("bronze", "scale") else "iron",
                   f"shin.{side}", seg=8, cap0=False, cap1=False)
        foot_centre = ankle + Vector((0, -0.06, -0.035))
        b.box(foot_centre, (0.11, 0.27, 0.08), "leather", f"foot.{side}")

    # ---- pelvis, skirt, torso ----
    hips, spine, chest, neck = (Vector(joints["hips"]), Vector(joints["spine"]),
                                Vector(joints["chest"]), Vector(joints["head"]))
    b.tube(hips + Vector((0, 0, -0.10)), spine, 0.185, 0.19, "cloth", "hips", seg=10, squash=(1.0, 0.78))
    if skirt == "pteruges":
        b.tube(hips + Vector((0, 0, -0.30)), hips + Vector((0, 0, 0.06)), 0.27, 0.20,
               "leather_light", "hips", seg=12, squash=(1.0, 0.82), cap0=False, cap1=False)
        for i in range(12):
            phi = 2 * math.pi * i / 12
            centre = hips + Vector((math.cos(phi) * 0.245, math.sin(phi) * 0.20, -0.16))
            b.box(centre, (0.05, 0.03, 0.26), "cloth", "hips", rot=Matrix.Rotation(phi, 3, "Z"))
    elif skirt == "tunic":
        b.tube(hips + Vector((0, 0, -0.26)), hips + Vector((0, 0, 0.05)), 0.25, 0.20,
               "cloth", "hips", seg=12, squash=(1.0, 0.80), cap0=False, cap1=False)
    elif skirt == "trousers":
        b.tube(hips + Vector((0, 0, -0.06)), hips + Vector((0, 0, 0.06)), 0.20, 0.195,
               "cloth_dark", "hips", seg=10, squash=(1.0, 0.80), cap0=False, cap1=False)

    b.tube(spine, chest + Vector((0, 0, 0.02)), 0.185, 0.205, "cloth", "spine", seg=10, squash=(1.0, 0.76))
    b.tube(chest, neck + Vector((0, 0, -0.05)), 0.205, 0.215, "cloth", "chest", seg=10, squash=(1.0, 0.74))
    b.tube(spine + Vector((0, 0, -0.02)), spine + Vector((0, 0, 0.06)), 0.20, 0.20, "leather", "spine",
           seg=10, squash=(1.0, 0.80), cap0=False, cap1=False)

    armour_mat = {"bronze": "bronze", "mail": "mail", "scale": "scale",
                  "linothorax": "linen", "linen": "linen", "bare": None}.get(cuirass)
    if cuirass == "segmentata":
        for index in range(5):
            z = chest.z - 0.10 + index * 0.07
            b.tube(Vector((0, 0, z)), Vector((0, 0, z + 0.062)), 0.226, 0.234, "steel", "chest",
                   seg=12, squash=(1.0, 0.76), cap0=False, cap1=False)
        b.tube(spine + Vector((0, 0, 0.02)), chest + Vector((0, 0, -0.10)), 0.20, 0.226, "steel", "spine",
               seg=12, squash=(1.0, 0.78), cap0=False, cap1=False)
        for sign in (-1, 1):
            b.box(chest + Vector((sign * 0.215, 0, 0.215)), (0.15, 0.22, 0.05), "steel", "chest",
                  rot=Matrix.Rotation(sign * -0.30, 3, "Y"))
    elif armour_mat:
        b.tube(chest + Vector((0, 0, -0.10)), neck + Vector((0, 0, -0.06)), 0.222, 0.232,
               armour_mat, "chest", seg=10, squash=(1.0, 0.76), cap0=False, cap1=False)
        b.tube(spine + Vector((0, 0, 0.02)), chest + Vector((0, 0, -0.08)), 0.20, 0.222,
               armour_mat, "spine", seg=10, squash=(1.0, 0.78), cap0=False, cap1=False)
    if cuirass == "bare" and spec.get("faction") == "gauls":
        b.tube(chest + Vector((0, -0.05, 0.16)), chest + Vector((0, -0.05, 0.20)), 0.16, 0.16,
               "gold", "chest", seg=10, squash=(1.0, 0.9), cap0=False, cap1=False)  # torque

    # ---- arms ----
    for side in ("L", "R"):
        shoulder, elbow, wrist = (Vector(joints[f"upper_arm.{side}"]), Vector(joints[f"forearm.{side}"]),
                                  Vector(joints[f"hand.{side}"]))
        arm_mat = skin if (light or cuirass == "bare") else "cloth"
        b.tube(elbow, shoulder, 0.052, 0.066, arm_mat, f"upper_arm.{side}", seg=8)
        b.tube(wrist, elbow, 0.042, 0.052, skin, f"forearm.{side}", seg=8)
        if not light:
            b.tube(elbow + Vector((0, 0, -0.10)), shoulder + Vector((0, 0, 0.02)), 0.058, 0.072,
                   "leather", f"upper_arm.{side}", seg=8, cap0=False, cap1=False)
            b.tube(shoulder + Vector((0, 0, -0.05)), shoulder + Vector((0, 0, 0.05)), 0.085, 0.075,
                   "bronze" if cuirass == "bronze" else "iron", f"upper_arm.{side}", seg=8)
        b.box(wrist + Vector((0, 0, -0.05)), (0.075, 0.085, 0.10), skin, f"hand.{side}")

    # ---- neck, head, face ----
    b.tube(neck + Vector((0, 0, -0.04)), neck + Vector((0, 0, 0.06)), 0.062, 0.058, skin, "head", seg=8)
    head_centre = neck + Vector((0, -0.01, 0.15))
    b.dome(head_centre + Vector((0, 0, -0.02)), 0.118, skin, "head", seg=10, rings=3, squash=(0.92, 1.0))
    b.tube(head_centre + Vector((0, 0, -0.14)), head_centre + Vector((0, 0, -0.02)), 0.09, 0.112,
           skin, "head", seg=10, squash=(0.92, 1.0), cap0=True, cap1=False)
    b.box(head_centre + Vector((0, -0.115, -0.01)), (0.03, 0.03, 0.05), skin, "head")  # nose
    for sign in (-1, 1):
        b.box(head_centre + Vector((sign * 0.045, -0.106, 0.025)), (0.03, 0.02, 0.018), "dark", "head")
    hair = spec.get("hair")
    if hair and spec.get("helmet", "none") in ("none", "cap", "hood"):
        b.dome(head_centre + Vector((0, 0.01, 0.02)), 0.125, hair, "head", seg=10, rings=3,
               squash=(0.95, 1.02), height=0.85)
    beard = spec.get("beard")
    if beard:
        b.box(head_centre + Vector((0, -0.07, -0.13)), (0.15, 0.10, 0.10), beard, "head")

    build_helmet(b, head_centre, spec)
    build_shield(b, joints, spec)
    build_weapon(b, joints, spec)

    if spec.get("pilum"):
        top = neck + Vector((0.15, 0.20, 0.26))
        bottom = hips + Vector((0.11, 0.21, -0.08))
        b.tube(bottom, top, 0.016, 0.014, "wood", "chest", seg=6)
        b.tube(top, top + (top - bottom).normalized() * 0.32, 0.02, 0.0, "steel", "chest", seg=6)

    cloak = spec.get("cloak")
    if cloak:
        top = neck + Vector((0, 0.10, -0.04))
        bottom = hips + Vector((0, 0.16, -0.18))
        b.panel([top + Vector((-0.20, 0, 0)), top + Vector((0.20, 0, 0)),
                 bottom + Vector((0.26, 0, 0)), bottom + Vector((-0.26, 0, 0))],
                cloak, "chest", thickness=0.025)
        b.tube(neck + Vector((0, 0, -0.03)), neck + Vector((0, 0, 0.0)), 0.13, 0.12, cloak, "chest",
               seg=10, squash=(1.0, 0.9), cap0=False, cap1=False)


def build_helmet(b, head_centre, spec):
    helmet = spec.get("helmet", "none")
    if helmet == "none":
        return
    top = head_centre + Vector((0, 0, 0.0))
    if helmet in ("punic", "punic_crest"):
        b.dome(top + Vector((0, 0, 0.0)), 0.128, "bronze", "head", seg=10, rings=3, squash=(0.95, 1.02))
        b.tube(top + Vector((0, 0, 0.10)), top + Vector((0, 0, 0.26)), 0.07, 0.0, "bronze", "head", seg=8)
        b.tube(top + Vector((0, 0.09, -0.02)), top + Vector((0, 0.13, -0.10)), 0.10, 0.12, "bronze", "head",
               seg=8, squash=(1.0, 0.5))
        if helmet == "punic_crest":
            b.box(top + Vector((0, 0, 0.30)), (0.03, 0.22, 0.12), "cloth", "head")
    elif helmet in ("horned", "horned_crest"):
        b.dome(top, 0.128, "iron", "head", seg=10, rings=3, squash=(0.95, 1.02))
        b.tube(top + Vector((0, 0.09, -0.02)), top + Vector((0, 0.13, -0.10)), 0.10, 0.12, "iron", "head",
               seg=8, squash=(1.0, 0.5))
        for sign in (-1, 1):
            b.tube(top + Vector((sign * 0.11, 0, 0.06)), top + Vector((sign * 0.24, 0, 0.16)),
                   0.032, 0.022, "bone" if "bone" in PALETTE else "linen", "head", seg=6)
            b.tube(top + Vector((sign * 0.24, 0, 0.16)), top + Vector((sign * 0.27, -0.02, 0.30)),
                   0.022, 0.0, "linen", "head", seg=6)
        if helmet == "horned_crest":
            b.box(top + Vector((0, 0, 0.20)), (0.03, 0.26, 0.16), "cloth", "head")
    elif helmet in ("corinthian", "corinthian_crest", "corinthian_transverse"):
        b.dome(top, 0.130, "bronze", "head", seg=10, rings=3, squash=(0.95, 1.05))
        b.tube(top + Vector((0, 0.09, -0.02)), top + Vector((0, 0.14, -0.11)), 0.10, 0.13, "bronze", "head",
               seg=8, squash=(1.0, 0.5))
        for sign in (-1, 1):
            b.box(top + Vector((sign * 0.105, -0.07, -0.07)), (0.025, 0.10, 0.13), "bronze", "head")
        if helmet == "corinthian_transverse":
            b.box(top + Vector((0, 0, 0.20)), (0.34, 0.05, 0.16), "cloth", "head")
        else:
            b.box(top + Vector((0, 0.02, 0.19)), (0.045, 0.34, 0.15), "cloth", "head")
    elif helmet in ("montefortino", "montefortino_transverse"):
        b.dome(top, 0.128, "steel", "head", seg=10, rings=3, squash=(0.95, 1.02))
        b.tube(top + Vector((0, 0.09, -0.02)), top + Vector((0, 0.13, -0.10)), 0.10, 0.12, "steel", "head",
               seg=8, squash=(1.0, 0.5))
        b.tube(top + Vector((0, 0, 0.11)), top + Vector((0, 0, 0.17)), 0.03, 0.02, "steel", "head", seg=6)
        if helmet == "montefortino_transverse":
            b.box(top + Vector((0, 0.0, 0.24)), (0.32, 0.045, 0.14), "cloth", "head")
        else:
            b.box(top + Vector((0, 0.0, 0.24)), (0.03, 0.20, 0.14), "cloth", "head")
    elif helmet == "wolf_cap":
        b.dome(top + Vector((0, 0.01, -0.02)), 0.135, "wolf_fur", "head", seg=10, rings=3,
               squash=(0.95, 1.05), height=0.9)
        for sign in (-1, 1):
            b.tube(top + Vector((sign * 0.09, 0, 0.10)), top + Vector((sign * 0.12, 0, 0.21)),
                   0.035, 0.0, "wolf_fur", "head", seg=6)
    elif helmet == "cap":
        b.dome(top + Vector((0, 0, -0.01)), 0.126, "leather", "head", seg=10, rings=3,
               squash=(0.95, 1.02), height=0.7)
    elif helmet == "hood":
        b.dome(top + Vector((0, 0.01, -0.03)), 0.135, "cloth_dark", "head", seg=10, rings=3,
               squash=(0.95, 1.05), height=0.95)
        b.panel([top + Vector((-0.12, 0.10, 0.05)), top + Vector((0.12, 0.10, 0.05)),
                 top + Vector((0.14, 0.13, -0.22)), top + Vector((-0.14, 0.13, -0.22))],
                "cloth_dark", "head", thickness=0.02)


def build_shield(b, joints, spec):
    shield = spec.get("shield", "none")
    if shield == "none":
        return
    elbow = Vector(joints["forearm.L"])
    centre = elbow + Vector((0.07, -0.13, -0.02))
    # Two leather straps from the shield back to the forearm so it reads as carried, not floating.
    for offset in (-0.09, 0.09):
        strap_mid = (centre + elbow) * 0.5 + Vector((0, 0.0, offset))
        b.box(strap_mid, (0.035, 0.14, 0.035), "leather", "forearm.L")
    if shield == "scutum":
        for index, offset in enumerate((-0.20, 0.0, 0.20)):
            x = centre.x + offset
            depth = -0.05 * (1 - abs(offset) / 0.20)
            b.panel([Vector((x - 0.105, centre.y + depth, centre.z + 0.52)),
                     Vector((x + 0.105, centre.y + depth, centre.z + 0.52)),
                     Vector((x + 0.105, centre.y + depth, centre.z - 0.52)),
                     Vector((x - 0.105, centre.y + depth, centre.z - 0.52))],
                    "cloth", "forearm.L", thickness=0.03)
        b.tube(centre + Vector((0, -0.06, 0)), centre + Vector((0, -0.13, 0)), 0.10, 0.05,
               "bronze", "forearm.L", seg=8, cap0=False)
    elif shield in ("round", "round_large", "round_small"):
        radius = {"round": 0.34, "round_large": 0.42, "round_small": 0.26}[shield]
        b.disc(centre, radius, radius, "cloth", "forearm.L", seg=14, boss=0.085, boss_mat="bronze")
    elif shield == "hoplon":
        b.disc(centre, 0.44, 0.44, "bronze", "forearm.L", seg=16, boss=0.10, boss_mat="iron")
        b.disc(centre + Vector((0, 0.012, 0)), 0.36, 0.36, "cloth", "forearm.L", seg=16, thickness=0.02)
    elif shield == "oval":
        b.disc(centre, 0.30, 0.52, "cloth", "forearm.L", seg=14, boss=0.08, boss_mat="iron")
    elif shield == "pelta":
        b.disc(centre, 0.36, 0.26, "leather_light", "forearm.L", seg=12, thickness=0.03)


def build_weapon(b, joints, spec):
    weapon = spec.get("weapon", "spear")
    wrist = Vector(joints["hand.R"])
    grip = wrist + Vector((0, -0.02, -0.05))
    if weapon in ("spear", "javelin", "lance"):
        length = {"spear": 2.10, "javelin": 1.35, "lance": 2.50}[weapon]
        up = Vector((0, 0, 1)) if weapon != "lance" else Vector((0, -0.92, 0.39)).normalized()
        base = grip - up * (length * 0.42)
        tip = grip + up * (length * 0.58)
        b.tube(base, tip, 0.017, 0.015, "wood", "hand.R", seg=6)
        b.tube(tip, tip + up * 0.20, 0.032, 0.0, "steel", "hand.R", seg=6, cap0=False)
    elif weapon in ("kopis", "long_sword", "gladius"):
        length = {"kopis": 0.62, "long_sword": 0.86, "gladius": 0.55}[weapon]
        forward = Vector((0, -0.88, 0.47)).normalized()
        b.tube(grip - forward * 0.10, grip + forward * 0.04, 0.018, 0.018, "leather", "hand.R", seg=6)
        b.tube(grip + forward * 0.04, grip + forward * 0.08, 0.045, 0.045, "bronze", "hand.R", seg=6)
        b.tube(grip + forward * 0.08, grip + forward * (0.08 + length), 0.034, 0.012, "steel", "hand.R",
               seg=6, squash=(1.0, 0.35))
    elif weapon == "axe":
        up = Vector((0, -0.25, 0.97)).normalized()
        b.tube(grip - up * 0.25, grip + up * 0.75, 0.018, 0.016, "wood", "hand.R", seg=6)
        b.box(grip + up * 0.68 + Vector((0, -0.09, 0)), (0.03, 0.20, 0.16), "steel", "hand.R")
    elif weapon == "sling":
        b.tube(grip, grip + Vector((0, -0.10, 0.28)), 0.012, 0.012, "leather", "hand.R", seg=5)
        b.tube(grip + Vector((0, -0.10, 0.28)), grip + Vector((0, 0.05, 0.52)), 0.012, 0.012,
               "leather", "hand.R", seg=5)
        b.dome(grip + Vector((0, 0.06, 0.56)), 0.04, "leather_light", "hand.R", seg=6, rings=2)
    elif weapon == "bow":
        centre = Vector(joints["hand.L"]) + Vector((0, -0.05, 0.0))
        segments = 6
        span, bulge = 0.55, 0.16
        previous = None
        for i in range(segments + 1):
            t = -1 + 2 * i / segments
            point = centre + Vector((0, -bulge * (1 - t * t), t * span))
            if previous is not None:
                b.tube(previous, point, 0.014, 0.014, "wood", "hand.L", seg=5)
            previous = point
        b.tube(centre + Vector((0, 0, -span)), centre + Vector((0, 0, span)), 0.006, 0.006,
               "linen", "hand.L", seg=4)


# --------------------------------------------------------------------------------------------
# Horse parts
# --------------------------------------------------------------------------------------------


def build_horse(b, joints, spec):
    coat = spec.get("horse", "horse_bay")
    body = Vector(joints["horse_body"])
    b.tube(body + Vector((0, 0.72, -0.02)), body + Vector((0, -0.66, 0.02)), 0.30, 0.28, coat,
           "horse_body", seg=12, squash=(1.0, 0.86))
    neck_base = Vector(joints["horse_neck"])
    head_base = Vector(joints["horse_head"])
    neck_mid = (neck_base + head_base) * 0.5 + Vector((0, 0.02, 0.05))
    b.tube(neck_base + Vector((0, 0.10, -0.12)), neck_mid, 0.21, 0.16, coat, "horse_neck", seg=10,
           squash=(0.75, 1.0))
    b.tube(neck_mid, head_base + Vector((0, 0.02, -0.04)), 0.16, 0.13, coat, "horse_neck", seg=10,
           squash=(0.75, 1.0))
    b.tube(head_base, head_base + Vector((0, -0.42, -0.14)), 0.13, 0.075, coat, "horse_head", seg=8,
           squash=(0.8, 1.0))
    for sign in (-1, 1):
        b.tube(head_base + Vector((sign * 0.07, 0.02, 0.10)), head_base + Vector((sign * 0.09, 0.04, 0.24)),
               0.035, 0.0, coat, "horse_head", seg=5)
    b.panel([neck_base + Vector((-0.04, 0.06, 0.14)), neck_base + Vector((0.04, 0.06, 0.14)),
             head_base + Vector((0.04, 0.08, 0.10)), head_base + Vector((-0.04, 0.08, 0.10))],
            "mane", "horse_neck", thickness=0.05)
    tail = Vector(joints["horse_tail"])
    tail_mid = tail + Vector((0, 0.16, -0.26))
    b.tube(tail, tail_mid, 0.06, 0.05, "mane", "horse_tail", seg=6)
    b.tube(tail_mid, tail_mid + Vector((0, 0.06, -0.34)), 0.05, 0.02, "mane", "horse_tail", seg=6)

    for prefix in ("fl", "fr", "hl", "hr"):
        upper = Vector(joints[f"horse_{prefix}_u"])
        lower = Vector(joints[f"horse_{prefix}_l"])
        hoof = lower + Vector((0, 0.02 if prefix.startswith("f") else -0.08, -0.52))
        b.tube(upper + Vector((0, 0, 0.10)), lower, 0.10, 0.065, coat, f"horse_{prefix}_u", seg=8)
        b.tube(lower, hoof, 0.06, 0.045, coat, f"horse_{prefix}_l", seg=8)
        b.tube(hoof, hoof + Vector((0, -0.02, -0.08)), 0.06, 0.07, "dark",
               f"horse_{prefix}_l", seg=8)

    # saddle, cloth and tack
    b.box(body + Vector((0, 0.02, 0.30)), (0.42, 0.62, 0.10), "leather", "horse_body")
    for sign in (-1, 1):
        b.panel([body + Vector((sign * 0.26, -0.26, 0.24)), body + Vector((sign * 0.26, 0.34, 0.24)),
                 body + Vector((sign * 0.285, 0.34, -0.06)), body + Vector((sign * 0.285, -0.26, -0.06))],
                "cloth", "horse_body", thickness=0.02)
        b.box(body + Vector((sign * 0.29, 0.04, -0.08)), (0.02, 0.62, 0.04), "gold", "horse_body")
    b.tube(head_base + Vector((0, -0.10, -0.05)), head_base + Vector((0, -0.12, -0.07)), 0.135, 0.13,
           "leather", "horse_head", seg=8, squash=(0.8, 1.0), cap0=False, cap1=False)


# --------------------------------------------------------------------------------------------
# Scene assembly
# --------------------------------------------------------------------------------------------


def make_materials(names):
    materials = {}
    for name in names:
        material = bpy.data.materials.new(name)
        material.use_nodes = True
        node = next(n for n in material.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        node.inputs["Base Color"].default_value = (*PALETTE[name], 1.0)
        node.inputs["Roughness"].default_value = 0.85
        materials[name] = material
    return materials


def build_scene(unit, spec):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    builder = Builder()
    joints = mounted_joints() if spec.get("mounted") else infantry_joints()
    build_humanoid(builder, joints, spec)
    all_joints = dict(joints)
    parents = dict(HUMAN_PARENTS)
    if spec.get("mounted"):
        horse = horse_joints()
        build_horse(builder, horse, spec)
        all_joints.update(horse)
        parents.update(HORSE_PARENTS)
        parents["hips"] = "horse_body"

    # ---- mesh ----
    mesh = bpy.data.meshes.new(unit)
    mesh.from_pydata(builder.verts, [], builder.faces)
    mesh.update()
    names = sorted(set(builder.face_mats))
    materials = make_materials(names)
    for name in names:
        mesh.materials.append(materials[name])
    index_of = {name: i for i, name in enumerate(names)}
    for polygon, mat in zip(mesh.polygons, builder.face_mats):
        polygon.material_index = index_of[mat]
        polygon.use_smooth = False

    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()

    body = bpy.data.objects.new(unit, mesh)
    bpy.context.scene.collection.objects.link(body)

    # ---- armature ----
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
    modifier = body.modifiers.new("Armature", "ARMATURE")
    modifier.object = rig
    return body, rig, all_joints


# --------------------------------------------------------------------------------------------
# Animation
# --------------------------------------------------------------------------------------------


def set_pose(rig, frame, pose):
    """pose: {bone: (rx, ry, rz) degrees about armature axes}, plus optional "hips_loc"."""
    for bone, rotation in pose.items():
        if bone == "hips_loc":
            continue
        pose_bone = rig.pose.bones[bone]
        rest = rig.data.bones[bone].matrix_local.to_3x3()
        matrix = Euler([math.radians(a) for a in rotation], "XYZ").to_matrix()
        local = rest.inverted() @ matrix @ rest
        pose_bone.rotation_mode = "QUATERNION"
        pose_bone.rotation_quaternion = local.to_quaternion()
        pose_bone.keyframe_insert("rotation_quaternion", frame=frame)
    if "hips_loc" in pose:
        hips = rig.pose.bones["hips"]
        rest = rig.data.bones["hips"].matrix_local.to_3x3()
        hips.location = rest.inverted() @ Vector(pose["hips_loc"])
        hips.keyframe_insert("location", frame=frame)


def lerp(a, b, t):
    return a + (b - a) * t


def pulse(t, start, peak, end):
    if t <= start or t >= end:
        return 0.0
    if t < peak:
        return (t - start) / (peak - start)
    return 1.0 - (t - peak) / (end - peak)


def idle_pose(t, spec):
    a = 2 * math.pi * t
    pose = {
        "chest": (1.6 * math.sin(a), 0, 1.2 * math.sin(a + 0.6)),
        "head": (-1.0 * math.sin(a), 0, 3.0 * math.sin(a + 1.1)),
        "upper_arm.L": (1.5 * math.sin(a), -3.0, 0),
        "upper_arm.R": (-1.5 * math.sin(a), 3.0, 0),
        "forearm.L": (-8, 0, 0),
        "forearm.R": (-8, 0, 0),
        "hips_loc": (0, 0, 0.006 * math.sin(a)),
    }
    if spec.get("mounted"):
        pose.update({
            "horse_neck": (2.5 * math.sin(a), 0, 2.0 * math.sin(a + 0.4)),
            "horse_head": (3.0 * math.sin(a + 0.8), 0, 0),
            "horse_tail": (4.0 * math.sin(a + 0.3), 0, 6.0 * math.sin(a)),
            "horse_fl_u": (1.5 * math.sin(a), 0, 0),
            "horse_hr_u": (-1.5 * math.sin(a), 0, 0),
            "hips": (0.8 * math.sin(a), 0, 0),
        })
    return pose


def walk_pose(t, spec):
    a = 2 * math.pi * t
    s, c = math.sin(a), math.cos(a)
    if spec.get("mounted"):
        # gallop: front pair and hind pair work nearly together, with a suspension phase.
        front = 34 * math.sin(a)
        hind = 34 * math.sin(a + 2.2)
        pose = {
            "horse_body": (4.0 * math.sin(a + 0.6), 0, 0),
            "horse_neck": (7.0 * math.sin(a + 1.4), 0, 0),
            "horse_head": (5.0 * math.sin(a + 2.0), 0, 0),
            "horse_tail": (10.0 * math.sin(a + 0.5), 0, 4.0 * s),
            "horse_fl_u": (-front, 0, 0), "horse_fl_l": (30 * max(0.0, c), 0, 0),
            "horse_fr_u": (-front + 8, 0, 0), "horse_fr_l": (30 * max(0.0, -c), 0, 0),
            "horse_hl_u": (-hind, 0, 0), "horse_hl_l": (34 * max(0.0, -c), 0, 0),
            "horse_hr_u": (-hind + 8, 0, 0), "horse_hr_l": (34 * max(0.0, c), 0, 0),
            "hips": (3.0 * math.sin(a + 0.9), 0, 0),
            "chest": (2.0 * math.sin(a + 1.6), 0, 0),
            "upper_arm.L": (-6, -4, 0), "upper_arm.R": (-10 + 4 * s, 4, 0),
            "forearm.L": (-25, 0, 0), "forearm.R": (-30, 0, 0),
            "hips_loc": (0, 0, 0.03 * math.sin(a + 0.9)),
        }
        return pose
    return {
        "thigh.L": (-27 * s, 0, 0), "thigh.R": (27 * s, 0, 0),
        "shin.L": (38 * max(0.0, c), 0, 0), "shin.R": (38 * max(0.0, -c), 0, 0),
        "foot.L": (-10 * s, 0, 0), "foot.R": (10 * s, 0, 0),
        "upper_arm.L": (20 * s, -3, 0), "upper_arm.R": (-20 * s, 3, 0),
        "forearm.L": (-18, 0, 0), "forearm.R": (-18, 0, 0),
        "hips": (2.0, 0, 5.0 * s), "spine": (1.0, 0, -2.0 * s), "chest": (3.0, 0, -6.0 * s),
        "head": (-2.0, 0, 2.0 * s),
        "hips_loc": (0, 0, 0.018 * math.cos(2 * a)),
    }


def attack_pose(t, spec):
    weapon = spec.get("weapon", "spear")
    wind = pulse(t, 0.0, 0.30, 0.45)
    thrust = pulse(t, 0.28, 0.48, 0.95)
    brace = pulse(t, 0.10, 0.45, 0.90)
    if weapon in ("spear", "javelin", "lance"):
        arm = (lerp(0, 46, wind) - 96 * thrust, 6, 0)
        elbow = (-58 * wind - 10 * thrust - 8, 0, 0)
        twist = -22 * wind + 26 * thrust
    elif weapon in ("kopis", "long_sword", "gladius"):
        arm = (lerp(0, 70, wind) - 118 * thrust, 10, 0)
        elbow = (-70 * wind - 16 * thrust - 8, 0, 0)
        twist = -28 * wind + 34 * thrust
    elif weapon == "axe":
        arm = (lerp(0, 118, wind) - 160 * thrust, 8, 0)
        elbow = (-60 * wind - 12 * thrust - 8, 0, 0)
        twist = -32 * wind + 38 * thrust
    elif weapon == "sling":
        spin = math.sin(2 * math.pi * min(1.0, t / 0.7))
        arm = (20 * spin, 40 * spin, 0)
        elbow = (-30, 0, 0)
        twist = -18 * spin
    else:  # bow
        arm = (-70 * brace, 8, 0)
        elbow = (-20 - 60 * brace, 0, 0)
        twist = -30 * brace

    pose = {
        "upper_arm.R": arm, "forearm.R": elbow,
        "upper_arm.L": (-24 * brace, -8, 0), "forearm.L": (-34 * brace - 10, 0, 0),
        "chest": (5 * thrust, 0, twist), "spine": (2 * thrust, 0, twist * 0.4),
        "head": (-2, 0, -twist * 0.4),
        "thigh.L": (-26 * thrust, 0, 0), "shin.L": (26 * thrust, 0, 0),
        "thigh.R": (16 * thrust, 0, 0), "shin.R": (10 * thrust, 0, 0),
        "hips_loc": (0, -0.06 * thrust, -0.02 * thrust),
    }
    if spec.get("mounted"):
        rear = pulse(t, 0.15, 0.45, 0.85)
        pose.update({
            "horse_body": (-9 * rear, 0, 0),
            "horse_neck": (6 * rear, 0, 0),
            "horse_fl_u": (-30 * rear, 0, 0), "horse_fl_l": (40 * rear, 0, 0),
            "horse_fr_u": (-22 * rear, 0, 0), "horse_fr_l": (34 * rear, 0, 0),
            "hips": (4 * rear, 0, 0),
        })
        pose.pop("thigh.L", None)
        pose.pop("shin.L", None)
        pose.pop("thigh.R", None)
        pose.pop("shin.R", None)
    return pose


CLIPS = (("idle", 48, idle_pose, True), ("walk", 32, walk_pose, True), ("attack", 20, attack_pose, False))


def animate(rig, spec):
    rig.animation_data_create()
    for name, length, pose_fn, loop in CLIPS:
        action = bpy.data.actions.new(name)
        rig.animation_data.action = action
        for frame in range(1, length + 1):
            t = (frame - 1) / length if loop else (frame - 1) / (length - 1)
            set_pose(rig, frame, pose_fn(t, spec))
        track = rig.animation_data.nla_tracks.new()
        track.name = name
        track.strips.new(name, 1, action)
    rig.animation_data.action = None


def export(unit, out_dir):
    out_dir.mkdir(parents=True, exist_ok=True)
    path = out_dir / f"{unit}.glb"
    bpy.ops.export_scene.gltf(filepath=str(path), export_format="GLB", export_animations=True,
                              export_animation_mode="ACTIONS", export_skins=True,
                              export_yup=True, export_apply=False)
    return path


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    out_dir = Path(args[0])
    selected = args[1:] or list(UNITS)
    for unit in selected:
        spec = UNITS[unit]
        body, rig, _ = build_scene(unit, spec)
        animate(rig, spec)
        path = export(unit, out_dir / unit)
        body.data.calc_loop_triangles()
        print(f"UNIT {unit} tris={len(body.data.loop_triangles)} verts={len(body.data.vertices)} "
              f"bones={len(rig.data.bones)} materials={len(body.data.materials)} -> {path}", flush=True)


if __name__ == "__main__":
    main()
