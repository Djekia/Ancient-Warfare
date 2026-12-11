"""Head, face, Montefortino helmet with crest, and the focale scarf of the remade legionary."""
import math

from mathutils import Vector

SKIN = "skin"
PI = math.pi
# Skull sections above the head centre: (z, centre y, half width, half depth).
SKULL = [(-0.135, -0.005, 0.044, 0.056), (-0.100, -0.008, 0.068, 0.080), (-0.050, -0.005, 0.082, 0.094),
         (0.0, 0.0, 0.088, 0.102), (0.050, 0.005, 0.090, 0.104), (0.100, 0.008, 0.082, 0.095),
         (0.135, 0.008, 0.055, 0.064)]


def skull_at(z):
    """Interpolated (centre y, half width, half depth) of the skull at height z."""
    for (z0, cy0, rx0, ry0), (z1, cy1, rx1, ry1) in zip(SKULL, SKULL[1:]):
        if z0 <= z <= z1:
            t = (z - z0) / (z1 - z0)
            return cy0 + (cy1 - cy0) * t, rx0 + (rx1 - rx0) * t, ry0 + (ry1 - ry0) * t
    return SKULL[0][1:] if z < SKULL[0][0] else SKULL[-1][1:]


def on_face(hc, x, z, push=0.0):
    """Point on the front (-Y) of the skull, pushed outward by `push`."""
    cy, rx, ry = skull_at(z)
    depth = ry * math.sqrt(max(0.0, 1 - (x / rx) ** 2))
    return hc + Vector((x, cy - depth - push, z))


def arc_rows(b, label, centre, rows, mat, bone, seg=8, smooth=True):
    """rows: [(z, rx, ry, phi0, phi1)] -> an open band; phi is measured from +X toward +Y."""
    grid = [[centre + Vector((math.cos(p) * rx, math.sin(p) * ry, z))
             for p in (phi0 + (phi1 - phi0) * s / seg for s in range(seg + 1))]
            for z, rx, ry, phi0, phi1 in rows]
    b.patch(label, grid, mat, bone, smooth)


def head(b, joints):
    neck = Vector(joints["head"])
    hc = neck + Vector((0, -0.01, 0.15))  # head centre; the model faces -Y
    b.loft("neck", [(neck + Vector((0, 0, -0.05)), 0.058, 0.060),
                    (neck + Vector((0, -0.004, 0.06)), 0.052, 0.055)], SKIN, "head", seg=12)
    b.loft("skull", [(hc + Vector((0, cy, z)), rx, ry) for z, cy, rx, ry in SKULL]
           + [(hc + Vector((0, 0.008, 0.148)), 0.0, 0.0)], SKIN, "head", seg=18, cap0=True, tip1=True)
    b.tube("face", on_face(hc, 0, 0.016, -0.004), on_face(hc, 0, -0.026, -0.030), 0.014, 0.020,
           SKIN, "head", seg=6)  # nose
    b.box("face", on_face(hc, 0, -0.060, 0.002), (0.058, 0.012, 0.011), "skin_dark", "head")  # mouth
    for sign in (-1, 1):
        b.box("face", on_face(hc, sign * 0.038, 0.014, 0.003), (0.032, 0.014, 0.018), "dark", "head")
        b.box("face", hc + Vector((sign * 0.090, 0.012, 0.0)), (0.012, 0.030, 0.046), SKIN, "head")  # ear
    arc_rows(b, "face", hc, [(z, skull_at(z)[1] + push, skull_at(z)[2] + push, 1.18 * PI, 1.82 * PI)
                             for z, push in ((0.020, 0.010), (0.044, 0.006))], "skin_dark", "head",
             seg=8)  # brow ridge
    # Cropped hair showing under the helmet at the back and sides.
    arc_rows(b, "hair", hc,
             [(0.035, 0.092, 0.106, -0.18 * PI, 1.18 * PI), (-0.020, 0.092, 0.106, -0.12 * PI, 1.12 * PI),
              (-0.075, 0.080, 0.094, 0.02 * PI, 0.98 * PI)], "hair_dark", "head", seg=12)
    return hc


def helmet(b, hc):
    """Montefortino: ovoid bowl, flared brim, neck guard, hinged cheek pieces and a horsehair crest."""
    centre = hc + Vector((0, 0.004, 0))
    b.loft("helmet", [(centre + Vector((0, 0, 0.030)), 0.100, 0.114),
                      (centre + Vector((0, 0, 0.052)), 0.104, 0.118),
                      (centre + Vector((0, 0, 0.092)), 0.098, 0.112),
                      (centre + Vector((0, 0, 0.126)), 0.076, 0.088),
                      (centre + Vector((0, 0, 0.146)), 0.040, 0.046),
                      (centre + Vector((0, 0, 0.156)), 0.0, 0.0)], "steel", "head", seg=24, tip1=True)
    b.loft("brim", [(centre + Vector((0, 0, 0.014)), 0.112, 0.126),
                    (centre + Vector((0, 0, 0.034)), 0.101, 0.115)], "steel", "head", seg=24)
    arc_rows(b, "neck_guard", centre,
             [(0.030, 0.102, 0.116, 0.05 * PI, 0.95 * PI), (-0.010, 0.114, 0.130, 0.10 * PI, 0.90 * PI),
              (-0.040, 0.122, 0.140, 0.16 * PI, 0.84 * PI)], "steel", "head", seg=10)
    for sign in (-1, 1):
        if sign > 0:
            spans = [(0.030, -0.34 * PI, 0.12 * PI), (-0.040, -0.30 * PI, 0.06 * PI),
                     (-0.105, -0.22 * PI, -0.02 * PI)]
        else:
            spans = [(0.030, 0.88 * PI, 1.34 * PI), (-0.040, 0.94 * PI, 1.30 * PI),
                     (-0.105, 1.02 * PI, 1.22 * PI)]
        rows = [(z, 0.098 - 0.030 * (0.03 - z) / 0.13, 0.112 - 0.030 * (0.03 - z) / 0.13, p0, p1)
                for z, p0, p1 in spans]
        arc_rows(b, "cheek", centre, rows, "steel", "head", seg=6)
        b.sphere("cheek", centre + Vector((sign * 0.100, -0.02, 0.022)), 0.014, "bronze", "head",
                 seg=6, rings=4)
    # Crest: a thick fin following the bowl from brow to nape, tallest over the crown.
    sections = []
    for i in range(9):
        t = -1 + 2 * i / 8
        base = 0.022 + 0.118 * (1 - 0.70 * t * t)
        height = 0.040 + 0.045 * (1 - t * t)
        sections.append((centre + Vector((0, 0.004 + t * 0.105, base + height)),
                         0.026 + 0.010 * (1 - t * t), height))
    b.loft("crest", sections, "roman_red", "head", seg=10, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))),
           cap0=True, cap1=True)
    # Horsehair comb: tapered tufts along the top edge, with a bronze holder at each end.
    for i in range(9):
        t = -0.86 + 1.72 * i / 8
        base = 0.022 + 0.118 * (1 - 0.70 * t * t)
        height = 0.040 + 0.045 * (1 - t * t)
        root = centre + Vector((0, 0.004 + t * 0.105, base + 2 * height - 0.016))
        tip = root + Vector((0, 0.030 + 0.018 * t, 0.050 + 0.022 * (1 - t * t)))
        b.loft("crest_tuft", [(root, 0.016, 0.022), (root + (tip - root) * 0.55, 0.012, 0.016),
                              (tip, 0.0, 0.0)], "roman_red", "head", seg=4,
               frame=(Vector((1, 0, 0)), Vector((0, 0, 1))), tip1=True)
    b.box("crest", centre + Vector((0, -0.098, 0.092)), (0.036, 0.030, 0.052), "bronze", "head")
    b.box("crest", centre + Vector((0, 0.104, 0.082)), (0.036, 0.028, 0.046), "bronze", "head")


def scarf(b, joints):
    neck = Vector(joints["head"])
    b.loft("scarf", [(neck + Vector((0, 0, -0.045)), 0.092, 0.088),
                     (neck + Vector((0, 0, -0.010)), 0.106, 0.100),
                     (neck + Vector((0, 0, 0.026)), 0.084, 0.082)], "linen", "chest", seg=14)
