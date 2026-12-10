"""Geometry shared by gen_colliders.py and check_assets.py (standard library only).

Frame: the Mk1 command pod's assembly frame (KSA part "Asmb" frame), which is also the frame of its attached
interior. +X is the nose (docking tunnel), -X the heat shield, -Z the window side (the cabin "ceiling"), +Z the floor
side. Measured from the stock meshes (see ../docs/colliders.md):

* the stock exterior collider is a convex hull of a truncated cone, X -0.996..+1.036, radius 1.257 at the heat
  shield end and 0.500 at the nose (CoreCommandA_CollisionAtlas.glb, placed at LocationAsmb X=0.0201);
* the cabin air is X -0.93..+0.24 (aft wall to instrument panel), above the floor grates at Z +0.42, inside the
  hull; the docking tunnel continues to the nose at radius ~0.45.
"""

import math

# Outer cone of the stock hull collider.
CONE_X0, CONE_R0 = -0.996, 1.257
CONE_X1, CONE_R1 = 1.036, 0.500


def r_out(x):
    """Outer hull radius at x (the stock convex hull's cone)."""
    t = (x - CONE_X0) / (CONE_X1 - CONE_X0)
    return CONE_R0 + (CONE_R1 - CONE_R0) * t


# --- rotations, matching KSA.QuaternionEx.CreateFromXyzRadians / ToXyzRadians (q = qz * qy * qx) ---

def quat_from_xyz(a):
    cx, cy, cz = (math.cos(v / 2) for v in a)
    sx, sy, sz = (math.sin(v / 2) for v in a)
    return (cx * cy * cz + sx * sy * sz,
            sx * cy * cz - cx * sy * sz,
            cx * sy * cz + sx * cy * sz,
            cx * cy * sz - sx * sy * cz)


def quat_to_xyz(q):
    w, x, y, z = q
    s = max(-1.0, min(1.0, 2 * w * y - 2 * x * z))
    pitch = math.asin(s)
    if abs(s) > 0.9999999999:
        a = 2 * y * z - 2 * w * x
        b = -z * z + y * y - x * x + w * w
        return (0.0, pitch, math.atan2(a, b) if s > 0 else math.atan2(-a, b))
    roll = math.atan2(2 * y * z + 2 * w * x, z * z - y * y - x * x + w * w)
    yaw = math.atan2(2 * w * z + 2 * x * y, -z * z - y * y + x * x + w * w)
    return (roll, pitch, yaw)


def quat_from_axes(ex, ey, ez):
    """Rotation whose columns are the given orthonormal local axes expressed in the parent frame."""
    m00, m10, m20 = ex
    m01, m11, m21 = ey
    m02, m12, m22 = ez
    tr = m00 + m11 + m22
    if tr > 0:
        s = math.sqrt(tr + 1.0) * 2
        return (0.25 * s, (m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s)
    if m00 > m11 and m00 > m22:
        s = math.sqrt(1.0 + m00 - m11 - m22) * 2
        return ((m21 - m12) / s, 0.25 * s, (m01 + m10) / s, (m02 + m20) / s)
    if m11 > m22:
        s = math.sqrt(1.0 + m11 - m00 - m22) * 2
        return ((m02 - m20) / s, (m01 + m10) / s, 0.25 * s, (m12 + m21) / s)
    s = math.sqrt(1.0 + m22 - m00 - m11) * 2
    return ((m10 - m01) / s, (m02 + m20) / s, (m12 + m21) / s, 0.25 * s)


def rotate(q, v):
    w, x, y, z = q
    vx, vy, vz = v
    tx, ty, tz = 2 * (y * vz - z * vy), 2 * (z * vx - x * vz), 2 * (x * vy - y * vx)
    return (vx + w * tx + (y * tz - z * ty), vy + w * ty + (z * tx - x * tz), vz + w * tz + (x * ty - y * tx))


# --- shapes ---

class Box:
    """A KSA <Box> collider: centre (LocationAsmb), XYZ Euler rotation (Collider2Asmb), full lengths."""

    def __init__(self, key, centre, lengths, euler=(0.0, 0.0, 0.0), note=""):
        self.key, self.centre, self.lengths, self.euler, self.note = key, tuple(centre), tuple(lengths), tuple(euler), note

    def corners(self):
        q = quat_from_xyz(self.euler)
        hx, hy, hz = (v / 2 for v in self.lengths)
        for sx in (-1, 1):
            for sy in (-1, 1):
                for sz in (-1, 1):
                    d = rotate(q, (sx * hx, sy * hy, sz * hz))
                    yield tuple(c + o for c, o in zip(self.centre, d))

    def distance_outside(self, p):
        """0 when p is inside the box, else the distance from the box."""
        q = quat_from_xyz(self.euler)
        inv = (q[0], -q[1], -q[2], -q[3])
        local = rotate(inv, tuple(a - b for a, b in zip(p, self.centre)))
        d = [max(0.0, abs(c) - l / 2) for c, l in zip(local, self.lengths)]
        return math.sqrt(sum(v * v for v in d))


class Cylinder:
    """A KSA <Cylinder> along the part's X axis (Bepu's cylinder axis is local Y; Collider2Asmb Z = -90 deg)."""

    EULER = (0.0, 0.0, -math.pi / 2)

    def __init__(self, key, x0, x1, radius, note=""):
        self.key, self.x0, self.x1, self.radius, self.note = key, x0, x1, radius, note

    @property
    def centre(self):
        return ((self.x0 + self.x1) / 2, 0.0, 0.0)

    @property
    def length(self):
        return self.x1 - self.x0

    def corners(self):
        for x in (self.x0, self.x1):
            for k in range(16):
                a = 2 * math.pi * k / 16
                yield (x, self.radius * math.cos(a), self.radius * math.sin(a))

    def distance_outside(self, p):
        dx = max(0.0, self.x0 - p[0], p[0] - self.x1)
        dr = max(0.0, math.hypot(p[1], p[2]) - self.radius)
        return math.hypot(dx, dr)


class Capsule:
    """A KSA <Capsule>: centre, XYZ Euler rotation, LengthY (the segment between the two cap centres, along the
    shape's local Y, as Bepu's Capsule.Length) and Radius."""

    def __init__(self, key, centre, euler, length, radius, note=""):
        self.key, self.centre, self.euler, self.length, self.radius, self.note = (
            key, tuple(centre), tuple(euler), length, radius, note)

    def _ends(self):
        axis = rotate(quat_from_xyz(self.euler), (0.0, self.length / 2, 0.0))
        return (tuple(c - a for c, a in zip(self.centre, axis)), tuple(c + a for c, a in zip(self.centre, axis)))

    def corners(self):
        """Points on the surface far enough out to bound it: each cap centre pushed out along six directions."""
        for end in self._ends():
            for axis in range(3):
                for sign in (-1, 1):
                    yield tuple(c + (sign * self.radius if i == axis else 0.0) for i, c in enumerate(end))

    def distance_outside(self, p):
        a, b = self._ends()
        ab = tuple(y - x for x, y in zip(a, b))
        ap = tuple(y - x for x, y in zip(a, p))
        t = max(0.0, min(1.0, sum(u * v for u, v in zip(ab, ap)) / max(sum(u * u for u in ab), 1e-12)))
        nearest = tuple(x + t * d for x, d in zip(a, ab))
        return max(0.0, math.dist(p, nearest) - self.radius)


def _sphere_directions(count):
    """Roughly even unit directions (a Fibonacci sphere)."""
    golden = math.pi * (3 - math.sqrt(5))
    out = []
    for i in range(count):
        z = 1 - 2 * (i + 0.5) / count
        r = math.sqrt(1 - z * z)
        out.append((r * math.cos(golden * i), r * math.sin(golden * i), z))
    return out


_DIRECTIONS = _sphere_directions(400)


class Hull:
    """A KSA <ConvexHull> collider: the convex hull of a collision mesh's points, here already in the pod's frame
    (the collider sits at the part origin, unrotated). `triangles` close the point set for the GLB."""

    def __init__(self, key, points, triangles, note=""):
        self.key, self.points, self.triangles, self.note = key, [tuple(p) for p in points], list(triangles), note
        n = len(self.points)
        self.centre = tuple(sum(p[i] for p in self.points) / n for i in range(3))
        self.radius = max(math.dist(p, self.centre) for p in self.points)

    @property
    def mesh(self):
        return "_ColMesh_FloatyMcFloatface_Cabin_" + self.key

    def corners(self):
        return iter(self.points)

    def distance_outside(self, p):
        """A lower bound on the distance from p to the hull (0 inside): the best separating plane over 400
        directions plus the ones towards the centre and the nearest point. Exact to well under 1 % of it."""
        far = math.dist(p, self.centre) - self.radius
        if far > 0.5:
            return far
        nearest = min(self.points, key=lambda q: math.dist(p, q))
        extra = []
        for q in (self.centre, nearest):
            d = tuple(a - b for a, b in zip(p, q))
            n = math.sqrt(sum(v * v for v in d))
            if n > 1e-9:
                extra.append(tuple(v / n for v in d))
        best = 0.0
        for d in extra + _DIRECTIONS:
            h = max(d[0] * q[0] + d[1] * q[1] + d[2] * q[2] for q in self.points)
            best = max(best, d[0] * p[0] + d[1] * p[1] + d[2] * p[2] - h)
        return best


def outside_hull(points, tolerance):
    """The worst amount (metres) by which any point lies outside the stock hull's cone and end planes."""
    worst = 0.0
    for p in points:
        x = p[0]
        over_x = max(CONE_X0 - x, x - CONE_X1, 0.0)
        xr = min(max(x, CONE_X0), CONE_X1)
        over_r = max(0.0, math.hypot(p[1], p[2]) - r_out(xr))
        worst = max(worst, over_x, over_r)
    return worst if worst > tolerance else 0.0


def fmt(v):
    s = f"{v:.4f}".rstrip("0").rstrip(".")
    return "0" if s in ("-0", "") else s
