"""Lorica segmentata, cingulum belt and its leather apron for the remade legionary."""
import math

from mathutils import Matrix, Vector

from hd_head import arc_rows

PI = math.pi


def segmentata(b, joints):
    """Six overlapping girth hoops, front/back seam plates with brass hooks, and shoulder lames."""
    for index in range(6):
        z = 1.055 + index * 0.058
        bone = "spine" if z < 1.21 else "chest"
        t = index / 5
        rx, ry = 0.200 + 0.016 * t, 0.158 + 0.010 * t
        b.loft("band", [(Vector((0, 0, z)), rx + 0.006, ry + 0.006),
                        (Vector((0, 0, z + 0.030)), rx + 0.014, ry + 0.012),
                        (Vector((0, 0, z + 0.066)), rx + 0.002, ry + 0.002)], "steel", bone, seg=28)
    b.loft("collar", [(Vector((0, 0, 1.395)), 0.216, 0.166),
                      (Vector((0, 0, 1.440)), 0.190, 0.150),
                      (Vector((0, 0, 1.470)), 0.140, 0.120)], "steel", "chest", seg=20)

    for sign, bone, z0, z1 in ((-1, "spine", 1.055, 1.215), (-1, "chest", 1.215, 1.40),
                               (1, "spine", 1.055, 1.215), (1, "chest", 1.215, 1.40)):
        # sign -1 is the front (-Y); the seam plates carry the hook-and-eye fastenings.
        depth = 0.158 + 0.010 * (z0 - 1.055) / 0.29
        b.box("seam", Vector((0, sign * (depth + 0.012), (z0 + z1) / 2)), (0.052, 0.014, z1 - z0),
              "steel", bone)
        for hook in range(3):
            z = z0 + 0.03 + hook * 0.055
            b.box("hook", Vector((0.022, sign * (depth + 0.020), z)), (0.024, 0.012, 0.016),
                  "bronze", bone)

    for sign in (1, -1):
        side = "L" if sign > 0 else "R"
        shoulder = Vector(joints[f"upper_arm.{side}"])
        outer = (-0.5 * PI, 0.5 * PI) if sign > 0 else (0.5 * PI, 1.5 * PI)
        b.sphere("shoulder", shoulder + Vector((0, 0, 0.008)), 0.076, "roman_red", f"upper_arm.{side}",
                 seg=10, rings=6)
        # Three stacked, flaring plates; the top one is capped and rides on the chest.
        lames = ((0.050, -0.035, 0.106, 0.118, "chest", True),
                 (0.000, -0.085, 0.100, 0.112, f"upper_arm.{side}", False),
                 (-0.050, -0.135, 0.094, 0.106, f"upper_arm.{side}", False))
        for z0, z1, rx, ry, bone, capped in lames:
            rows = [(z0, rx - 0.008, ry - 0.008, *outer), (z1, rx, ry, *outer)]
            if capped:
                rows.insert(0, (z0 + 0.022, rx - 0.050, ry - 0.050, *outer))
            arc_rows(b, "lame", shoulder, rows, "steel", bone, seg=10)
        b.sphere("lame", shoulder + Vector((sign * 0.060, -0.088, 0.02)), 0.016, "bronze", "chest",
                 seg=6, rings=4)  # hinge rivet


def belt(b, joints):
    """Cingulum militare: leather band, bronze plates and the hanging apron straps."""
    hips = Vector(joints["hips"])
    b.loft("belt", [(hips + Vector((0, 0, 0.035)), 0.200, 0.162),
                    (hips + Vector((0, 0, 0.095)), 0.199, 0.160)], "leather", "hips", seg=20)
    for i in range(7):
        phi = PI * (1.10 + 0.80 * i / 6)
        b.box("belt_plate", hips + Vector((math.cos(phi) * 0.203, math.sin(phi) * 0.166, 0.065)),
              (0.040, 0.012, 0.050), "bronze", "hips", rot=Matrix.Rotation(phi + PI / 2, 3, "Z"))
    for x in (-0.078, -0.026, 0.026, 0.078):
        b.box("apron", hips + Vector((x, -0.168, -0.085)), (0.036, 0.012, 0.26), "leather", "hips")
        for stud in range(3):
            b.box("apron_stud", hips + Vector((x, -0.176, -0.01 - stud * 0.075)),
                  (0.020, 0.012, 0.022), "bronze", "hips")
    # Loculus: the legionary's leather satchel hanging on the left hip.
    b.box("satchel", hips + Vector((0.192, 0.030, -0.020)), (0.055, 0.130, 0.130), "leather_light", "hips")
    b.box("satchel", hips + Vector((0.196, 0.030, 0.030)), (0.060, 0.136, 0.030), "leather", "hips")
