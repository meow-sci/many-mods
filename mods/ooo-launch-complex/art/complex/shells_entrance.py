"""A dome's entrance and its foot: wide shallow curved steps with metal nosings and a cart ramp at each end, stainless
hand rails, the white lintel and round posts of the low opening with glass doors standing open in every bay, a glass
canopy on branching white columns."""
import math

import layout as lay
from layout import add, sub, mul, norm, lerp, cross, dot
import domes

ST, E = lay.L['steps'], lay.ENT
RAMP = 3.6                              # cart ramp width at each end of the steps (m)


def polar(B, r, a, z):
    return (B.c[0] + r * math.cos(a), B.c[1] + r * math.sin(a), z)


def geometry(name):
    B = lay.BUBBLES[name]
    a0, a1 = [B.frame.a + x * lay.RAD for x in lay.L['domes'][name]['steps']]
    rf = B.floor_r
    rs = [rf + .6 + i * ST['tread'] for i in range(ST['count'])]
    inset = E['inset'] * lay.RAD
    return B, a0, a1, rf, rs, inset


def entrance_sections(name):
    """Exact outer edges of both ramps and the last tread, shared with the paving module."""
    from kit import sides
    B, a0, a1, rf, rs, inset = geometry(name)
    s0, s1 = a0 + inset + RAMP / rf, a1 - inset - RAMP / rf
    for b0, b1, ramp in ((a0, s0, True), (s0, s1, False), (s1, a1, True)):
        n = max(2, int((b1 - b0) * rf / 1.2)) if ramp else max(2, math.ceil((b1 - b0) / (math.tau / sides(240, rs[-1]))))
        yield ramp, rs[-1] + (.4 if ramp else 0), [b0 + (b1 - b0) * i / n for i in range(n + 1)]


def entrance_footprint(name):
    B, _, _, rf, _, _ = geometry(name)
    for _, outer, angles in entrance_sections(name):
        for a, b in zip(angles, angles[1:]):
            yield [polar(B, r, t, 0)[:2] for r, t in ((rf - .3, a), (outer, a), (outer, b), (rf - .3, b))]


def steps(M, name):
    B, a0, a1, rf, rs, inset = geometry(name)
    Name = name.capitalize()
    ra = RAMP / rf
    s0, s1 = a0 + inset + ra, a1 - inset - ra                  # the steps between the ramps
    # The interior slab reaches into the landing. Keep the overlapping concrete
    # and the metal nosing below the floor so neither surface fights the terrazzo.
    landing = lay.FLOOR - .025
    with M.piece(f'{Name}Steps', 'CastConcrete', zone=name) as s:
        s.ring(B.c, rf - .3, rs[0], -.15, landing, s0, s1, n=240)
        for k in range(1, ST['count']):
            s.ring(B.c, rf - .3, rs[k], -.15, lay.FLOOR - k * ST['rise'], s0, s1, n=240)
        for ramp, outer, angles in entrance_sections(name):
            if not ramp:
                continue
            loops = []
            for a in angles:
                loops.append([polar(B, r, a, z) for r, z in ((rf - .3, -.15), (outer, -.15), (outer, 0.0),
                                                              (rs[0], landing), (rf - .3, landing))])
            s.rings(loops)
            for a, b in zip(loops, loops[1:]):
                M.collider_hull(a + b, building=name)
        # low cheek walls where the ramps end
        for a, sg in ((a0, 1), (a1, -1)):
            b = a - sg * .35 / rf
            loops = [[polar(B, r, x, z) for r, z in ((rf - .3, -.15), (rs[-1] + .4, -.15), (rs[-1] + .4, .35), (rs[0], lay.FLOOR + .45),
                                                     (rf - .3, lay.FLOOR + .45))] for x in sorted((a, b))]
            s.rings(loops)
            M.collider_hull([q for l in loops for q in l], building=name)
    with M.piece(f'{Name}StepNosings', 'GreySteel', zone=name) as s:
        for k in range(ST['count']):
            z = landing if k == 0 else lay.FLOOR - k * ST['rise']
            s.ring(B.c, rs[k] - .08, rs[k] + .006, z - .03, z + .006, s0, s1, n=240)
    # hand rails: along each ramp's edge and every ~12 m across the steps
    width = (s1 - s0) * rf
    angles = [s0 + .25 / rf, s1 - .25 / rf]
    if width > 22:                       # two more, either side of a wide clear middle
        angles += [B.frame.a + sg * 5.0 / rf for sg in (-1, 1)]
    with M.piece(f'{Name}HandRails', 'GreySteel', zone=name) as s:
        for a in angles:
            pts = [polar(B, rs[0] - .5, a, lay.FLOOR)] + [polar(B, rs[k_ - 1] + ST['tread'] / 2, a, lay.FLOOR - k_ * ST['rise'])
                                                          for k_ in range(1, ST['count'])] + [polar(B, rs[-1] + .3, a, 0.0)]
            # One upright at each tread supports both rails. The middle run has a constant slope.
            for x, y, z in pts:
                s.box((x - .0225, y - .0225, z), (x + .0225, y + .0225, z + .62))
            for height, w in ((.62, .045), (.32, .03)):
                path = [(x, y, z + height) for x, y, z in (pts[0], pts[1], pts[-2], pts[-1])]
                for p, q in zip(path, path[1:]):
                    s.beam(p, q, w, 1.6 * w, up=(0, 0, 1))
    # The stairs keep their walkable collision slope. Its outermost edge now
    # shares the visible tread's sampled boundary with the adjoining paving.
    for ramp, _, angles in entrance_sections(name):
        if ramp:
            continue
        for c0, c1 in zip(angles, angles[1:]):
            pts = []
            for a in (c0, c1):
                for rr, z in ((rf - .3, landing), (rs[0], landing), (rs[-1], lay.FLOOR - ST['count'] * ST['rise'])):
                    pts += [polar(B, rr, a, z), polar(B, rr, a, -.45)]
            M.collider_hull(pts, building=name)


def post_angles(name):
    B, a0, a1, rf, rs, inset = geometry(name)
    b0, b1 = a0 + inset, a1 - inset
    zt = lay.FLOOR + E['height']
    r = B.r_at(zt + .25)
    mid = (b0 + b1) / 2
    span = (b1 - b0) * r
    offs = sorted({round(x, 4) for x in domes.frange(E['posts'] / 2, span / 2, E['posts'])} | {round(span / 2, 4)})
    if offs[-1] - offs[-2] < 2.0:
        offs.pop(-2)
    return sorted(mid + sg * o / r for o in offs for sg in (-1, 1)), r, zt


def opening(M, name):
    """Lintel, round posts, glass doors standing open in each bay, a glass transom over them, the canopy outside."""
    B, a0, a1, rf, rs, inset = geometry(name)
    Name = name.capitalize()
    posts, r, zt = post_angles(name)
    dep = domes.inner_depth(name)
    rp = B.r_at(lay.FLOOR + 1.5)
    with M.piece(f'{Name}Entrance', 'WhiteSteel', zone=name) as s:
        b0, b1 = posts[0] - inset, posts[-1] + inset
        n = max(8, int((b1 - b0) * r / 1.5))
        loops = []
        for i in range(n + 1):
            a = b0 + (b1 - b0) * i / n
            loops.append([polar(B, q, a, z) for q, z in ((r - dep - .25, zt + .05), (r + .75, zt + .05), (r + .75, zt + .5),
                                                          (r + .6, zt + .7), (r - dep - .25, zt + .7))])
        s.rings(loops)
        for a in posts:
            c = polar(B, rp, a, lay.FLOOR)
            s.cylinder(c, (c[0], c[1], zt + .1), .24, 12)
            s.cylinder((c[0], c[1], lay.FLOOR), (c[0], c[1], lay.FLOOR + .12), .36, 12)
            M.collider_box((c[0], c[1], (lay.FLOOR + zt) / 2), (.48, .48, zt - lay.FLOOR), building=name)
    dz = lay.FLOOR + 2.7                                        # door head
    for a, b in zip(posts, posts[1:]):
        bay = (b - a) * rp
        lw = min(1.7, bay / 2 - .35)
        for hinge, sg in ((a, 1), (b, -1)):
            h = polar(B, rp - .3, hinge + sg * .3 / rp, lay.FLOOR)
            inward = norm((B.c[0] - h[0], B.c[1] - h[1], 0))
            q = add(h, mul(inward, lw))
            mid = lerp(h, q, .5)
            ev = mul(inward, lw / 2)
            en = norm((-inward[1], inward[0], 0))
            zc, hz = (lay.FLOOR + .03 + dz) / 2, (dz - lay.FLOOR - .03) / 2
            with M.piece(f'{Name}DoorFrames', 'GreySteel', zone=name, interior=True) as s:
                for off, ex, ez in ((-1, .05, hz), (1, .05, hz)):
                    s.obox(add(add(mid, mul(ev, off * (1 - .05 / (lw / 2)))), (0, 0, zc - mid[2])),
                           mul(norm(ev), ex), mul(en, .04), (0, 0, ez))
                for zz, ez in ((dz - .05, .05), (lay.FLOOR + .1, .08)):
                    s.obox(add(mid, (0, 0, zz - mid[2])), ev, mul(en, .04), (0, 0, ez))
                s.obox(add(add(mid, mul(ev, -.6)), (0, 0, lay.FLOOR + 1.05 - mid[2])), mul(norm(ev), .03), mul(en, .09), (0, 0, .3))
            with M.piece(f'{Name}DoorGlass', 'Glass', zone=name, interior=True, smooth=None) as s:
                s.obox(add(mid, (0, 0, zc - mid[2])), mul(ev, .94), mul(en, .012), (0, 0, hz - .1))
            M.collider_box(add(mid, (0, 0, zc - mid[2])), (lw, .1, dz - lay.FLOOR), yaw=math.degrees(math.atan2(inward[1], inward[0])),
                           building=name)
        # transom: glass between door head and lintel, on a slim bar
        n_ = max(2, int(bay / 1.5))
        pa, pb = a + .26 / rp, b - .26 / rp
        with M.piece(f'{Name}Transoms', 'Glass', zone=name, smooth=None) as s:
            loops = [[polar(B, rr, pa + (pb - pa) * i / n_, z) for rr, z in ((rp - .02, dz + .08), (rp + .02, dz + .08), (rp + .02, zt + .06),
                                                                              (rp - .02, zt + .06))] for i in range(n_ + 1)]
            s.rings(loops)
        with M.piece(f'{Name}DoorFrames', 'GreySteel', zone=name, interior=True) as s:
            s.ring(B.c, rp - .07, rp + .07, dz - .02, dz + .1, pa, pb, n=240)
    canopy(M, name, posts, rp, zt)


def canopy(M, name, posts, rp, zt):
    """Glass roof over the landing on white branching columns at its outer edge, one before every post."""
    B, a0, a1, rf, rs, inset = geometry(name)
    Name = name.capitalize()
    zc = zt + 1.0
    r_in, r_out = B.r_at(zc) + domes.G['offset'] + .35, rf + 5.4
    b0, b1 = posts[0] - 1.0 / rf, posts[-1] + 1.0 / rf
    with M.piece(f'{Name}CanopyGlass', 'Glass', zone=name, smooth=None) as s:
        s.ring(B.c, r_in, r_out - .1, zc + .18, zc + .21, b0, b1, n=240)
    with M.piece(f'{Name}Canopy', 'WhiteSteel', zone=name) as s:
        s.ring(B.c, r_out - .3, r_out + .05, zc - .25, zc + .22, b0, b1, n=240)       # edge beam
        s.ring(B.c, r_in - .1, r_in + .2, zc - .1, zc + .18, b0, b1, n=240)            # wall plate on the lintel
        n = max(2, int((b1 - b0) * r_out / 2.5))
        for i in range(n + 1):                                                         # glazing bars
            a = b0 + (b1 - b0) * i / n
            s.obox(lerp(polar(B, r_in, a, zc + .08), polar(B, r_out - .2, a, zc + .08), .5),
                   mul(norm(sub(polar(B, r_out, a, 0), polar(B, r_in, a, 0))), (r_out - r_in) / 2 - .15),
                   (-math.sin(a) * .06, math.cos(a) * .06, 0), (0, 0, .1))
        for a in posts[::2] + ([posts[-1]] if len(posts) % 2 == 0 else []):
            rc = r_out - .8
            k = max(0, min(ST['count'] - 1, sum(1 for x in rs if x < rc)))
            zf = lay.FLOOR - k * ST['rise']
            foot = polar(B, rc, a, zf)
            fork = polar(B, rc, a, zc - 1.6)
            s.cylinder(foot, (foot[0], foot[1], zf + .1), .3, 10)
            s.cylinder((foot[0], foot[1], zf + .1), fork, .17, 10, r1=.2)
            tv = (-math.sin(a), math.cos(a), 0)
            rv = (math.cos(a), math.sin(a), 0)
            for d in (mul(tv, 1.6), mul(tv, -1.6), mul(rv, -1.4), mul(rv, .6)):    # branches up to the roof
                tip = add(fork, add(d, (0, 0, 1.45)))
                s.cylinder(fork, tip, .15, 8, r1=.08)
            M.collider_cylinder(foot, (foot[0], foot[1], zc - 1.6), .25, building=name)


def lettering(M):
    """Raised OWW / SPACEPORT on the existing curved Admin shoulder."""
    import bmesh
    from mathutils import Vector
    from mathutils.bvhtree import BVHTree
    from mathutils.geometry import tessellate_polygon

    B = lay.BUBBLES['admin']
    height = 37.3
    radius = B.r_at(height)
    width = 17.0
    azimuth = math.atan2(-7.1, 46.5) - width / (2 * radius)
    lift = domes.G['offset'] + .37

    # Both rows share an exact projected horizontal ink width, while every
    # vertex stands at its specified normal depth on the spherical surface.
    c = B.point(azimuth, height)
    n = B.normal(c)
    right = (-math.sin(azimuth), math.cos(azimuth), 0)
    up = cross(n, right)

    def rail_point(u, h, depth):
        centre = domes.project(B, add(c, mul(up, h)))
        z = centre[2]
        r = B.r_at(z)
        outer_r = r * (1 + (lift + depth) / B.R)
        az = azimuth + math.asin(u / outer_r)
        p = B.point(az, z)
        return add(p, mul(B.normal(p), lift + depth))

    # The O and final W use the approved one-way-works master proportions.
    # The first W is intentionally plain for this architectural lettering.
    # The second W includes the union of its original stroke and arrow paths.
    master_width = 373.2 + .9 * 235
    scale = width / master_width
    cap = 100 * scale
    arrow = 25 * scale
    subtitle_height = 1.60
    row_gap = .45
    title_base = (subtitle_height + row_gap - cap - arrow) / 2
    subtitle_base = title_base - row_gap - subtitle_height

    def title_point(x, y):
        return (-width / 2 + scale * x, title_base + scale * (100 - y))

    def ellipse(cx, cy, rx, ry, clockwise=False):
        angles = [math.tau * i / 32 for i in range(32)]
        if clockwise:
            angles.reverse()
        return [title_point(cx + rx * math.cos(a), cy + ry * math.sin(a)) for a in angles]

    plain_w = [(0, 0), (22, 0), (54, 77), (104, 0), (124, 0), (174, 77),
               (206, 0), (228, 0), (186, 100), (163, 100), (114, 23),
               (65, 100), (42, 100)]
    # The sloped stroke meets the arrow's left stem at this intersection;
    # merging their outlines avoids an overlapping face at the lower join.
    a, b = Vector((124, 0)), Vector((174, 77))
    d, e = Vector((163, 100)), Vector((202, -2))
    p, q = b - a, e - d
    junction = tuple(a + p * ((d - a).cross(q) / p.cross(q)))
    arrow_w = [(0, 0), (22, 0), (54, 77), (104, 0), (124, 0), junction,
               (202, -2), (190, -7), (222, -25), (235, 14), (223, 10),
               (184, 100), (163, 100), (114, 23), (65, 100), (42, 100)]
    glyphs = [
        [ellipse(54, 50, 54, 50), ellipse(54, 50, 35, 31, clockwise=True)],
        [[title_point(138 + .9 * x, y) for x, y in plain_w]],
        [[title_point(373.2 + .9 * x, y) for x, y in arrow_w]],
    ]

    def area(path):
        return .5 * sum(x * v - y * u for (x, y), (u, v) in zip(path, path[1:] + path[:1]))

    def oriented(paths):
        # Outer contour CCW and counter CW, viewed from outside the dome.
        return [path if (area(path) > 0) == (i == 0) else list(reversed(path))
                for i, path in enumerate(paths)]

    def inset(path, width):
        points = [Vector(p) for p in path]
        out = []
        for i, p in enumerate(points):
            a = (p - points[i-1]).normalized()
            b = (points[(i+1) % len(points)] - p).normalized()
            m = (a + b) * (width / (1 + a.dot(b)))
            out.append(tuple(p + Vector((-m.y, m.x))))
        return out

    def cap_faces(s, paths, rows, reverse=False):
        flat = [v for row in rows for v in row]
        for indices in tessellate_polygon([[Vector(p) for p in path] for path in paths]):
            verts = [flat[i] for i in indices]
            if reverse:
                verts.reverse()
            s.face(verts)

    def title_glyph(s, paths):
        paths = oriented(paths)
        inner = [inset(path, .075) for path in paths]
        back, front = [], []
        for path, inset_path in zip(paths, inner):
            rows = [[s.vert(rail_point(u, h, depth)) for u, h in points]
                    for points, depth in ((path, 0), (path, .20), (inset_path, .23))]
            for j in range(len(path)):
                k = (j + 1) % len(path)
                s.face([rows[0][j], rows[0][k], rows[1][k], rows[1][j]])
            with s.cell('LampGlow'):
                for j in range(len(path)):
                    k = (j + 1) % len(path)
                    s.face([rows[1][j], rows[1][k], rows[2][k], rows[2][j]])
            back.append(rows[0])
            front.append(rows[2])
        cap_faces(s, paths, back, reverse=True)
        with s.cell('PaintedBlueMetal', mode='box'):
            cap_faces(s, inner, front)

    def subtitle(s):
        # Stock raised sans-serif capitals, measured by their ink outlines
        # and spaced across the same 17 m span as the top-row arrow tip.
        # Their horizontal tracking grows, not their letter proportions.
        records = []
        for ch in 'SPACEPORT':
            before = set(s.bm.faces)
            old_verts = set(s.bm.verts)
            # geo.Shape.text accepts part axes (up, east, north).
            s.text(ch, (0, 0, 0), (0, 1, 0), (1, 0, 0), subtitle_height, .16)
            s.bm.normal_update()
            front = [f for f in s.bm.faces if f not in before and f.normal.y < -.999]
            rim = bmesh.ops.inset_region(s.bm, faces=front, thickness=.037, depth=.025,
                                         use_even_offset=True)
            s.cell_faces(rim['faces'], 'LampGlow', axis=(0, -1, 0))
            s.cell_faces(front, 'PaintedBlueMetal', mode='fit', axis=(0, -1, 0))
            verts = set(s.bm.verts) - old_verts
            lo = min(v.co.x for v in verts)
            hi = max(v.co.x for v in verts)
            records.append((verts, lo, hi))
        low = min(v.co.z for verts, _, _ in records for v in verts)
        high = max(v.co.z for verts, _, _ in records for v in verts)
        scale = subtitle_height / (high - low)
        tracking = (width - scale * sum(hi - lo for _, lo, hi in records)) / (len(records) - 1)
        left = -width / 2
        for verts, lo, hi in records:
            for v in verts:
                x, y, z = v.co
                v.co = rail_point(left + (x - lo) * scale, subtitle_base + (z - low) * scale, -y)
            left += (hi - lo) * scale + tracking
        assert abs(left - tracking - width / 2) < 1e-6

    ribs = [BVHTree.FromBMesh(p['mesh'].bm) for name, p in M.pieces.items()
            if name.startswith('AdminFrameS')]

    def attachment(h, lo, hi):
        candidates = []
        for i in range(13):
            u = lo + (hi - lo) * i / 12
            p = rail_point(u, h, -.16)
            for tree in ribs:
                q, _, _, distance = tree.find_nearest(Vector(p), 20)
                if q is not None:
                    candidates.append((distance, p, tuple(q)))
        return min(candidates, key=lambda item: item[0])

    with M.piece('AdminLettering', 'Props', zone='admin', cell='PaintedBlueMetal') as s:
        # The original high and low rails remain on the glazing. A middle
        # rail supports the foot of the wide OWW capitals above SPACEPORT.
        for h in (-2.22, -.28, 2.10):
            with s.cell('BrushedSteel'):
                s.rings([[rail_point(-8.25 + 16.5 * i / 12, h + dh, depth)
                          for dh, depth in ((-.08, -.18), (.08, -.18), (.08, .02), (-.08, .02))]
                         for i in range(13)])
            for lo, hi in ((-7.8, -2.5), (2.5, 7.8)):
                distance, p, anchor = attachment(h, lo, hi)
                with s.cell('BrushedSteel'):
                    s.beam(anchor, p, .16, .16, up=(0, 0, 1))
                print(f'DOME Admin lettering stay: {distance:.2f} m', flush=True)
                anchor_n = B.normal(anchor)
                anchor_right = norm(cross((0, 0, 1), anchor_n))
                anchor_up = cross(anchor_n, anchor_right)
                with s.cell('Brass'):
                    s.obox(add(anchor, mul(anchor_n, .04)), mul(anchor_n, .10),
                           mul(anchor_right, .20), mul(anchor_up, .20))

        assert abs(max(u for paths in glyphs for path in paths for u, _ in path) - width / 2) < 1e-6
        assert abs(min(u for paths in glyphs for path in paths for u, _ in path) + width / 2) < 1e-6
        for paths in glyphs:
            title_glyph(s, paths)
        subtitle(s)
        print(f'DOME Admin OWW / SPACEPORT width {width:.2f} m each, cap {cap:.2f} m, '
              f'arrow {arrow:.2f} m, subtitle {subtitle_height:.2f} m', flush=True)


def build(M, name):
    if name != 'vab':
        steps(M, name)
        opening(M, name)
    if name == 'admin':
        lettering(M)
