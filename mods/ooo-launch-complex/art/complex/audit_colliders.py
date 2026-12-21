"""Audit exported convex collision geometry for intersecting volumes and duplicate exposed surfaces.

Run after export with Blender's Python (numpy). The detailed report in out/collider-overlaps.json records
all intersecting pairs, separated from near-coplanar upward faces with measurable overlapping area.
Structural joints can intersect intentionally; near-coplanar floor and road pairs are priority review items.
"""
import json
from collections import Counter

import numpy as np

import layout as lay
from pavement import area, bounds, convex, planes, touches

EPS = .002
FACE_GAP = .012
MIN_AREA = .005


def unique_axes(axes):
    axes = np.asarray(axes).reshape(-1, 3)
    lengths = np.linalg.norm(axes, axis=1)
    axes = axes[lengths > 1e-7] / lengths[lengths > 1e-7, None]
    if not len(axes):
        return axes
    # SAT axes have no direction. Quantise only to remove redundant parallel axes.
    pivot = np.argmax(np.abs(axes), axis=1)
    axes *= np.sign(axes[np.arange(len(axes)), pivot])[:, None]
    _, selected = np.unique(np.round(axes, 5), axis=0, return_index=True)
    return axes[selected]


class Collider:
    def __init__(self, module, index, data):
        self.id = f'{module}/{index}'
        self.module = module
        self.building = data['building']
        self.moves = data['moves']
        self.kind = data['type']
        self.corners = np.array(data['corners'], dtype=np.float64)
        self.lo = self.corners.min(0)
        self.hi = self.corners.max(0)
        self.center = (self.lo + self.hi) / 2
        normals = np.asarray(data['planes'])[:, :3]
        normals /= np.linalg.norm(normals, axis=1)[:, None]
        _, keep = np.unique(np.round(normals, 5), axis=0, return_index=True)
        normals = normals[keep]
        local = (self.corners - self.center) @ normals.T
        # Exported planes and corners are rounded. Derive support distances from the vertices.
        tolerance = .0004 + .00015 * np.linalg.norm(self.hi - self.lo)
        membership = local >= local.max(0) - tolerance
        self.face_normals = normals
        self.face_offsets = local.max(0)
        self.normals = unique_axes(normals)
        # Edges share two nonparallel supporting planes. Cross all true adjacent plane pairs.
        shared = membership.T.astype(int) @ membership.astype(int)
        edge_pairs = np.argwhere(np.triu(shared >= 2, 1))
        self.edges = unique_axes(np.cross(normals[edge_pairs[:, 0]], normals[edge_pairs[:, 1]]))
        self.faces = []
        for i, normal in enumerate(normals):
            if normal[2] < .25:
                continue
            polygon = convex([tuple(p) for p in self.corners[membership[:, i], :2]])
            if area(polygon) > MIN_AREA:
                self.faces.append((normal, (self.corners @ normal).max(), polygon, bounds(polygon)))

    def label(self):
        return f'{self.module}/{self.building}'


def overlap_depth(a, b, axes):
    # Centre the projections to retain precision for distant site coordinates.
    pa = (a.corners - a.center) @ axes.T
    pb = (b.corners - a.center) @ axes.T
    return min((pa.max(0) - pb.min(0)).min(), (pb.max(0) - pa.min(0)).min())


def penetration(a, b):
    face_axes = np.concatenate((a.normals, b.normals))
    depth = overlap_depth(a, b, face_axes)
    if depth <= EPS:
        return 0.0
    edge_axes = unique_axes(np.cross(a.edges[:, None, :], b.edges[None, :, :]))
    if len(edge_axes):
        depth = min(depth, overlap_depth(a, b, edge_axes))
    return float(depth) if depth > EPS else 0.0


def surface_overlap(a, b):
    total = 0.0
    for an, ad, ap, ab in a.faces:
        for bn, bd, bp, bb in b.faces:
            if np.dot(an, bn) < .9998 or not touches(ab, bb):
                continue
            # Clip the projected face polygons and compare surface heights over their intersection.
            intersection = ap
            for n, d in planes(bp):
                intersection = lay.clip_halfplane(intersection, n, d)
                if not intersection:
                    break
            ar = area(intersection)
            if ar < MIN_AREA:
                continue
            xy = np.asarray(intersection)
            az = (ad - xy @ an[:2]) / an[2]
            bz = (bd - xy @ bn[:2]) / bn[2]
            if np.max(np.abs(az - bz)) <= FACE_GAP:
                total += ar
    return total


def contained(inner, outer):
    if inner.building != outer.building or inner.moves != outer.moves or inner.module != outer.module:
        return False
    if np.any(inner.lo < outer.lo - .0005) or np.any(inner.hi > outer.hi + .0005):
        return False
    # A wholly enclosed collider adds no exposed collision surface. Only flag within an activation group.
    return bool(np.all((inner.corners - outer.center) @ outer.face_normals.T <= outer.face_offsets + .0005))


def record(a, b, depth, surface):
    lo, hi = np.maximum(a.lo, b.lo), np.minimum(a.hi, b.hi)
    return dict(a=a.id, b=b.id, groups=[a.label(), b.label()], kinds=[a.kind, b.kind],
                moves=[a.moves, b.moves], center=np.round((lo + hi) / 2, 3).tolist(),
                bounds=np.round(hi - lo, 3).tolist(), depth=round(depth, 5), surface=round(surface, 5))


def main():
    colliders = [Collider(p.stem.split('.')[0], i, c) for p in sorted(lay.OUT.glob('*.check.json'))
                 for i, c in enumerate(json.loads(p.read_text(encoding='utf-8'))['colliders'])]
    if not colliders:
        raise SystemExit('Export the complex modules first.')
    # Broad phase over site-space bounding boxes. Include close surfaces as well as positive volumes.
    lo = np.array([c.lo for c in colliders])
    hi = np.array([c.hi for c in colliders])
    order = np.argsort(lo[:, 0])
    sorted_x = lo[order, 0]
    surfaces, volumes, redundant, tested = [], [], [], 0
    for offset, i in enumerate(order):
        a = colliders[i]
        end = np.searchsorted(sorted_x, hi[i, 0] + FACE_GAP, side='right')
        candidates = order[offset + 1:end]
        candidate_mask = np.all(hi[candidates] >= lo[i] - FACE_GAP, axis=1) & np.all(lo[candidates] <= hi[i] + FACE_GAP, axis=1)
        for j in candidates[candidate_mask]:
            b = colliders[j]
            tested += 1
            surface = surface_overlap(a, b)
            depth = penetration(a, b) if np.min(np.minimum(a.hi, b.hi) - np.maximum(a.lo, b.lo)) > EPS else 0.0
            if surface > MIN_AREA or depth > EPS:
                entry = record(a, b, depth, surface)
                if surface > MIN_AREA:
                    surfaces.append(entry)
                if depth > EPS:
                    volumes.append(entry)
                    if contained(a, b):
                        redundant.append(dict(inner=a.id, outer=b.id, center=entry['center']))
                    elif contained(b, a):
                        redundant.append(dict(inner=b.id, outer=a.id, center=entry['center']))
    surfaces.sort(key=lambda e: -e['surface'])
    volumes.sort(key=lambda e: -e['depth'])
    report = dict(colliders=len(colliders), candidates=tested, volumePairs=len(volumes), surfacePairs=len(surfaces),
                  surfaces=surfaces, volumes=volumes, contained=redundant)
    out = lay.OUT / 'collider-overlaps.json'
    out.write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
    print(f'{len(colliders)} colliders, {tested} broad-phase pairs, {len(volumes)} volume intersections, {len(surfaces)} upward surface overlaps')
    by_group = Counter(' / '.join(sorted(e['groups'])) for e in surfaces)
    for group, count in by_group.most_common(20):
        print(f'  {count:4} upward surface overlaps: {group}')
    for e in surfaces[:25]:
        print(f"  {e['surface']:8.3f} m² {e['a']} {e['b']} {e['center']}")
    print(f"  {len(redundant)} same-group contained pairs (candidates for redundant collision removal)")
    print(out)


if __name__ == '__main__':
    main()
