"""The single 300 mm grease-pencil tribute on switcher 02's outer hood door.

After the common locomotive UV layout, split a small flush island out of that door only. The
surrounding paint keeps its original UVs. Copy the matching paint into spare railway atlas space
and project the approved OutOfOptions pencil strokes into the copy, at the same physical aspect ratio.

To update already-baked masters (without rebaking the rest of the train):
    blender --background out/railway.blend --python railway_daishi.py
"""
import math
import sys
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))

import layout as lay
import materials
import railway_kit as rk

MARK = (-3.07, -.995, 2.49)  # locomotive-local (u, v, z); below the shared name board
DOOR = (-3.0, -.995, 2.975)  # centre of the existing 1.0 x 1.75 m exterior service door face
WIDTH, TILT = .30, 7.0
PATCH = .42                 # coplanar square of the door paint including blank margin
CELL = (1832, 788, 168, 168) # unused area of the existing 2048 Railway atlas
MARGIN = 6


def plane(frame, point):
    return (sum((point[i] - frame.o[i]) * d for i, d in enumerate(frame.vec(1, 0))),
            point[2] - frame.o[2])


def affine(points, uvs):
    """World plane (longitudinal coordinate, height) to UV, preserving the source tangent basis."""
    a = np.column_stack((points, np.ones(len(points))))
    transform = np.linalg.lstsq(a, uvs, rcond=None)[0]
    assert np.max(np.abs(a @ transform - uvs)) < 1e-5
    # The shared door's UV basis is +Z along texture U, -longitudinal along V.
    assert transform[1, 0] > 0 and transform[0, 1] < 0
    assert abs(transform[0, 0]) < 1e-5 and abs(transform[1, 1]) < 1e-5
    return transform


def door_face(faces, frame, centre, position):
    target = np.array(frame.site(*DOOR))
    normal = np.array(frame.v3(0, -1))
    candidates = [f for f in faces if np.linalg.norm(np.array(centre(f)) - target) < .001
                  and np.dot(np.array(f.normal), normal) > .99 and len(position(f)) == 4]
    assert len(candidates) == 1, f'Daishi door must resolve to exactly one exterior face: {len(candidates)}'
    return candidates[0]


def patch_uv(point):
    x, y, w, h = CELL
    u, z = point
    # Keep the same tangent basis as the original face, including its 90-degree chart rotation.
    return ((x + MARGIN + ((z - MARK[2]) / PATCH + .5) * (w - 2 * MARGIN)) / rk.ATLAS,
            1 - (y + MARGIN + ((u - MARK[0]) / PATCH + .5) * (h - 2 * MARGIN)) / rk.ATLAS)


def add_mark(module, frame):
    """Replace one existing outer face by four surrounding quads and one painted quad."""
    x, y, w, h = CELL
    # The cell is in unused space in the current layout. Guard future railway changes against
    # reusing it, with a gutter for filtering outside the UV bounds.
    for piece in list(module.pieces.values()) + list(module.props.values()):
        if piece['material'] != 'Railway':
            continue
        bm = piece['mesh'].bm
        uv = bm.loops.layers.uv[rk.RW_UV]
        for f in bm.faces:
            coords = np.array([lp[uv].uv[:] for lp in f.loops]) * rk.ATLAS
            coords[:, 1] = rk.ATLAS - coords[:, 1]
            lo, hi = coords.min(0) - 4, coords.max(0) + 4
            assert hi[0] < x or lo[0] > x+w or hi[1] < y or lo[1] > y+h, 'Daishi atlas cell overlaps railway UVs'

    bm = module.pieces['Locomotives']['mesh'].bm
    bm.normal_update()
    face = door_face(bm.faces, frame, lambda f: f.calc_center_median(), lambda f: f.verts)
    uv_layers = [bm.loops.layers.uv[name] for name in ('UVMap', rk.RW_UV)]
    outer = list(face.verts)
    points = [plane(frame, v.co) for v in outer]
    transform = affine([plane(frame, lp.vert.co) for lp in face.loops],
                       [lp[uv_layers[1]].uv[:] for lp in face.loops])
    tags = {name: face[bm.faces.layers.int[name]] for name in bm.faces.layers.int.keys()}
    inner = [bm.verts.new(frame.site(MARK[0] + math.copysign(PATCH/2, u-DOOR[0]), MARK[1],
                                    MARK[2] + math.copysign(PATCH/2, z-DOOR[2]))) for u, z in points]
    bm.faces.remove(face)

    def new_face(vertices, marked=False):
        f = bm.faces.new(vertices)
        for name, value in tags.items():
            f[bm.faces.layers.int[name]] = value
        for lp in f.loops:
            point = plane(frame, lp.vert.co)
            uv = patch_uv(point) if marked else np.array((*point, 1)) @ transform
            for layer in uv_layers:
                lp[layer].uv = uv

    for k in range(4):
        j = (k + 1) % 4
        new_face([outer[k], outer[j], inner[j], inner[k]])
    new_face(inner, marked=True)
    print('DAISHI: 300 mm mark on switcher 02 exterior, 5 coplanar quads replace one', flush=True)


def source_transform():
    """The matching, unmodified door on switcher 01 still uses the original paint chart."""
    import bpy
    px, py, radians = lay.RAIL.platform(0.0)
    f = rk.Local((px, py, 0), math.degrees(radians))
    loco_u = -lay.L['platform']['length']/2 - 7.1
    frame = f.sub(loco_u, lay.L['rail']['trackSpacing']/2)
    mesh = bpy.data.objects['PreGameComplex_Railway_Locomotives'].data
    source = door_face(mesh.polygons, frame, lambda p: p.center, lambda p: p.vertices)
    return affine([plane(frame, mesh.vertices[mesh.loops[i].vertex_index].co) for i in source.loop_indices],
                  [mesh.uv_layers.active.data[i].uv[:] for i in source.loop_indices])


def sample_image(image, u, v):
    h, w = image.shape[:2]
    x, y = np.clip(u*w-.5, 0, w-1), np.clip((1-v)*h-.5, 0, h-1)
    ix, iy = x.astype(int), y.astype(int)
    jx, jy = np.minimum(ix+1, w-1), np.minimum(iy+1, h-1)
    fx, fy = (x-ix)[..., None], (y-iy)[..., None]
    return (image[iy, ix]*(1-fx)*(1-fy) + image[iy, jx]*fx*(1-fy)
            + image[jy, ix]*(1-fx)*fy + image[jy, jx]*fx*fy)


def decorate(maps):
    # Reuse the reviewed V01 artwork and its original paper-removal and sampling algorithm.
    sys.path.insert(0, str(HERE.parents[2] / 'ooo-rovers' / 'art'))
    import daishi
    pencil = daishi.variants()[0]
    height = WIDTH * pencil.shape[0] / pencil.shape[1]
    ang = math.radians(TILT)
    transform = source_transform()
    x, y, w, h = CELL
    changed = set()
    for which, image in maps.items():
        scale = image.shape[0] / rk.ATLAS
        x0, y0, x1, y1 = (round(q * scale) for q in (x, y, x+w, y+h))
        # Extend the surrounding paint out through the gutter so the patch remains seamless under mipmaps.
        u = (((np.arange(y0, y1) + .5) / scale - y - MARGIN) / (h - 2*MARGIN) - .5) * PATCH
        z = (((np.arange(x0, x1) + .5) / scale - x - MARGIN) / (w - 2*MARGIN) - .5) * PATCH
        U, Z = np.meshgrid(u, z, indexing='ij')
        q = np.stack((U + MARK[0], Z + MARK[2], np.ones_like(U)), axis=-1) @ transform
        paint = sample_image(image, q[..., 0], q[..., 1])
        if which in ('Diffuse', 'ORM'):
            r = (U*math.cos(ang) + Z*math.sin(ang))/WIDTH + .5
            v = (-U*math.sin(ang) + Z*math.cos(ang))/height + .5
            ink = daishi.sample(pencil, r, v) * ((r >= 0) & (r <= 1) & (v >= 0) & (v <= 1))
            alpha = ink[..., None]
            if which == 'Diffuse':
                paint[..., :3] += (np.array((.76, .75, .68)) - paint[..., :3]) * alpha * .88
            else:
                paint[..., 1:3] += (np.array((.82, .03)) - paint[..., 1:3]) * alpha * .74
        region = image[y0:y1, x0:x1]
        if np.any(np.rint(region*255) != np.rint(paint*255)):
            changed.add(which)
        region[:] = paint
    return changed


def main():
    import bpy
    sys.path.insert(0, str(HERE / 'surfaces'))
    from common import write_png
    masters, paths = {}, {}
    for name in ('Diffuse', 'Normal', 'ORM', 'Emissive'):
        path = lay.TEXTURES / f'{materials.tex_name("Railway", name)}.png'
        img = bpy.data.images.load(str(path), check_existing=False)
        img.colorspace_settings.name = 'Non-Color'
        w, h = img.size
        data = np.empty(w*h*4, np.float32)
        img.pixels.foreach_get(data)
        bpy.data.images.remove(img)
        channels = 3 if path.read_bytes()[25] == 2 else 4
        masters[name] = data.reshape(h, w, 4)[::-1, :, :channels].copy()
        paths[name] = path
    changed = decorate(masters)
    for name in sorted(changed):
        write_png(paths[name], masters[name])
        print('DAISHI WROTE', paths[name], flush=True)


if __name__ == '__main__':
    main()
