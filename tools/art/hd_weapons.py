"""Scutum, gladius, pugio and the pilum carried on the back of the remade legionary."""
import math

from mathutils import Matrix, Vector


def frame(axis):
    axis = Vector(axis).normalized()
    helper = Vector((0, 1, 0)) if abs(axis.y) < 0.9 else Vector((1, 0, 0))
    u = axis.cross(helper).normalized()
    return u, axis.cross(u).normalized()


class Shield:
    """Curved scutum face: a cylinder arc bulging toward the front (-Y)."""

    def __init__(self, centre, half_w=0.32, half_h=0.53, sag=0.085):
        self.centre, self.half_w, self.half_h, self.sag = centre, half_w, half_h, sag

    def point(self, d, h, push=0.0):
        return Vector((self.centre.x + d,
                       self.centre.y - self.sag * (1 - (d / self.half_w) ** 2) + push,
                       self.centre.z + h))

    def panel(self, b, label, d0, d1, h0, h1, push, mat, bone, cols=5, rows=2):
        """Axis-aligned rectangle on the shield face, following its curvature."""
        grid = [[self.point(d0 + (d1 - d0) * c / (cols - 1), h0 + (h1 - h0) * r / (rows - 1), push)
                 for c in range(cols)] for r in range(rows)]
        b.patch(label, grid, mat, bone)

    def ribbon(self, b, label, d0, d1, h0, h1, push, mat, bone, cols=5):
        grid = [[self.point(d0 + (d1 - d0) * c / (cols - 1), h + (h1 - h0) * c / (cols - 1), push)
                 for c in range(cols)] for h in (h0, h1)]
        b.patch(label, grid, mat, bone)


def scutum(b, joints):
    elbow = Vector(joints["forearm.L"])
    bone = "forearm.L"
    # Held clear of the chest: at the old offset the inner edge cut into the torso.
    shield = Shield(elbow + Vector((0.10, -0.22, -0.02)))
    cols, rows = 13, 9
    span = [(r, c) for r in range(rows) for c in range(cols)]

    def surface(push):
        return [[shield.point(-shield.half_w + 2 * shield.half_w * c / (cols - 1),
                              -shield.half_h + 2 * shield.half_h * r / (rows - 1), push)
                 for c in range(cols)] for r in range(rows)]

    front, back = surface(0.0), surface(0.022)
    b.patch("scutum", front, "roman_red", bone)
    b.patch("scutum_back", back, "wood", bone)
    border = ([(0, c) for c in range(cols)] + [(r, cols - 1) for r in range(1, rows)]
              + [(rows - 1, c) for c in range(cols - 2, -1, -1)] + [(r, 0) for r in range(rows - 2, -1, -1)])
    b.patch("scutum_rim", [[front[r][c] for r, c in border], [back[r][c] for r, c in border]],
            "leather_dark", bone, smooth=False)

    # Painted frame, winged motifs, border studs and a laurel wreath around the bronze boss.
    for sign in (-1, 1):
        shield.ribbon(b, "scutum_band", -0.30, 0.30, sign * 0.45 - 0.018, sign * 0.45 + 0.018, -0.006,
                      "linen", bone, cols=7)
        shield.panel(b, "scutum_band", sign * 0.285 - 0.018, sign * 0.285 + 0.018, -0.47, 0.47, -0.006,
                     "linen", bone, cols=2, rows=7)
        for row in (-1, 1):
            shield.ribbon(b, "scutum_wing", sign * 0.05, sign * 0.25, row * 0.30 - 0.03,
                          row * 0.30 + 0.03, -0.008, "gold", bone, cols=4)
            shield.ribbon(b, "scutum_wing", sign * 0.05, sign * 0.21, row * 0.19 - 0.022,
                          row * 0.19 + 0.022, -0.008, "gold", bone, cols=4)
            shield.ribbon(b, "scutum_wing", sign * 0.16, sign * 0.26, row * 0.36 - 0.018,
                          row * 0.36 + 0.018, -0.008, "gold", bone, cols=3)
        for d in (-0.135, 0.0, 0.135):
            b.box("scutum_stud", shield.point(d, sign * 0.45, -0.013), (0.026, 0.012, 0.026),
                  "bronze", bone)
        for i in range(6):
            theta = math.radians(-58 + 116 * i / 5)
            d, h = sign * 0.170 * math.cos(theta), 0.170 * math.sin(theta)
            b.box("scutum_wreath", shield.point(d, h, -0.011), (0.058, 0.012, 0.026), "gold", bone,
                  rot=Matrix.Rotation(math.atan2(-math.cos(theta), -sign * math.sin(theta)), 3, "Y"))
    shield.ribbon(b, "scutum_spine", -0.29, 0.29, -0.018, 0.018, -0.008, "wood", bone, cols=7)
    face = shield.point(0, 0)
    b.tube("umbo", face, face + Vector((0, -0.012, 0)), 0.115, 0.115, "bronze", bone, seg=14)
    b.tube("umbo", face + Vector((0, -0.012, 0)), face + Vector((0, -0.058, 0)), 0.086, 0.050, "bronze",
           bone, seg=12, cap=False)
    b.sphere("umbo", face + Vector((0, -0.058, 0)), 0.052, "bronze", bone, seg=10, rings=5,
             squash=(1.0, 0.62, 1.0))
    for offset in (-0.09, 0.09):
        b.box("strap", (face + elbow) * 0.5 + Vector((0, 0, offset)), (0.035, 0.26, 0.035), "leather", bone)
    # Grip bar with bronze brackets on the back of the shield.
    shield.ribbon(b, "scutum_grip", -0.16, 0.16, -0.02, 0.02, 0.036, "leather_dark", bone, cols=5)
    for sign in (-1, 1):
        b.box("scutum_grip", shield.point(sign * 0.16, 0, 0.030), (0.03, 0.034, 0.06), "bronze", bone)


def gladius(b, joints):
    wrist = Vector(joints["hand.R"])
    bone = "hand.R"
    grip = wrist + Vector((0, -0.02, -0.05))
    forward = Vector((0, -0.88, 0.47)).normalized()
    side = Vector((1, 0, 0))
    b.tube("gladius", grip - forward * 0.10, grip + forward * 0.045, 0.020, 0.020, "leather", bone, seg=6)
    b.sphere("gladius", grip - forward * 0.120, 0.034, "bronze", bone, seg=8, rings=5)
    b.tube("gladius", grip + forward * 0.045, grip + forward * 0.080, 0.056, 0.056, "bronze", bone,
           seg=8, squash=(1.0, 0.40))
    # Faceted (not smoothed) so the diamond section reads as a blade with a long point.
    b.loft("gladius", [(grip + forward * 0.080, 0.030, 0.010), (grip + forward * 0.30, 0.034, 0.010),
                       (grip + forward * 0.52, 0.030, 0.008), (grip + forward * 0.64, 0.0, 0.0)],
           "steel", bone, seg=4, frame=(side, forward.cross(side).normalized()), tip1=True,
           smooth=False)


def pugio(b, joints):
    hips = Vector(joints["hips"])
    b.tube("pugio", hips + Vector((-0.186, -0.062, 0.02)), hips + Vector((-0.202, -0.092, -0.21)),
           0.024, 0.012, "iron", "hips", seg=6, squash=(0.55, 1.0))
    b.tube("pugio", hips + Vector((-0.186, -0.062, 0.02)), hips + Vector((-0.180, -0.052, 0.10)),
           0.014, 0.014, "leather", "hips", seg=6)
    b.sphere("pugio", hips + Vector((-0.179, -0.050, 0.115)), 0.020, "bronze", "hips", seg=6, rings=4)
    # Empty scabbard on the right hip: the gladius is always drawn in these clips.
    b.tube("scabbard", hips + Vector((-0.205, -0.03, 0.03)), hips + Vector((-0.225, 0.08, -0.26)),
           0.030, 0.018, "leather_dark", "hips", seg=6, squash=(0.5, 1.0))
    b.tube("scabbard", hips + Vector((-0.205, -0.03, 0.03)), hips + Vector((-0.207, -0.02, -0.02)),
           0.034, 0.032, "bronze", "hips", seg=6, squash=(0.5, 1.0))
    b.tube("scabbard", hips + Vector((-0.222, 0.065, -0.21)), hips + Vector((-0.226, 0.085, -0.27)),
           0.022, 0.012, "bronze", "hips", seg=6, squash=(0.5, 1.0))


def pilum(b, joints):
    neck, hips = Vector(joints["head"]), Vector(joints["hips"])
    bottom = hips + Vector((0.11, 0.21, -0.08))
    top = neck + Vector((0.15, 0.20, 0.26))
    axis = (top - bottom).normalized()
    u, v = frame(axis)
    b.tube("pilum", bottom, top, 0.017, 0.015, "wood", "chest", seg=6)
    b.tube("pilum", top, top + axis * 0.06, 0.026, 0.022, "wood", "chest", seg=6)
    b.tube("pilum", top + axis * 0.06, top + axis * 0.46, 0.009, 0.007, "iron", "chest", seg=5)
    b.loft("pilum", [(top + axis * 0.46, 0.016, 0.016), (top + axis * 0.56, 0.0, 0.0)], "iron", "chest",
           seg=4, frame=(u, v), tip1=True)
    b.loft("pilum", [(bottom - axis * 0.05, 0.0, 0.0), (bottom, 0.016, 0.016)], "iron", "chest",
           seg=4, frame=(u, v), tip0=True)
    for offset in (0.30, 0.62):
        b.tube("pilum", bottom + axis * offset, bottom + axis * (offset + 0.03), 0.020, 0.020, "leather",
               "chest", seg=6)
