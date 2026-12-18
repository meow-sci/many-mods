"""Screen-print the catman artwork on the existing inspection-plate UV islands after baking."""
import argparse
import os
import sys
from pathlib import Path

import bpy
import numpy as np

ART = Path(__file__).resolve().parent
os.environ['KSA_ROVER_ART_ROOT'] = str(ART)
sys.path.insert(0, str(ART.parents[1] / 'pre-game' / 'art'))
from textures import write_png

PARTS = {
    'Lights': [('LightFlood', '20W', 1), ('LightTwin', '7W', 2), ('LightPod', '7W', 1)],
    'LightsMini': [('LightFloodS', '10W', 1)],
}


def pixels(path):
    image = bpy.data.images.load(str(path))
    width, height = image.size
    data = np.empty(width * height * 4, np.float32)
    image.pixels.foreach_get(data)
    bpy.data.images.remove(image)
    return data.reshape(height, width, 4)


def plate_faces(head, atlas_size):
    """The outward rectangular face of each existing 50 x 18 mm service plate."""
    mesh = head.data
    for face in mesh.polygons:
        if face.normal.z < .995 or len(face.vertices) != 4:
            continue
        xy = np.array([(mesh.vertices[i].co.x, mesh.vertices[i].co.y) for i in face.vertices])
        width, height = np.ptp(xy, axis=0)
        if not (.047 < width < .052 and .016 < height < .020):
            continue
        uv = np.array([tuple(mesh.uv_layers.active.data[i].uv) for i in face.loop_indices]) * atlas_size
        yield xy, uv


def sample(image, local):
    """Bilinearly sample the high-resolution transparent artwork."""
    height, width, _ = image.shape
    points = np.clip(local * (width, height) - .5, (0, 0), (width-1, height-1))
    x, y = points[..., 0], points[..., 1]
    x0, y0 = x.astype(int), y.astype(int)
    x1, y1 = np.minimum(x0+1, width-1), np.minimum(y0+1, height-1)
    fx, fy = (x-x0)[..., None], (y-y0)[..., None]
    return (image[y0, x0]*(1-fx)*(1-fy) + image[y0, x1]*fx*(1-fy)
            + image[y1, x0]*(1-fx)*fy + image[y1, x1]*fx*fy)


def paint_plate(atlas, xy, uv, artwork):
    # Fit the inverse UV mapping so arbitrary UV island rotations retain the same print orientation.
    lower, upper = np.min(xy, axis=0), np.max(xy, axis=0)
    local = (xy-lower)/(upper-lower)
    inverse = np.linalg.lstsq(np.column_stack((uv, np.ones(4))), local, rcond=None)[0]
    lo = np.floor(np.min(uv, axis=0)).astype(int)
    hi = np.ceil(np.max(uv, axis=0)).astype(int)
    ys, xs = np.mgrid[lo[1]:hi[1], lo[0]:hi[0]]
    old = atlas[ys, xs, :3].copy()
    accumulated = np.zeros_like(old)
    rng = np.random.default_rng(int(lo[0] + lo[1]*atlas.shape[1]))
    grain = (1 + .018*rng.standard_normal(xs.shape) + .012*np.cos(xs*.21 + ys*.17))[..., None]

    # Four-by-four subpixel samples preserve small lettering at the shipped atlas resolution.
    # The transparent artwork margin retains the baked plate border and mounting screws.
    for fx in (.125, .375, .625, .875):
        for fy in (.125, .375, .625, .875):
            location = np.stack((xs+fx, ys+fy, np.ones_like(xs)), axis=-1) @ inverse
            ink = sample(artwork, location)
            mask = ink[..., 3:4] * np.all((location >= 0) & (location <= 1), axis=-1)[..., None]
            accumulated += old*(1-mask) + np.clip(ink[..., :3]*grain, 0, 1)*mask
    atlas[ys, xs, :3] = accumulated/16


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--atlas', choices=PARTS, required=True)
    parser.add_argument('--saved', action='store_true', help='Use the kept models for an existing freshly baked atlas.')
    config = parser.parse_args(sys.argv[sys.argv.index('--')+1:])
    source = ART if config.saved else ART / 'out'
    path = ART / 'textures' / f'PreGame_Rover_{config.atlas}_Diffuse.png'
    atlas = pixels(path)
    for key, rating, count in PARTS[config.atlas]:
        with bpy.data.libraries.load(str(source / f'{key}.blend'), link=False) as (_, loaded):
            loaded.collections = [key]
        head = next(obj for obj in loaded.collections[0].objects if obj.name.endswith('_Head'))
        faces = list(plate_faces(head, (atlas.shape[1], atlas.shape[0])))
        if len(faces) != count:
            raise RuntimeError(f'{key}: expected {count} housing service plate(s), found {len(faces)}')
        artwork = pixels(ART / 'catman' / f'plate-{rating}.png')
        for xy, uv in faces:
            paint_plate(atlas, xy, uv, artwork)
        print(f'CATMAN {key}: {count} housings', flush=True)
    write_png(path, atlas[::-1, :, :3])


if __name__ == '__main__':
    main()
