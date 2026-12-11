"""Detailed part builder for the remade Roman rigs.

Shares the 16-bone skeleton and the clip system of generate_units.py; only the geometry is new.
Every vertex is bound to exactly one bone, so parts stay rigid and the pose bake needs no blend
weights. `label` buckets the triangle count so each part's share of the budget can be tuned.
"""
import math

from mathutils import Matrix, Vector


class HDBuilder:
    def __init__(self):
        self.verts = []
        self.faces = []
        self.face_mats = []
        self.face_smooth = []
        self.weights = []
        self.stats = {}

    def add(self, label, points, faces, mat, bone, smooth=False, weights=None):
        base = len(self.verts)
        self.verts.extend(tuple(p) for p in points)
        self.weights.extend(weights if weights is not None else [bone] * len(points))
        for face in faces:
            self.faces.append(tuple(base + i for i in face))
            self.face_mats.append(mat)
            self.face_smooth.append(smooth)
        self.stats[label] = self.stats.get(label, 0) + sum(len(face) - 2 for face in faces)

    def loft(self, label, sections, mat, bone, seg=12, cap0=False, cap1=False, smooth=True,
             frame=None, tip0=False, tip1=False, weights=None):
        """sections: [(centre, rx, ry)]; the ring frame defaults to world X (width) and Y (depth)."""
        u, v = frame or (Vector((1, 0, 0)), Vector((0, 1, 0)))
        rings = [[Vector(centre) + u * (math.cos(2 * math.pi * s / seg) * rx)
                  + v * (math.sin(2 * math.pi * s / seg) * ry) for s in range(seg)]
                 for centre, rx, ry in sections]
        if tip0:
            rings[0] = [Vector(sections[0][0])]
        if tip1:
            rings[-1] = [Vector(sections[-1][0])]
        points = [point for ring in rings for point in ring]
        faces = []
        for r in range(len(rings) - 1):
            lower, upper = rings[r], rings[r + 1]
            a0 = sum(len(ring) for ring in rings[:r])
            b0 = a0 + len(lower)
            for s in range(seg):
                s1 = (s + 1) % seg
                if len(lower) == 1:
                    faces.append((a0, b0 + s1, b0 + s))
                elif len(upper) == 1:
                    faces.append((a0 + s, a0 + s1, b0))
                else:
                    faces.append((a0 + s, a0 + s1, b0 + s1))
                    faces.append((a0 + s, b0 + s1, b0 + s))
        if cap0 and not tip0:
            points.append(Vector(sections[0][0]))
            centre = len(points) - 1
            faces += [(centre, (s + 1) % seg, s) for s in range(seg)]
        if cap1 and not tip1:
            points.append(Vector(sections[-1][0]))
            centre = len(points) - 1
            last = (len(rings) - 1) * seg
            faces += [(centre, last + s, last + (s + 1) % seg) for s in range(seg)]
        self.add(label, points, faces, mat, bone, smooth, weights)

    def tube(self, label, p0, p1, r0, r1, mat, bone, seg=8, squash=(1.0, 1.0), smooth=True, cap=True):
        p0, p1 = Vector(p0), Vector(p1)
        axis = (p1 - p0).normalized()
        helper = Vector((0, 1, 0)) if abs(axis.y) < 0.9 else Vector((1, 0, 0))
        u = axis.cross(helper).normalized()
        v = axis.cross(u).normalized()
        self.loft(label, [(p0, r0 * squash[0], r0 * squash[1]), (p1, r1 * squash[0], r1 * squash[1])],
                  mat, bone, seg=seg, cap0=cap, cap1=cap, smooth=smooth, frame=(u, v))

    def box(self, label, centre, size, mat, bone, rot=None, smooth=False):
        centre = Vector(centre)
        half = Vector(size) * 0.5
        rot = rot or Matrix.Identity(3)
        corners = [centre + rot @ Vector((dx * half.x, dy * half.y, dz * half.z))
                   for dx in (-1, 1) for dy in (-1, 1) for dz in (-1, 1)]
        faces = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
        self.add(label, corners, faces, mat, bone, smooth)

    def sphere(self, label, centre, radius, mat, bone, seg=10, rings=6, squash=(1.0, 1.0, 1.0),
               smooth=True):
        centre = Vector(centre)
        points, faces = [], []
        for r in range(1, rings):
            theta = math.pi * r / rings
            for s in range(seg):
                phi = 2 * math.pi * s / seg
                points.append(centre + Vector((math.sin(theta) * math.cos(phi) * radius * squash[0],
                                               math.sin(theta) * math.sin(phi) * radius * squash[1],
                                               math.cos(theta) * radius * squash[2])))
        points += [centre + Vector((0, 0, radius * squash[2])), centre - Vector((0, 0, radius * squash[2]))]
        top, bottom = len(points) - 2, len(points) - 1
        for r in range(rings - 2):
            for s in range(seg):
                s1 = (s + 1) % seg
                a, b = r * seg + s, r * seg + s1
                c, d = (r + 1) * seg + s1, (r + 1) * seg + s
                faces += [(a, b, c), (a, c, d)]
        last = (rings - 2) * seg
        for s in range(seg):
            s1 = (s + 1) % seg
            faces += [(top, s, s1), (bottom, last + s1, last + s)]
        self.add(label, points, faces, mat, bone, smooth)

    def patch(self, label, grid, mat, bone, smooth=True):
        """grid[row][col] of points -> one curved surface; the soldier shader is two-sided."""
        points = [Vector(point) for row in grid for point in row]
        cols = len(grid[0])
        faces = []
        for r in range(len(grid) - 1):
            for c in range(cols - 1):
                a, b = r * cols + c, r * cols + c + 1
                d, e = (r + 1) * cols + c, (r + 1) * cols + c + 1
                faces += [(a, b, e), (a, e, d)]
        self.add(label, points, faces, mat, bone, smooth)

    def shell(self, label, centre, radii, mat, bone, phi=(0.0, 2 * math.pi), theta=(0.0, math.pi / 2),
              seg=8, rings=3, smooth=True, rot=None):
        """Ellipsoid patch: phi sweeps from +X toward +Y, theta from +Z downward."""
        centre = Vector(centre)
        rot = rot or Matrix.Identity(3)
        grid = []
        for r in range(rings + 1):
            t = theta[0] + (theta[1] - theta[0]) * r / rings
            grid.append([centre + rot @ Vector((math.sin(t) * math.cos(p) * radii[0],
                                                math.sin(t) * math.sin(p) * radii[1],
                                                math.cos(t) * radii[2]))
                         for p in (phi[0] + (phi[1] - phi[0]) * s / seg for s in range(seg + 1))])
        self.patch(label, grid, mat, bone, smooth)
