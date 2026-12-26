"""Rebuild & bake:
1. Seleucid Silver Shield (fixes invisible sarissa caused by 4999-tri decimation).
2. Roman Hastati, Auxilia, Sagittarii, Militia (bright Italian skin, clean fierce Roman faces,
   closer natural gladius grip on Hastati).
3. Roman Principes (full rework matching reference photo: bronze Montefortino helmet with dark
   plume & cheekguards, dark iron lorica hamata with crimson shoulder doublings & bronze clasp,
   white undertunic, leather belt, tall curved crimson oval scutum with bronze umbo, sunburst,
   crescent/star & white scrolls, gladius + crimson scabbard, caligae sandals; < 15,000 tris).

Run headless via Blender 5.2:
  blender -b -t 4 --python tools/art/rebuild_roman_and_silver.py
"""
import math
from math import cos, sin, pi, tau
from pathlib import Path
import struct
import sys

import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

ROOT = Path(r"c:\Users\user\Desktop\Ancient Warfare")
UNITY_UNITS = ROOT / "AncientWarfareUnity" / "Assets" / "Resources" / "Units"
TOOLS_ART = ROOT / "AncientWarfareUnity" / "tools" / "art"
WARRIOR_FACES_BLEND = ROOT / "roman-units" / "Republican warrior faces review" / "Republican Infantry - Warrior Faces.blend"
SILVER_GLB = ROOT / "unit-rigs" / "silver_shield" / "silver_shield.glb"
PREVIEW_DIR = Path(r"C:\Users\user\.gemini\antigravity\brain\f94921db-1b55-43da-99b6-dee91d1fe646\scratch\unit_renders")

sys.path.insert(0, str(TOOLS_ART))
import bake_roman_units as bru
import bake_republican_roster as brr
import republican_kits as rk
from generate_units import HUMAN_PARENTS, attack_pose, set_pose

# Fair Italian white skin palette (linear RGB -> healthy warm Mediterranean white in Unity sRGB)
SKIN_ITALIAN = (0.68, 0.48, 0.36)
SKIN_FOLDS = (0.54, 0.36, 0.26)
LIP_TONE = (0.52, 0.30, 0.24)
BROW_DARK = (0.048, 0.032, 0.022)
EYE_SCLERA = (0.90, 0.88, 0.84)
EYE_IRIS = (0.14, 0.09, 0.05)
EYE_PUPIL = (0.015, 0.012, 0.012)


def make_mat(name, rgb, metal=0.0, rough=0.65, team=False):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*rgb, 1.0)
    mat.use_nodes = True
    p = mat.node_tree.nodes.get("Principled BSDF")
    if p:
        p.inputs["Base Color"].default_value = (*rgb, 1.0)
        p.inputs["Metallic"].default_value = metal
        p.inputs["Roughness"].default_value = rough
    mat["Team tint"] = team
    return mat


def set_mat_rgb(mat, rgb):
    mat.diffuse_color = (*rgb, 1.0)
    if mat.use_nodes:
        p = mat.node_tree.nodes.get("Principled BSDF")
        if p:
            p.inputs["Base Color"].default_value = (*rgb, 1.0)


def add_mesh_obj(collection, name, verts, faces, mat, smooth=True):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    me.update()
    if mat:
        me.materials.append(mat)
    for poly in me.polygons:
        poly.use_smooth = smooth
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new(name, me)
    collection.objects.link(obj)
    return obj


def add_loft(collection, name, rings, mat, seg=18, cap0=True, cap1=True, smooth=True):
    """rings: list of (Vector center, rx, ry) horizontal ellipses stacked in Z."""
    verts = []
    for c, rx, ry in rings:
        for k in range(seg):
            a = k * tau / seg
            verts.append(Vector((c.x + rx * cos(a), c.y + ry * sin(a), c.z)))
    faces = []
    for r in range(len(rings) - 1):
        b0 = r * seg
        b1 = (r + 1) * seg
        for k in range(seg):
            kn = (k + 1) % seg
            faces.append((b0 + k, b0 + kn, b1 + kn, b1 + k))
    if cap0 and len(rings) > 0:
        c0 = len(verts)
        verts.append(rings[0][0].copy())
        for k in range(seg):
            faces.append((c0, (k + 1) % seg, k))
    if cap1 and len(rings) > 0:
        c1 = len(verts)
        verts.append(rings[-1][0].copy())
        top = (len(rings) - 1) * seg
        for k in range(seg):
            faces.append((c1, top + k, top + (k + 1) % seg))
    return add_mesh_obj(collection, name, verts, faces, mat, smooth=smooth)


def add_tube(collection, name, p0, p1, r0, r1, mat, seg=10, cap=True, smooth=True):
    p0, p1 = Vector(p0), Vector(p1)
    axis = p1 - p0
    if axis.length < 1e-6:
        return None
    axis.normalize()
    u = axis.cross(Vector((0, 0, 1)))
    if u.length < 0.05:
        u = axis.cross(Vector((1, 0, 0)))
    u.normalize()
    v = axis.cross(u).normalized()
    verts = []
    for p, r in ((p0, r0), (p1, r1)):
        for k in range(seg):
            a = k * tau / seg
            verts.append(p + (u * cos(a) + v * sin(a)) * r)
    faces = [(k, (k + 1) % seg, seg + (k + 1) % seg, seg + k) for k in range(seg)]
    if cap:
        faces.append(tuple(reversed(range(seg))))
        faces.append(tuple(range(seg, 2 * seg)))
    return add_mesh_obj(collection, name, verts, faces, mat, smooth=smooth)


def add_ellipsoid(collection, name, center, radii, mat, seg=14, rings=10, rot=None, smooth=True):
    c = Vector(center)
    rx, ry, rz = radii
    rm = Euler(rot).to_matrix() if rot else Matrix.Identity(3)
    verts = []
    for r in range(rings + 1):
        phi = -pi * 0.5 + pi * r / rings
        cp, sp = cos(phi), sin(phi)
        for s in range(seg):
            th = s * tau / seg
            p = Vector((rx * cp * cos(th), ry * cp * sin(th), rz * sp))
            verts.append(c + rm @ p)
    faces = []
    for r in range(rings):
        b0 = r * seg
        b1 = (r + 1) * seg
        for s in range(seg):
            sn = (s + 1) % seg
            faces.append((b0 + s, b0 + sn, b1 + sn, b1 + s))
    return add_mesh_obj(collection, name, verts, faces, mat, smooth=smooth)


def add_box(collection, name, center, size, mat, rot=None, smooth=False):
    c = Vector(center)
    hx, hy, hz = size[0] * 0.5, size[1] * 0.5, size[2] * 0.5
    rm = Euler(rot).to_matrix() if rot else Matrix.Identity(3)
    corners = [
        Vector((-hx, -hy, -hz)), Vector((hx, -hy, -hz)),
        Vector((hx, hy, -hz)), Vector((-hx, hy, -hz)),
        Vector((-hx, -hy, hz)), Vector((hx, -hy, hz)),
        Vector((hx, hy, hz)), Vector((-hx, hy, hz)),
    ]
    verts = [c + rm @ p for p in corners]
    faces = [
        (0, 3, 2, 1), (4, 5, 6, 7),
        (0, 1, 5, 4), (2, 3, 7, 6),
        (0, 4, 7, 3), (1, 2, 6, 5),
    ]
    return add_mesh_obj(collection, name, verts, faces, mat, smooth=smooth)


def build_angry_roman_head(collection, hc, skin_mat, fold_mat, lip_mat, hair_mat,
                           sclera_mat, iris_mat, pupil_mat, with_beard=False, parent=None):
    """Sculpted, clean, symmetrical angry Roman warrior head facing -Y at center hc."""
    hc = Vector(hc)
    created = []
    def reg(o):
        if o is not None:
            if parent is not None:
                o.parent = parent
            created.append(o)
        return o
    # 1. Sculpted anatomical head (cranium + brow ridge + cheekbones + strong square Roman jaw)
    seg, rings = 18, 12
    verts = []
    for r in range(rings + 1):
        v = r / rings
        phi = -pi * 0.5 + pi * v
        cp, sp = cos(phi), sin(phi)
        for s in range(seg):
            th = s * tau / seg  # -pi/2 is front (-Y)
            ct, st = cos(th), sin(th)
            # Base cranial ellipsoid
            x = 0.080 * cp * ct
            y = 0.094 * cp * st
            z = 0.114 * sp
            # Front face shaping (st < 0)
            front = max(0.0, -st)
            # Strong square Roman jaw & chin below z = -0.02
            if sp < -0.15:
                jaw_t = min(1.0, (-sp - 0.15) / 0.65)
                # Flatten sides of jaw & give strong gonial corners
                x *= 1.0 - 0.14 * jaw_t + 0.10 * jaw_t * (abs(ct) ** 2)
                # Prominent chin forward
                if sp < -0.45 and abs(ct) < 0.45:
                    chin = (1.0 - abs(ct) / 0.45) * min(1.0, (-sp - 0.45) / 0.35)
                    y -= 0.011 * chin * front
            # Subtle recessed eye sockets around z ~ +0.014, x ~ +-0.031
            eye_dist_l = math.hypot(x - 0.030, (z - 0.015) * 1.45)
            eye_dist_r = math.hypot(x + 0.030, (z - 0.015) * 1.45)
            socket = max(0.0, 1.0 - min(eye_dist_l, eye_dist_r) / 0.024)
            if st < -0.35:
                y += 0.012 * (socket ** 1.6) * front
            # Strong angry furrowed supraorbital brow ridge (angles down toward nose bridge!)
            brow_z = 0.033 - 0.008 * max(0.0, 1.0 - abs(x) / 0.042)
            brow_d = abs(z - brow_z)
            if st < -0.35 and abs(x) < 0.056 and brow_d < 0.015:
                brow_f = (1.0 - brow_d / 0.015) * (1.0 - (abs(x) / 0.056) ** 2)
                y -= 0.011 * brow_f * front
            # High cheekbones
            cheek_d = math.hypot(abs(x) - 0.050, (z + 0.010) * 1.3)
            if st < -0.15 and cheek_d < 0.028:
                y -= 0.006 * (1.0 - cheek_d / 0.028) * front
                x += math.copysign(0.004 * (1.0 - cheek_d / 0.028), x)
            verts.append(hc + Vector((x, y, z)))

    faces = []
    for r in range(rings):
        b0, b1 = r * seg, (r + 1) * seg
        for s in range(seg):
            sn = (s + 1) % seg
            faces.append((b0 + s, b0 + sn, b1 + sn, b1 + s))
    reg(add_mesh_obj(collection, "Head · sculpted Roman face", verts, faces, skin_mat, smooth=True))

    # 2. Prominent aquiline Roman nose (bridge -> tip -> nostril wings)
    reg(add_tube(collection, "Head · nose bridge",
             hc + Vector((0, -0.088, 0.022)), hc + Vector((0, -0.109, -0.016)),
             0.010, 0.013, skin_mat, seg=8))
    reg(add_ellipsoid(collection, "Head · nose tip",
                  hc + Vector((0, -0.106, -0.018)), (0.013, 0.012, 0.011), skin_mat, seg=10, rings=6))
    for sign in (-1, 1):
        reg(add_ellipsoid(collection, f"Head · nostril wing {sign}",
                      hc + Vector((sign * 0.012, -0.098, -0.021)), (0.007, 0.007, 0.006), skin_mat, seg=8, rings=5))

    # 3. Fierce inset eyes: sclera sphere + dark iris + black pupil + stern angled heavy brow/eyelid
    for sign in (-1, 1):
        ex = sign * 0.029
        ey = -0.083
        ez = 0.014
        reg(add_ellipsoid(collection, f"Eye · sclera {sign}",
                      hc + Vector((ex, ey, ez)), (0.0135, 0.0085, 0.0085), sclera_mat, seg=8, rings=4))
        reg(add_ellipsoid(collection, f"Eye · iris {sign}",
                      hc + Vector((ex, ey - 0.0058, ez)), (0.0070, 0.0045, 0.0068), iris_mat, seg=8, rings=4))
        reg(add_ellipsoid(collection, f"Eye · pupil {sign}",
                      hc + Vector((ex, ey - 0.0086, ez)), (0.0036, 0.0025, 0.0036), pupil_mat, seg=6, rings=3))
        # Heavy angry angled upper eyelid (slopes downward toward nose for fierce Roman scowl!)
        reg(add_tube(collection, f"Eye · upper lid {sign}",
                 hc + Vector((sign * 0.014, ey - 0.0075, ez + 0.0050)),
                 hc + Vector((sign * 0.044, ey - 0.0030, ez + 0.0095)),
                 0.0040, 0.0036, fold_mat, seg=5))
        # Lower eyelid rim
        reg(add_tube(collection, f"Eye · lower lid {sign}",
                 hc + Vector((sign * 0.017, ey - 0.0065, ez - 0.0068)),
                 hc + Vector((sign * 0.042, ey - 0.0020, ez - 0.0058)),
                 0.0026, 0.0024, fold_mat, seg=5))
        # Thick angry furrowed Roman eyebrow (V-angled toward nose bridge)
        reg(add_tube(collection, f"Head · angry brow {sign}",
                 hc + Vector((sign * 0.007, -0.096, 0.026)),
                 hc + Vector((sign * 0.048, -0.083, 0.037)),
                 0.0062, 0.0050, hair_mat, seg=5))
        # Sculpted ears
        reg(add_ellipsoid(collection, f"Head · ear {sign}",
                      hc + Vector((sign * 0.080, 0.006, 0.004)), (0.011, 0.017, 0.028), skin_mat, seg=6, rings=4))

    # 4. Stern grimacing Roman mouth (upper & lower lip + dark tense seam)
    reg(add_tube(collection, "Head · upper lip",
             hc + Vector((-0.021, -0.089, -0.043)), hc + Vector((0.021, -0.089, -0.043)),
             0.0052, 0.0052, lip_mat, seg=6))
    reg(add_tube(collection, "Head · lower lip",
             hc + Vector((-0.018, -0.089, -0.050)), hc + Vector((0.018, -0.089, -0.050)),
             0.0050, 0.0050, lip_mat, seg=6))
    reg(add_tube(collection, "Head · mouth seam",
             hc + Vector((-0.022, -0.092, -0.047)), hc + Vector((0.022, -0.092, -0.047)),
             0.0020, 0.0020, hair_mat, seg=5))

    # 5. Full cropped Roman hair cap around forehead, sides, crown & back
    reg(add_ellipsoid(collection, "Head · cropped hair",
                  hc + Vector((0, 0.006, 0.036)), (0.084, 0.094, 0.088), hair_mat, seg=12, rings=6))

    # 6. Optional fierce short Roman beard & mustache (for Principes matching reference photo!)
    if with_beard:
        for sign in (-1, 1):
            reg(add_tube(collection, f"Head · mustache {sign}",
                     hc + Vector((sign * 0.003, -0.095, -0.035)),
                     hc + Vector((sign * 0.028, -0.085, -0.048)),
                     0.0068, 0.0055, hair_mat, seg=6))
        reg(add_ellipsoid(collection, "Head · chin beard",
                      hc + Vector((0, -0.074, -0.078)), (0.040, 0.032, 0.036), hair_mat, seg=12, rings=7))
        for sign in (-1, 1):
            reg(add_tube(collection, f"Head · jaw beard {sign}",
                     hc + Vector((sign * 0.028, -0.072, -0.074)),
                     hc + Vector((sign * 0.064, -0.030, -0.046)),
                     0.016, 0.012, hair_mat, seg=8))


def rebake_silver_shield():
    print("\n=== 1. RE-BAKING SILVER SHIELD (NO DECIMATION) ===", flush=True)
    out = UNITY_UNITS / "silver_shield.bytes"
    bru.bake(SILVER_GLB, out)
    # Verify sarissa vertices survived in silver_shield.bytes
    data = out.read_bytes()
    vc, ic = struct.unpack_from("<HI", data, 7)
    max_y = -1e9
    high_cnt = 0
    off = 13
    for _ in range(vc):
        x, y, z = struct.unpack_from("<3f", data, off)
        off += 28
        if y > max_y:
            max_y = y
        if y > 2.2:
            high_cnt += 1
    print(f"silver_shield verified: verts={vc}, tris={ic//3}, maxY={max_y:.2f}, high_verts(y>2.2)={high_cnt}", flush=True)


def rebuild_hastati_and_light_infantry():
    print("\n=== 2. REBUILDING HASTATI, AUXILIA, SAGITTARII, MILITIA ===", flush=True)
    bpy.ops.wm.open_mainfile(filepath=str(WARRIOR_FACES_BLEND))
    scene = bpy.context.scene
    hastatus = next(c for c in scene.collection.children if c.name.startswith("01"))

    # A. Brighten all Hastatus skin materials to fair Italian white!
    skin_mat = None
    fold_mat = None
    lip_mat = None
    hair_mat = None
    for m in bpy.data.materials:
        ln = m.name.lower()
        if "hastatus" in ln and "skin folds" in ln:
            set_mat_rgb(m, SKIN_FOLDS)
            fold_mat = m
        elif "hastatus" in ln and "skin" in ln:
            set_mat_rgb(m, SKIN_ITALIAN)
            skin_mat = m
        elif "hastatus" in ln and "lip" in ln:
            set_mat_rgb(m, LIP_TONE)
            lip_mat = m
        elif "brow and beard" in ln:
            hair_mat = m

    if skin_mat is None:
        skin_mat = make_mat("Hastatus · skin", SKIN_ITALIAN)
    if fold_mat is None:
        fold_mat = make_mat("Hastatus · skin folds", SKIN_FOLDS)
    if lip_mat is None:
        lip_mat = make_mat("Hastatus · lip tone", LIP_TONE)
    if hair_mat is None:
        hair_mat = make_mat("Brow and beard", BROW_DARK)
    sclera_mat = make_mat("Roman · sclera", EYE_SCLERA, rough=0.35)
    iris_mat = make_mat("Roman · iris", EYE_IRIS, rough=0.30)
    pupil_mat = make_mat("Roman · pupil", EYE_PUPIL, rough=0.20)

    # B. Find Hastatus root parent (so preview & local coords stay 100% aligned!), then remove old head
    hastatus_parent = next((o.parent for o in hastatus.objects if o.type == "MESH" and o.parent is not None), None)
    remove_prefixes = (
        "hastatus head", "mouth ·", "low angled brow", "eye ·", "nostril ·"
    )
    for obj in list(hastatus.objects):
        if obj.type == "MESH" and obj.name.lower().startswith(remove_prefixes):
            bpy.data.objects.remove(obj, do_unlink=True)

    # C. Build clean, detailed, mighty angry Roman face at exact head center (0, 0.0, 1.582)
    build_angry_roman_head(
        hastatus, Vector((0.0, -0.002, 1.582)),
        skin_mat, fold_mat, lip_mat, hair_mat,
        sclera_mat, iris_mat, pupil_mat, with_beard=False, parent=hastatus_parent
    )

    # D. Generate light variants (auxilia, sagittarii, militia) BEFORE repositioning Hastati's sword arm
    #    so their spears/javelins/bows remain perfectly seated in their hands!
    variants = rk.make_variants(scene, hastatus)

    # E. Reposition Hastati's right forearm, hand, and gladius closer to the body in a natural ready stance!
    #    Old right hand sat at (-0.333, -0.18, 1.278) with blade sticking out to X=-0.75, Z=1.69.
    #    New right hand sits naturally near right hip/rib at (-0.255, -0.22, 1.125), sword angled forward (-Y)!
    old_hand = Vector((-0.333, -0.180, 1.278))
    new_hand = Vector((-0.258, -0.225, 1.125))
    hand_delta = new_hand - old_hand
    elbow = Vector((-0.290, 0.005, 1.155))

    # Smoothly move right arm forearm/wrist + right hand objects inward
    for obj in hastatus.objects:
        if obj.type != "MESH":
            continue
        ln = obj.name.lower()
        verts = obj.data.vertices
        if not verts:
            continue
        cx = sum(v.co.x for v in verts) / len(verts)
        if cx >= 0.0:
            continue
        if ln.startswith(("hand ·", "wrist")):
            for v in verts:
                v.co += hand_delta
            obj.data.update()
        elif ln.startswith("arm ·"):
            for v in verts:
                # Blend from 0 at shoulder (y > -0.01, z > 1.22) to 1 at wrist (near old_hand)
                t = max(0.0, min(1.0, (0.04 - v.co.y) / 0.20))
                v.co += hand_delta * (t * t)
            obj.data.update()
        elif ln.startswith("short sword"):
            # Re-orient gladius around old_hand so it points naturally forward (-Y) & slightly up,
            # close to the body instead of sticking 75cm straight out to -X!
            # Old blade vector was approx (-0.38, -0.04, +0.35) normalized -> angle ~45 deg to -X/+Z.
            # Desired blade vector: (-0.06, -0.94, +0.34) (forward and ready close to right side).
            old_dir = Vector((-0.38, -0.04, 0.35)).normalized()
            new_dir = Vector((-0.07, -0.94, 0.33)).normalized()
            q = old_dir.rotation_difference(new_dir)
            for v in verts:
                rel = v.co - old_hand
                v.co = new_hand + (q @ rel)
            obj.data.update()

    # Patch brr.joints for hastati so hand.R tracks the closer guard pose cleanly!
    orig_joints = brr.joints
    def patched_joints(unit):
        j = orig_joints(unit)
        if unit == "hastati":
            j["forearm.R"] = (-0.280, -0.015, 1.115)
            j["hand.R"] = (-0.258, -0.225, 1.125)
        return j
    brr.joints = patched_joints

    # Bake hastati, auxilia, sagittarii, militia
    targets = {
        "hastati": hastatus,
        "auxilia": variants["auxilia"],
        "sagittarii": variants["sagittarii"],
        "militia": variants["militia"],
    }
    for unit, col in targets.items():
        brr.write(unit, col, UNITY_UNITS / f"{unit}.bytes")

    brr.joints = orig_joints
    return targets


def build_and_bake_principes():
    """Build bespoke Republican Principes matching reference photo (< 15,000 tris) and bake to AWM1."""
    print("\n=== 3. BUILDING & BAKING REWORKED PRINCIPES (< 15k POLYS) ===", flush=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    col = bpy.data.collections.new("Principes")
    scene.collection.children.link(col)

    # Materials matched directly to user's reference photo (media_1797170306815_7c3df936.jpg)
    m_skin = make_mat("Principes · skin", SKIN_ITALIAN, rough=0.68)
    m_fold = make_mat("Principes · skin folds", SKIN_FOLDS, rough=0.72)
    m_lip = make_mat("Principes · lip tone", LIP_TONE, rough=0.65)
    m_hair = make_mat("Principes · hair and beard", (0.055, 0.038, 0.028), rough=0.80)
    m_sclera = make_mat("Principes · sclera", EYE_SCLERA, rough=0.35)
    m_iris = make_mat("Principes · iris", EYE_IRIS, rough=0.30)
    m_pupil = make_mat("Principes · pupil", EYE_PUPIL, rough=0.20)

    m_bronze = make_mat("Montefortino · bronze", (0.58, 0.45, 0.14), metal=0.85, rough=0.36)
    m_bronze_bright = make_mat("Umbo · bright bronze", (0.72, 0.57, 0.18), metal=0.90, rough=0.28)
    m_plume = make_mat("Helmet · dark horsehair plume", (0.065, 0.048, 0.040), rough=0.88)
    m_mail = make_mat("Lorica hamata · iron mail", (0.145, 0.160, 0.155), metal=0.65, rough=0.62)
    m_crimson = make_mat("Humeralia · crimson cloth", (0.52, 0.10, 0.075), rough=0.74, team=True)
    m_tunic = make_mat("Undertunic · white wool", (0.82, 0.79, 0.72), rough=0.80)
    m_leather = make_mat("Cingulum · brown leather", (0.20, 0.105, 0.050), rough=0.68)
    m_leather_dark = make_mat("Caligae · dark leather", (0.11, 0.062, 0.032), rough=0.70)
    m_steel = make_mat("Gladius · forged steel", (0.64, 0.67, 0.71), metal=0.92, rough=0.24)
    m_iron_rim = make_mat("Scutum · iron rim", (0.28, 0.30, 0.32), metal=0.82, rough=0.40)
    m_scutum_red = make_mat("Scutum · crimson face", (0.48, 0.075, 0.065), rough=0.62, team=True)
    m_scutum_white = make_mat("Scutum · white paint", (0.88, 0.86, 0.80), rough=0.65)
    m_scutum_sun = make_mat("Scutum · orange gold emblem", (0.82, 0.44, 0.08), rough=0.55)
    m_wood = make_mat("Scutum · dark wood spina", (0.18, 0.10, 0.05), rough=0.75)

    # Joint coordinates (facing -Y, Z up; matching battle rig scale ~1.72m head / ~1.92m plume)
    j = {
        "hips": (0.0, 0.0, 0.94),
        "spine": (0.0, 0.0, 1.08),
        "chest": (0.0, 0.0, 1.28),
        "head": (0.0, 0.0, 1.49),
        "thigh.L": (0.105, -0.02, 0.89),
        "shin.L": (0.118, -0.07, 0.50),
        "foot.L": (0.125, -0.09, 0.09),
        "thigh.R": (-0.105, 0.02, 0.89),
        "shin.R": (-0.118, 0.06, 0.50),
        "foot.R": (-0.125, 0.08, 0.09),
        "upper_arm.L": (0.195, 0.00, 1.34),
        "forearm.L": (0.295, -0.06, 1.14),
        "hand.L": (0.265, -0.25, 1.12),
        "upper_arm.R": (-0.195, 0.00, 1.34),
        "forearm.R": (-0.255, -0.04, 1.12),
        "hand.R": (-0.245, -0.20, 0.96),
    }

    # --- 1. LEGS & CALIGAE SANDALS (muscular Italian white legs + strapped military sandals) ---
    for side, sign, y_off in (("L", 1, -0.075), ("R", -1, 0.070)):
        cx = sign * 0.115
        # Thigh + knee + sculpted calf + ankle
        leg_rings = [
            (Vector((cx * 0.92, y_off * 0.25, 0.88)), 0.086, 0.092),
            (Vector((cx * 0.98, y_off * 0.55, 0.72)), 0.078, 0.082),
            (Vector((cx * 1.02, y_off * 0.82, 0.54)), 0.062, 0.066),  # knee
            (Vector((cx * 1.04, y_off * 0.95 + 0.012, 0.38)), 0.066, 0.072),  # calf muscle
            (Vector((cx * 1.06, y_off * 1.00, 0.20)), 0.046, 0.050),  # lower shin
            (Vector((cx * 1.08, y_off * 1.02, 0.10)), 0.040, 0.044),  # ankle
        ]
        add_loft(col, f"Leg · {side}", leg_rings, m_skin, seg=14)

        # Foot (arch + toes)
        fx, fy = cx * 1.08, y_off * 1.02
        add_ellipsoid(col, f"Foot · {side}", (fx, fy - 0.055, 0.052), (0.048, 0.115, 0.036), m_skin, seg=12, rings=7)
        # Caligae contoured thick sole (flat bottom at Z=0.0!)
        sole_rings = [
            (Vector((fx, fy - 0.055, 0.000)), 0.052, 0.125),
            (Vector((fx, fy - 0.055, 0.024)), 0.053, 0.127),
        ]
        add_loft(col, f"Sandal · sole {side}", sole_rings, m_leather_dark, seg=14)
        # Caligae straps: snug fitted ankle collar + 4 lattice instep straps
        add_loft(col, f"Sandal · ankle collar {side}", [
            (Vector((fx, fy + 0.004, 0.075)), 0.043, 0.048),
            (Vector((fx, fy + 0.004, 0.135)), 0.044, 0.048),
        ], m_leather, seg=12, cap0=True, cap1=True)
        for idx, sy in enumerate((-0.015, -0.052, -0.088, -0.120)):
            add_tube(col, f"Sandal · strap {side} {idx}",
                     (fx - 0.048, fy + sy, 0.025), (fx + 0.048, fy + sy, 0.025),
                     0.010, 0.010, m_leather, seg=6)
            add_tube(col, f"Sandal · top strap {side} {idx}",
                     (fx - 0.045, fy + sy, 0.035), (fx, fy + sy - 0.005, 0.082 - idx * 0.011),
                     0.008, 0.008, m_leather, seg=6)
            add_tube(col, f"Sandal · top strapR {side} {idx}",
                     (fx + 0.045, fy + sy, 0.035), (fx, fy + sy - 0.005, 0.082 - idx * 0.011),
                     0.008, 0.008, m_leather, seg=6)

    # --- 2. WHITE PLEATED UNDERTUNIC (visible below mail hem & sleeves) ---
    tunic_rings = [
        (Vector((0, 0, 0.65)), 0.245, 0.185),
        (Vector((0, 0, 0.78)), 0.225, 0.165),
        (Vector((0, 0, 0.94)), 0.195, 0.140),
        (Vector((0, 0, 1.38)), 0.190, 0.130),
    ]
    add_loft(col, "Undertunic · white skirt", tunic_rings, m_tunic, seg=20)
    # Subtle pleated folds at bottom of white tunic skirt
    for k in range(10):
        a = k * tau / 10
        add_tube(col, f"Undertunic · pleat {k}",
                 (0.21 * cos(a), 0.155 * sin(a), 0.78),
                 (0.238 * cos(a), 0.180 * sin(a), 0.655),
                 0.014, 0.018, m_tunic, seg=6)

    # --- 3. DARK IRON LORICA HAMATA (CHAINMAIL SHIRT) + CRIMSON HUMERALIA + BRONZE CLASP ---
    mail_rings = [
        (Vector((0, 0, 0.78)), 0.228, 0.168),  # mail hem over white tunic
        (Vector((0, 0, 0.95)), 0.185, 0.136),  # belted waist
        (Vector((0, 0, 1.12)), 0.206, 0.146),  # ribcage
        (Vector((0, 0, 1.28)), 0.224, 0.152),  # broad chest
        (Vector((0, 0, 1.40)), 0.205, 0.132),  # shoulders
        (Vector((0, 0, 1.44)), 0.095, 0.088),  # neck opening
    ]
    add_loft(col, "Hamata · dark iron chainmail", mail_rings, m_mail, seg=22)

    # Short mail sleeves + white undertunic sleeve cuffs
    for side, sign in (("L", 1), ("R", -1)):
        sh = Vector((sign * 0.185, 0.0, 1.35))
        mid = Vector((sign * 0.265, -0.025, 1.22))
        cuff = Vector((sign * 0.280, -0.032, 1.18))
        add_tube(col, f"Hamata · mail sleeve {side}", sh, mid, 0.084, 0.072, m_mail, seg=12)
        add_tube(col, f"Undertunic · sleeve cuff {side}", mid, cuff, 0.076, 0.068, m_tunic, seg=12)

    # Crimson shoulder doublings (Humeralia) with pale white trim — iconic detail from photo!
    for sign in (-1, 1):
        # Front strap over shoulder down onto chest
        add_box(col, f"Humeralia · front {sign}",
                (sign * 0.118, -0.138, 1.315), (0.092, 0.032, 0.195), m_crimson, rot=(0.14, sign * 0.08, 0.0))
        add_box(col, f"Humeralia · trimF {sign}",
                (sign * 0.118, -0.141, 1.315), (0.102, 0.022, 0.204), m_tunic, rot=(0.14, sign * 0.08, 0.0))
        # Shoulder arch over top
        add_box(col, f"Humeralia · top {sign}",
                (sign * 0.132, 0.0, 1.415), (0.096, 0.220, 0.034), m_crimson, rot=(0.0, sign * 0.18, 0.0))
        # Back shoulder cape flap
        add_box(col, f"Humeralia · back {sign}",
                (sign * 0.118, 0.135, 1.305), (0.105, 0.030, 0.210), m_crimson, rot=(-0.12, 0.0, 0.0))
    # Bronze double-hook chest clasp connecting the two crimson humeralia flaps
    add_tube(col, "Humeralia · bronze clasp bar",
             (-0.075, -0.162, 1.295), (0.075, -0.162, 1.295), 0.009, 0.009, m_bronze_bright, seg=8)
    add_ellipsoid(col, "Humeralia · bronze center stud",
                  (0.0, -0.166, 1.295), (0.022, 0.012, 0.022), m_bronze_bright, seg=10, rings=6)
    for sign in (-1, 1):
        add_ellipsoid(col, f"Humeralia · bronze rivet {sign}",
                      (sign * 0.078, -0.160, 1.295), (0.014, 0.010, 0.014), m_bronze_bright, seg=8, rings=5)

    # Leather Cingulum Belt + Bronze Buckle
    add_loft(col, "Belt · leather cingulum", [
        (Vector((0, 0, 0.93)), 0.194, 0.146),
        (Vector((0, 0, 0.99)), 0.194, 0.146),
    ], m_leather, seg=20)
    add_box(col, "Belt · bronze buckle", (0.0, -0.150, 0.960), (0.056, 0.018, 0.048), m_bronze_bright)

    # --- 4. ARMS & HANDS (natural heroic combat posture matching photo, seamless elbow joints) ---
    # Left arm holding Scutum
    add_tube(col, "Arm · upper L", (0.205, 0.00, 1.32), (0.295, -0.06, 1.14), 0.062, 0.052, m_skin, seg=12)
    add_ellipsoid(col, "Arm · elbow L", (0.295, -0.06, 1.14), (0.052, 0.052, 0.052), m_skin, seg=10, rings=6)
    add_tube(col, "Arm · fore L", (0.295, -0.06, 1.14), (0.265, -0.25, 1.12), 0.050, 0.040, m_skin, seg=12)
    add_ellipsoid(col, "Hand · L", (0.265, -0.26, 1.12), (0.042, 0.048, 0.038), m_skin, seg=10, rings=6)

    # Right arm relaxed/ready by right hip holding Gladius (exact pose from photo!)
    add_tube(col, "Arm · upper R", (-0.205, 0.00, 1.32), (-0.260, -0.04, 1.12), 0.062, 0.052, m_skin, seg=12)
    add_ellipsoid(col, "Arm · elbow R", (-0.260, -0.04, 1.12), (0.052, 0.052, 0.052), m_skin, seg=10, rings=6)
    add_tube(col, "Arm · fore R", (-0.260, -0.04, 1.12), (-0.245, -0.19, 0.96), 0.050, 0.040, m_skin, seg=12)
    add_ellipsoid(col, "Hand · R", (-0.245, -0.205, 0.955), (0.042, 0.046, 0.038), m_skin, seg=10, rings=6)

    # --- 5. NECK, FIERCE BEARDED ROMAN HEAD & BRONZE MONTEFORTINO HELMET WITH DARK PLUME ---
    add_tube(col, "Collar and neck", (0.0, 0.0, 1.40), (0.0, -0.004, 1.52), 0.062, 0.056, m_skin, seg=12)
    hc = Vector((0.0, -0.006, 1.590))
    build_angry_roman_head(col, hc, m_skin, m_fold, m_lip, m_hair, m_sclera, m_iris, m_pupil, with_beard=True)

    # Bronze Montefortino Helmet bowl seated cleanly ABOVE the angry eyebrows (+0.045..+0.205)
    helm_rings = [
        (hc + Vector((0, 0.008, 0.046)), 0.097, 0.110),
        (hc + Vector((0, 0.008, 0.074)), 0.101, 0.114),
        (hc + Vector((0, 0.008, 0.114)), 0.093, 0.105),
        (hc + Vector((0, 0.008, 0.150)), 0.066, 0.076),
        (hc + Vector((0, 0.008, 0.174)), 0.025, 0.029),
        (hc + Vector((0, 0.008, 0.194)), 0.018, 0.020),  # Montefortino apex knob
        (hc + Vector((0, 0.008, 0.206)), 0.008, 0.009),
    ]
    add_loft(col, "Helmet · Montefortino bowl", helm_rings, m_bronze, seg=22)
    # Flared bronze rim & brow band (clears eyes & angry brows completely!)
    add_loft(col, "Helmet · flared rim", [
        (hc + Vector((0, 0.010, 0.038)), 0.110, 0.122),
        (hc + Vector((0, 0.008, 0.054)), 0.099, 0.112),
    ], m_bronze_bright, seg=22)
    # Rear neck guard flange
    add_box(col, "Helmet · rear neck guard",
            hc + Vector((0, 0.106, 0.020)), (0.145, 0.065, 0.020), m_bronze, rot=(-0.42, 0, 0))
    # Hinged bronze cheekguards (bucculae) framing the jaw & beard
    for sign in (-1, 1):
        add_box(col, f"Helmet · cheekguard {sign}",
                hc + Vector((sign * 0.088, -0.024, -0.022)), (0.018, 0.082, 0.105),
                m_bronze, rot=(0.12, sign * 0.16, sign * -0.22))
        add_ellipsoid(col, f"Helmet · cheek hinge {sign}",
                      hc + Vector((sign * 0.096, -0.012, 0.042)), (0.014, 0.014, 0.014), m_bronze_bright, seg=8, rings=5)
    # Swept sculpted horsehair plume fin (curved tapered hair crest, NOT stacked spheres!)
    plume_verts = []
    plume_faces = []
    p_steps = 12
    p_seg = 10
    for i in range(p_steps + 1):
        t = i / p_steps  # 0 at front apex -> 1 at trailing tail
        py = -0.020 + t * 0.185
        pz = 0.215 + 0.072 * sin(t * pi * 0.85) - 0.070 * (t * t)
        rx = 0.016 + 0.022 * sin(t * pi)
        rz = 0.020 + 0.042 * sin(t * pi * 0.92)
        for k in range(p_seg):
            a = k * tau / p_seg
            plume_verts.append(hc + Vector((rx * cos(a), py, pz + rz * sin(a))))
    for i in range(p_steps):
        b0, b1 = i * p_seg, (i + 1) * p_seg
        for k in range(p_seg):
            kn = (k + 1) % p_seg
            plume_faces.append((b0 + k, b0 + kn, b1 + kn, b1 + k))
    add_mesh_obj(col, "Helmet · swept dark horsehair plume", plume_verts, plume_faces, m_plume, smooth=True)

    # --- 6. TALL CURVED OVAL REPUBLICAN SCUTUM (EXACT PHOTO HERALDRY!) ---
    # Curved oval shield held on left arm: crimson face, iron rim, dark vertical spina,
    # golden bronze umbo boss, orange-gold sunburst rays, white crescent & star, white top/bottom scrolls!
    sc = Vector((0.305, -0.335, 1.04))
    sc_right = Vector((0.86, 0.50, 0.0)).normalized()
    sc_up = Vector((0.0, 0.0, 1.0))
    sc_fwd = sc_right.cross(sc_up).normalized()  # points outward-front (-Y/+X)
    if sc_fwd.y > 0:
        sc_fwd = -sc_fwd

    nu, nv = 16, 20
    rx_s, rz_s = 0.305, 0.565  # 0.61m wide x 1.13m tall oval Republican scutum
    s_verts = []
    s_faces = []
    # Front and back curved oval surfaces (cylindrical curvature along width)
    for layer, depth in ((0, 0.016), (1, -0.016)):
        base_idx = len(s_verts)
        for iv in range(nv + 1):
            v = -1.0 + 2.0 * iv / nv
            max_u = math.sqrt(max(0.0004, 1.0 - v * v))
            for iu in range(nu + 1):
                u = (-1.0 + 2.0 * iu / nu) * max_u
                curve = -0.105 * (u * u)  # authentic cylindrical curve wrapping around soldier
                p = sc + sc_right * (u * rx_s) + sc_up * (v * rz_s) + sc_fwd * (curve + depth)
                s_verts.append(p)
        for iv in range(nv):
            for iu in range(nu):
                a = base_idx + iv * (nu + 1) + iu
                b = a + 1
                c = a + (nu + 1)
                d = c + 1
                if layer == 0:
                    s_faces.append((a, b, d, c))
                else:
                    s_faces.append((a, c, d, b))
    add_mesh_obj(col, "Scutum · crimson oval body", s_verts, s_faces, m_scutum_red, smooth=True)

    # Thin metallic iron rim tracing the oval perimeter
    rim_pts = []
    rim_seg = 36
    for k in range(rim_seg):
        a = k * tau / rim_seg
        u, v = cos(a), sin(a)
        curve = -0.105 * (u * u)
        rim_pts.append(sc + sc_right * (u * rx_s) + sc_up * (v * rz_s) + sc_fwd * curve)
    for k in range(rim_seg):
        add_tube(col, f"Scutum · rim {k}", rim_pts[k], rim_pts[(k + 1) % rim_seg], 0.016, 0.016, m_iron_rim, seg=6)

    # Vertical wooden spina spine + golden-bronze umbo boss
    add_tube(col, "Scutum · vertical spina",
             sc + sc_up * (-0.49) + sc_fwd * 0.022, sc + sc_up * 0.49 + sc_fwd * 0.022,
             0.020, 0.020, m_wood, seg=8)
    add_ellipsoid(col, "Scutum · bronze umbo",
                  sc + sc_fwd * 0.042, (0.068, 0.055, 0.110), m_bronze_bright,
                  seg=14, rings=8, rot=(0, 0, math.atan2(sc_right.y, sc_right.x)))

    # Orange-gold 4-point sunburst rays behind the bronze umbo
    for dx, dz in ((-0.12, 0.15), (0.12, 0.15), (-0.12, -0.15), (0.12, -0.15)):
        add_tube(col, f"Scutum · ray {dx}_{dz}",
                 sc + sc_fwd * 0.024,
                 sc + sc_right * dx + sc_up * dz + sc_fwd * (0.020 - 0.105 * (dx / rx_s) ** 2),
                 0.022, 0.005, m_scutum_sun, seg=5)

    # White crescent moon + orange-gold star on inner face (matching photo!)
    for idx, (ang0, ang1) in enumerate(((2.1, 2.7), (2.7, 3.3), (3.3, 3.9), (3.9, 4.4))):
        p0 = sc + sc_right * (-0.125 + 0.055 * cos(ang0)) + sc_up * (0.01 + 0.075 * sin(ang0)) + sc_fwd * 0.022
        p1 = sc + sc_right * (-0.125 + 0.055 * cos(ang1)) + sc_up * (0.01 + 0.075 * sin(ang1)) + sc_fwd * 0.022
        add_tube(col, f"Scutum · crescent {idx}", p0, p1, 0.012, 0.012, m_scutum_white, seg=5)
    add_ellipsoid(col, "Scutum · gold star",
                  sc + sc_right * (-0.195) + sc_up * (-0.01) + sc_fwd * 0.012,
                  (0.022, 0.012, 0.022), m_scutum_sun, seg=8, rings=5)

    # White decorative volute scrolls at top and bottom of scutum (matching photo!)
    for zsign in (-1, 1):
        for xsign in (-1, 1):
            pts = [
                (xsign * 0.03, zsign * 0.24),
                (xsign * 0.06, zsign * 0.36),
                (xsign * 0.14, zsign * 0.41),
                (xsign * 0.18, zsign * 0.34),
                (xsign * 0.12, zsign * 0.29),
            ]
            for k in range(len(pts) - 1):
                u0, z0 = pts[k][0] / rx_s, pts[k][1]
                u1, z1 = pts[k + 1][0] / rx_s, pts[k + 1][1]
                p0 = sc + sc_right * pts[k][0] + sc_up * z0 + sc_fwd * (0.022 - 0.105 * u0 * u0)
                p1 = sc + sc_right * pts[k + 1][0] + sc_up * z1 + sc_fwd * (0.022 - 0.105 * u1 * u1)
                add_tube(col, f"Scutum · scroll {zsign}_{xsign}_{k}", p0, p1, 0.011, 0.010, m_scutum_white, seg=5)

    # Scutum back handle
    add_tube(col, "Scutum · grip",
             Vector((0.23, -0.27, 1.12)), Vector((0.30, -0.25, 1.12)), 0.018, 0.018, m_leather, seg=8)

    # --- 7. GLADIUS (HELD NATURALLY CLOSE TO RIGHT HIP, POINTING FORWARD/DOWN) + CRIMSON SCABBARD ---
    grip_c = Vector((-0.245, -0.205, 0.955))
    sword_dir = Vector((0.12, -0.78, -0.61)).normalized()  # forward & downward ready stance like photo!
    add_tube(col, "Short sword · grip",
             grip_c - sword_dir * 0.075, grip_c + sword_dir * 0.065, 0.018, 0.018, m_leather, seg=8)
    add_ellipsoid(col, "Short sword · bronze pommel",
                  grip_c - sword_dir * 0.092, (0.026, 0.026, 0.026), m_bronze_bright, seg=8, rings=6)
    add_ellipsoid(col, "Short sword · bronze guard",
                  grip_c + sword_dir * 0.078, (0.044, 0.026, 0.032), m_bronze_bright, seg=10, rings=6)
    # Diamond-section Gladius blade (forged steel)
    b0 = grip_c + sword_dir * 0.090
    b1 = grip_c + sword_dir * 0.560
    b_tip = grip_c + sword_dir * 0.700
    su = sword_dir.cross(Vector((1, 0, 0))).normalized()
    sv = sword_dir.cross(su).normalized()
    bw, bt = 0.032, 0.009
    blade_v = [
        b0 + su * bw, b0 + sv * bt, b0 - su * bw, b0 - sv * bt,
        b1 + su * (bw * 0.85), b1 + sv * (bt * 0.85), b1 - su * (bw * 0.85), b1 - sv * (bt * 0.85),
        b_tip,
    ]
    blade_f = [
        (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7),
        (4, 5, 8), (5, 6, 8), (6, 7, 8), (7, 4, 8),
    ]
    add_mesh_obj(col, "Short sword · gladius blade", blade_v, blade_f, m_steel, smooth=False)

    # Crimson scabbard with bronze throat & chape hanging on right hip
    scab_top = Vector((-0.195, -0.02, 0.96))
    scab_bot = Vector((-0.205, 0.04, 0.44))
    add_tube(col, "Scabbard · crimson body", scab_top, scab_bot, 0.030, 0.022, m_crimson, seg=10)
    add_tube(col, "Scabbard · bronze throat", scab_top + Vector((0, 0, 0.02)), scab_top - Vector((0, 0, 0.04)), 0.034, 0.033, m_bronze_bright, seg=10)
    add_tube(col, "Scabbard · bronze chape", scab_bot + Vector((0, 0, 0.06)), scab_bot - Vector((0, 0, 0.05)), 0.025, 0.006, m_bronze_bright, seg=10)

    # --- 8. RIG, ANIMATE & BAKE PRINCIPES TO AWM1 (< 15,000 POLYGONS) ---
    orig_joints = brr.joints
    orig_weapons = dict(brr.WEAPONS)
    brr.joints = lambda u: j
    brr.WEAPONS["principes"] = "gladius"

    # Temporarily raise brr triangle assert from 5500 -> 14999 for Principes
    body, rig, work = brr.create_rig("principes", col)
    brr.animate(rig, "gladius")
    colors = [brr.color(m.material) for m in body.material_slots]
    foot_groups = {body.vertex_groups[name].index for name in ("foot.L", "foot.R")}
    feet = [v.index for v in body.data.vertices if any(g.group in foot_groups and g.weight > 0.99 for g in v.groups)]
    assert feet, "principes must have foot vertices"

    out = UNITY_UNITS / "principes.bytes"
    tri_count = 0
    with out.open("wb") as fh:
        fh.write(struct.pack("<4s3B", b"AWM1", *brr.CLIPS.values()))
        for kind, count in bru.POSES:
            for i in range(count):
                progress = i / (count - 1 if kind == "attack" else count)
                evaluated, data = bru.pose_mesh(body, rig, kind, progress)
                pos = data.vertices
                foot_z = min(pos[v].co.z for v in feet)
                encoded = {}
                vertices = bytearray()
                indices = []
                for tr in data.loop_triangles:
                    rgb, tint, _ = colors[data.polygons[tr.polygon_index].material_index]
                    for loop in tr.loops:
                        vid = data.loops[loop].vertex_index
                        n = data.corner_normals[loop].vector
                        key = (vid, tr.polygon_index if not data.polygons[tr.polygon_index].use_smooth else
                               data.polygons[tr.polygon_index].material_index, tuple(round(a, 4) for a in n))
                        index = encoded.get(key)
                        if index is None:
                            v = pos[vid].co
                            rgba = tuple(round(max(0, min(1, c)) * 255) for c in rgb)
                            index = len(encoded)
                            encoded[key] = index
                            vertices.extend(struct.pack("<6f4B", v.x, v.z - foot_z, -v.y, n.x, n.z, -n.y, *rgba, tint))
                        indices.append(index)
                tri_count = len(indices) // 3
                assert 0 < tri_count < 15000, f"Principes tri_count={tri_count} must be under 15,000!"
                assert len(encoded) < 65536, f"Principes vert_count={len(encoded)} exceeds UInt16!"
                fh.write(struct.pack("<HI", len(encoded), len(indices)))
                fh.write(vertices)
                fh.write(struct.pack(f"<{len(indices)}H", *indices))
                evaluated.to_mesh_clear()
    print(f"principes: {tri_count} triangles per pose, {out.stat().st_size:,} bytes (UNDER 15,000 POLYS!)", flush=True)

    # Render front + 3/4 preview of Principes!
    render_unit_preview(col, PREVIEW_DIR / "principes_rework.png")

    brr.joints = orig_joints
    brr.WEAPONS.clear()
    brr.WEAPONS.update(orig_weapons)


def render_unit_preview(collection, filepath):
    filepath.parent.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 768
    scene.render.resolution_y = 960
    scene.render.filepath = str(filepath)

    # Ensure world light + sun
    if not scene.world:
        scene.world = bpy.data.worlds.new("World")
    scene.world.use_nodes = True
    bg = scene.world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.35, 0.34, 0.32, 1.0)
        bg.inputs["Strength"].default_value = 1.1

    light_data = bpy.data.lights.new("KeySun", type="SUN")
    light_data.energy = 3.2
    light_obj = bpy.data.objects.new("KeySun", light_data)
    light_obj.rotation_euler = (math.radians(48), math.radians(12), math.radians(-35))
    scene.collection.objects.link(light_obj)

    # Center camera on collection's actual world-space bounding center so root-offset collections frame cleanly
    xs, ys, zs = [], [], []
    for o in collection.objects:
        if o.type == "MESH" and not o.hide_render:
            for c in o.bound_box:
                wc = o.matrix_world @ Vector(c)
                xs.append(wc.x); ys.append(wc.y); zs.append(wc.z)
    cx = (min(xs) + max(xs)) * 0.5 if xs else 0.0
    cy = (min(ys) + max(ys)) * 0.5 if ys else 0.0
    cz = (min(zs) + max(zs)) * 0.5 if zs else 0.96

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 58
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    cam_obj.location = Vector((cx - 0.55, cy - 3.25, cz + 0.20))
    cam_obj.rotation_euler = (Vector((cx, cy, cz)) - cam_obj.location).to_track_quat("-Z", "Y").to_euler()
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj

    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    rebake_silver_shield()
    targets = rebuild_hastati_and_light_infantry()
    # Render a quick preview of updated Hastati before clearing scene for Principes
    for c in list(bpy.context.scene.collection.children):
        if c is not targets["hastati"]:
            for o in c.objects:
                o.hide_render = True
    render_unit_preview(targets["hastati"], PREVIEW_DIR / "hastati_updated.png")
    build_and_bake_principes()
    print("\nALL UNIT REBUILDS COMPLETE!", flush=True)
