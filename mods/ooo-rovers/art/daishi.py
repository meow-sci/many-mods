"""Project the approved grease-pencil marks into existing rover UV islands in part metres.

No new mesh, material or runtime texture is needed. The projection runs during the atlas bake.
"""
import math
import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import spec

# part: variant, centre, right direction, up direction, physical width, tilt, pencil RGB.
# All coordinates are in the existing Body sub-part's metre frame.
DARK = (.22, .20, .18)
LIGHT = (.72, .72, .65)
PLACEMENTS = {
    'CoreM': (1, (.1281, -.073, -.109), (0, 1, 0), (0, 0, 1), .054, -30, LIGHT),
    'CoreS': (2, (.06405, -.006, -.042), (0, 1, 0), (0, 0, 1), .050, 5, LIGHT),
    'BatteryM': (1, (.144, -.065, .026), (0, 1, 0), (0, 0, 1), .080, -17, DARK),
    'BatteryL': (2, (.216, .092, .020), (0, 1, 0), (0, 0, 1), .115, 21, DARK),
    'ChassisM': (1, (.108, -.53, -.783), (0, 0, -1), (1, 0, 0), .105, 10, DARK),
    'ChassisL': (3, (.005, -.32, -1.55), (0, 1, 0), (1, 0, 0), .125, -7, DARK),
    'ChassisDune': (3, (.1705, .35, 1.45), (0, 1, 0), (0, 0, 1), .125, 7, DARK),
    'ChassisS': (3, (-.10, -.125, -.239), (0, -1, 0), (0, 0, 1), .115, -12, DARK),
}


def read_image(path):
    image = bpy.data.images.load(str(path), check_existing=False)
    image.colorspace_settings.name = 'Non-Color'
    width, height = image.size
    data = np.empty(width * height * 4, np.float32)
    image.pixels.foreach_get(data)
    bpy.data.images.remove(image)
    return data.reshape(height, width, 4)[::-1, :, :3].copy()


def variants():
    # The original sheet has four drawings. Use the two clean variants and the approved worn V03.
    sheet = read_image(spec.ART / 'reference/daishi/D01-grease-pencil-variants.png')
    h, w = sheet.shape[:2]
    crops = [(.035, .038, .477, .440), (.51, .038, .983, .440),
             (.035, .515, .477, .922)]
    masks = []
    for x0, y0, x1, y1 in crops:
        region = sheet[round(h*y0):round(h*y1), round(w*x0):round(w*x1)]
        ink = np.clip((.94 - region.mean(axis=2)) / .79, 0, 1)
        # Discard the paper tone while retaining the fine speckling and the hand-drawn edges.
        ink[ink < .035] = 0
        yy, xx = np.where(ink > .08)
        masks.append(ink[yy.min():yy.max()+1, xx.min():xx.max()+1])
    return masks


def sample(mask, u, v):
    """Bilinear sampling of the original pencil stroke coverage."""
    h, w = mask.shape
    x = np.clip(u * (w - 1), 0, w - 1)
    y = np.clip((1 - v) * (h - 1), 0, h - 1)
    ix, iy = x.astype(int), y.astype(int)
    jx, jy = np.minimum(ix+1, w-1), np.minimum(iy+1, h-1)
    fx, fy = x-ix, y-iy
    return (mask[iy, ix]*(1-fx)*(1-fy) + mask[iy, jx]*fx*(1-fy)
            + mask[jy, ix]*(1-fx)*fy + mask[jy, jx]*fx*fy)


def project(mesh, mark, size, pencil, preserve_thin_strokes=False):
    _, centre, right, up, width, tilt, _ = mark
    # Authoring scripts convert part (+X up) to Blender (+Z up) when making the mesh.
    centre, right, up = (np.array((y, z, x)) for x, y, z in (centre, right, up))
    normal = np.cross(right, up)
    theta = math.radians(tilt)
    r = math.cos(theta)*right + math.sin(theta)*up
    u = -math.sin(theta)*right + math.cos(theta)*up
    height = width*pencil.shape[0]/pencil.shape[1]
    mesh.calc_loop_triangles()
    uv_layer = mesh.uv_layers.active.data
    coverage = np.zeros((size, size), np.float32)
    for tri in mesh.loop_triangles:
        p = np.array([mesh.vertices[i].co[:] for i in tri.vertices]) - centre
        if np.dot(tri.normal[:], normal) < .85 or np.max(np.abs(p @ normal)) > .0015:
            continue
        plane = np.stack((p @ r / width + .5, p @ u / height + .5), axis=1)
        if np.any(plane.max(axis=0) < 0) or np.any(plane.min(axis=0) > 1):
            continue
        uv = np.array([uv_layer[i].uv[:] for i in tri.loops])
        uv[:, 1] = 1 - uv[:, 1]
        pixel = uv*size - .5
        lo = np.maximum(np.floor(pixel.min(axis=0)).astype(int), 0)
        hi = np.minimum(np.ceil(pixel.max(axis=0)).astype(int)+1, size)
        if np.any(lo >= hi):
            continue
        a, b, c = pixel
        matrix = np.column_stack((b-a, c-a))
        if abs(np.linalg.det(matrix)) < 1e-8:
            continue
        yy, xx = np.mgrid[lo[1]:hi[1], lo[0]:hi[0]]
        inverse = np.linalg.inv(matrix).T
        xy = np.stack((xx-a[0], yy-a[1]), axis=-1) @ inverse
        inside = (xy[..., 0] >= -1e-6) & (xy[..., 1] >= -1e-6) & (xy.sum(axis=-1) <= 1+1e-6)
        mapped = plane[0] + xy @ (plane[1:]-plane[0])
        valid = inside & np.all((mapped >= 0) & (mapped <= 1), axis=-1)
        if np.any(valid):
            target = coverage[lo[1]:hi[1], lo[0]:hi[0]]
            p = mapped[valid]
            ink = sample(pencil, p[:, 0], p[:, 1])
            if preserve_thin_strokes:
                # The shared battery atlas has a small lid island. Sample the actual pixel footprint
                # so fine pencil lines survive minification, mixing coverage and peak density.
                footprint = inverse @ (plane[1:]-plane[0])
                samples = []
                for dx in (-.375, -.125, .125, .375):
                    for dy in (-.375, -.125, .125, .375):
                        offset = np.array((dx, dy)) @ footprint
                        point = p + offset
                        samples.append(sample(pencil, point[:, 0], point[:, 1]))
                ink = .55*np.max(samples, axis=0) + .45*np.mean(samples, axis=0)
            target[valid] = np.maximum(target[valid], ink)
    if not np.any(coverage > .1):
        raise ValueError(f'No visible UV coverage for {mesh.name}')
    return coverage


def decorate(rgb, which, members):
    if which not in ('Diffuse', 'ORM'):
        return rgb
    names = [name for name, _ in members if name in PLACEMENTS]
    if not names:
        return rgb
    pencils = variants()
    for name in names:
        mark = PLACEMENTS[name]
        mesh = bpy.data.objects[spec.mesh_name(name, 'Body')].data
        mask = project(mesh, mark, rgb.shape[0], pencils[mark[0]-1],
                       preserve_thin_strokes=name.startswith('Battery'))
        # Blend to muted grease pencil and dull the sheen locally. Preserve baked AO and surrounding material.
        alpha = np.minimum(mask * (.82 if which == 'Diffuse' else .74), 1)[..., None]
        if which == 'Diffuse':
            rgb = rgb * (1-alpha) + np.array(mark[-1], np.float32)*alpha
        else:
            rgb[..., 1:3] = rgb[..., 1:3]*(1-alpha) + np.array((.82, .03), np.float32)*alpha
        print(f'DAISHI {name} {which}: {int(np.count_nonzero(mask > .1))} marked texels', flush=True)
    return rgb
