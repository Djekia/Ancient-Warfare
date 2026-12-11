"""Legs, torso, arms and hands of the remade legionary (bare legs, tunic, caligae)."""
import math

from mathutils import Vector

SKIN = "skin"


def legs(b, joints):
    for side in ("L", "R"):
        hip, knee, ankle = (Vector(joints[f"thigh.{side}"]), Vector(joints[f"shin.{side}"]),
                            Vector(joints[f"foot.{side}"]))
        x = hip.x
        b.loft("thigh", [(knee + Vector((0, 0, -0.03)), 0.056, 0.060),
                         (knee + Vector((0, -0.004, 0.06)), 0.066, 0.072),
                         (Vector((x, -0.006, 0.70)), 0.082, 0.090),
                         (Vector((x, -0.004, 0.84)), 0.094, 0.102),
                         (Vector((x, 0, 0.93)), 0.098, 0.106)], SKIN, f"thigh.{side}", seg=14, cap0=True)
        # The knee ball keeps the joint closed when the shin swings back.
        b.sphere("knee", knee + Vector((0, -0.006, 0)), 0.058, SKIN, f"thigh.{side}", seg=12, rings=6,
                 squash=(1.0, 1.04, 1.0))
        b.loft("shin", [(ankle + Vector((0, 0, 0.02)), 0.040, 0.046),
                        (Vector((x, 0.004, 0.20)), 0.046, 0.054),
                        (Vector((x, 0.012, 0.34)), 0.058, 0.068),
                        (Vector((x, 0.006, 0.44)), 0.054, 0.060),
                        (knee + Vector((0, 0, 0.02)), 0.056, 0.060)], SKIN, f"shin.{side}", seg=14)
        foot(b, side, ankle)


def foot(b, side, ankle):
    """Caliga: dark hobnailed sole, leather upper, pale straps over the instep and a bare toe block."""
    bone = f"foot.{side}"
    b.box("sole", ankle + Vector((0, -0.065, -0.062)), (0.100, 0.270, 0.022), "dark", bone)
    b.loft("shoe", [(ankle + Vector((0, 0.060, -0.030)), 0.038, 0.030),
                    (ankle + Vector((0, 0.010, -0.020)), 0.046, 0.040),
                    (ankle + Vector((0, -0.070, -0.032)), 0.050, 0.034),
                    (ankle + Vector((0, -0.120, -0.042)), 0.047, 0.024)], "leather_dark", bone, seg=12,
           frame=(Vector((1, 0, 0)), Vector((0, 0, 1))), cap0=True, cap1=True)
    b.box("toes", ankle + Vector((0, -0.168, -0.040)), (0.092, 0.070, 0.030), SKIN, bone)
    # Instep straps wrap the whole foot section instead of sitting on top of it.
    for y0, y1, drop, rx, ry in ((-0.005, -0.027, 0.0215, 0.050, 0.044),
                                 (-0.055, -0.077, 0.0300, 0.054, 0.038),
                                 (-0.100, -0.120, 0.0400, 0.051, 0.028)):
        b.loft("straps", [(ankle + Vector((0, y0, -drop)), rx, ry), (ankle + Vector((0, y1, -drop)), rx, ry)],
               "leather_light", bone, seg=12, frame=(Vector((1, 0, 0)), Vector((0, 0, 1))))
    for offset, radius, owner in ((0.030, 0.045, bone), (0.075, 0.047, f"shin.{side}"),
                                  (0.120, 0.048, f"shin.{side}")):
        b.loft("straps", [(ankle + Vector((0, 0, offset)), radius, radius + 0.006),
                          (ankle + Vector((0, 0, offset + 0.020)), radius, radius + 0.006)],
               "leather_light", owner, seg=12)


def torso(b, joints):
    """Tunic skirt (hem follows the thighs), waist filler and the upper chest under the armour."""
    sections = [(Vector((0, 0, 0.63)), 0.225, 0.190),
                (Vector((0, 0, 0.74)), 0.215, 0.180),
                (Vector((0, 0, 0.86)), 0.200, 0.165),
                (Vector((0, 0, 0.98)), 0.190, 0.150)]
    seg = 20
    weights = []
    for centre, rx, ry in sections:
        for s in range(seg):
            x = math.cos(2 * math.pi * s / seg) * rx
            if centre.z > 0.80 or abs(x) < 0.02:
                weights.append("hips")
            else:
                weights.append("thigh.L" if x > 0 else "thigh.R")
    b.loft("skirt", sections, "roman_red", "hips", seg=seg, weights=weights)

    b.loft("waist", [(Vector((0, 0, 0.95)), 0.186, 0.148),
                     (Vector((0, 0, 1.04)), 0.182, 0.144),
                     (Vector((0, 0, 1.12)), 0.190, 0.150)], "roman_red", "spine", seg=18)
    b.loft("chest", [(Vector((0, 0, 1.18)), 0.196, 0.154),
                     (Vector((0, 0, 1.30)), 0.208, 0.162),
                     (Vector((0, 0, 1.40)), 0.212, 0.160),
                     (Vector((0, 0, 1.45)), 0.160, 0.130),
                     (Vector((0, 0, 1.49)), 0.085, 0.080)], "roman_red", "chest", seg=18, cap0=True)


def arms(b, joints):
    for side in ("L", "R"):
        shoulder, elbow, wrist = (Vector(joints[f"upper_arm.{side}"]), Vector(joints[f"forearm.{side}"]),
                                  Vector(joints[f"hand.{side}"]))
        b.loft("upper_arm", [(elbow + Vector((0, 0, -0.02)), 0.046, 0.050),
                             (Vector((shoulder.x, 0, 1.24)), 0.056, 0.060),
                             (Vector((shoulder.x, 0, 1.34)), 0.066, 0.070),
                             (shoulder + Vector((0, 0, 0.02)), 0.070, 0.074)], SKIN, f"upper_arm.{side}",
               seg=14)
        b.loft("sleeve", [(Vector((shoulder.x, 0, 1.29)), 0.071, 0.075),
                          (Vector((shoulder.x, 0, 1.37)), 0.078, 0.082),
                          (shoulder + Vector((0, 0, 0.05)), 0.074, 0.078)], "roman_red", f"upper_arm.{side}",
               seg=14)
        b.sphere("elbow", elbow, 0.050, SKIN, f"upper_arm.{side}", seg=8, rings=5)
        b.loft("forearm", [(wrist + Vector((0, 0, 0.01)), 0.032, 0.036),
                           (Vector((wrist.x, wrist.y * 0.6, 1.00)), 0.040, 0.044),
                           (Vector((elbow.x, 0, 1.10)), 0.048, 0.052),
                           (elbow + Vector((0, 0, 0.01)), 0.047, 0.050)], SKIN, f"forearm.{side}", seg=14)
        hand(b, side, wrist)


def hand(b, side, wrist):
    """Closed fist: the right one wraps the gladius grip, the left one the shield strap."""
    bone = f"hand.{side}"
    sign = 1 if side == "L" else -1
    b.loft("hand", [(wrist + Vector((0, 0, -0.005)), 0.030, 0.036),
                    (wrist + Vector((0, -0.004, -0.045)), 0.036, 0.044),
                    (wrist + Vector((0, -0.008, -0.085)), 0.034, 0.042)], SKIN, bone, seg=8,
           cap0=True, cap1=True)
    for i in range(4):
        b.box("fingers", wrist + Vector((sign * 0.012, -0.036 + i * 0.022, -0.105)),
              (0.05, 0.019, 0.045), SKIN, bone)
    b.tube("fingers", wrist + Vector((sign * 0.02, -0.045, -0.05)),
           wrist + Vector((sign * 0.03, -0.06, -0.095)), 0.012, 0.010, SKIN, bone, seg=6)
