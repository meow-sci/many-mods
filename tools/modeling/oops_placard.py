"""Author the approved OOPS equipment placard in a Blender model library.

Use build_placard() for each independent asset pack. The nominal 50 x 18 mm
plate uses the same source artwork and mesh in both packs. The caller places
its own existing stainless hex-head instances at BOLT_CENTRES.
"""
from pathlib import Path
import struct
import zlib
import xml.etree.ElementTree as ET

import bpy
import numpy as np

WIDTH, DEPTH, HEIGHT = .050, .018, .001
BOLT_CENTRES = tuple((x, y, HEIGHT) for x in (-.02265, .02265) for y in (-.00665, .00665))
ATLAS_SIZE = 512
TOP = (.035, .20, .965, .965)
ROOT = Path(__file__).resolve().parents[2]
ARTWORK = ROOT / 'branding/meowsci/out-of-power-systems/placard.png'


def write_png(path, rgb):
    rgb = (np.clip(rgb, 0, 1) * 255 + .5).astype(np.uint8)
    height, width, _ = rgb.shape
    filtered = np.concatenate((np.zeros((height, 1), dtype=np.uint8), rgb.reshape(height, width * 3)), axis=1)

    def chunk(tag, data):
        return struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data))

    path.write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>II5B', width, height, 8, 2, 0, 0, 0))
                     + chunk(b'IDAT', zlib.compress(filtered.tobytes(), 9)) + chunk(b'IEND', b''))


def sample_artwork(width, height, artwork=ARTWORK):
    image = bpy.data.images.load(str(artwork), check_existing=False)
    image.colorspace_settings.name = 'Non-Color'
    sw, sh = image.size
    data = np.empty(sw * sh * 4, dtype=np.float32)
    image.pixels.foreach_get(data)
    bpy.data.images.remove(image)
    data = data.reshape(sh, sw, 4)[::-1]
    yy, xx = np.meshgrid(np.linspace(0, sh - 1, height), np.linspace(0, sw - 1, width), indexing='ij')
    x0, y0 = xx.astype(int), yy.astype(int)
    x1, y1 = np.minimum(x0 + 1, sw - 1), np.minimum(y0 + 1, sh - 1)
    fx, fy = (xx - x0)[..., None], (yy - y0)[..., None]
    return (data[y0, x0] * (1 - fx) * (1 - fy) + data[y0, x1] * fx * (1 - fy)
            + data[y1, x0] * (1 - fx) * fy + data[y1, x1] * fx * fy)


def noise_field(rng, shape, columns, rows):
    """Smooth reproducible mottling, sampled at the requested texture resolution."""
    seeds = rng.uniform(-1, 1, (rows, columns))
    x = np.linspace(0, columns - 1, shape[1])
    y = np.linspace(0, rows - 1, shape[0])
    horizontal = np.array([np.interp(x, np.arange(columns), row) for row in seeds])
    return np.array([np.interp(y, np.arange(rows), col) for col in horizontal.T]).T


def paint_wear(rgb, rng):
    """Scuffed printed face, with an uneven gouge and locally missing paint."""
    shape = rgb.shape[:2]
    v, u = np.mgrid[0:1:complex(0, shape[0]), 0:1:complex(0, shape[1])]
    aspect = DEPTH / WIDTH
    broad = noise_field(rng, shape, 8, 4)
    mottling = noise_field(rng, shape, 32, 13)
    chips = noise_field(rng, shape, 113, 43)
    fine = rng.uniform(-1, 1, shape)
    weather = .11 * broad + .075 * mottling + .035 * chips + .018 * fine
    slate = np.array((37, 56, 66), dtype=float) / 255
    underlying = slate * (1.0 + 1.45 * weather[..., None])
    underlying += (.018 + .015 * mottling[..., None])
    color = np.clip(rgb * (1 + weather[..., None]), 0, 1)
    ink = np.clip((rgb.max(axis=2) - .30) * 3.0, 0, 1)

    def patch(cx, cy, rx, ry, rotation=0):
        dx, dy = u - cx, (v - cy) * aspect
        c, s = np.cos(rotation), np.sin(rotation)
        x, y = (c * dx + s * dy) / rx, (-s * dx + c * dy) / (ry * aspect)
        ragged = np.sqrt(x*x + y*y) + .20*mottling + .32*chips + .09*fine
        return np.clip((1 - ragged) * 2.6, 0, 1)

    def scratch(points, width):
        distance = np.full(shape, np.inf)
        for (ax, ay), (bx, by) in zip(points, points[1:]):
            dx, dy = bx - ax, (by - ay) * aspect
            px, py = u - ax, (v - ay) * aspect
            t = np.clip((px * dx + py * dy) / (dx*dx + dy*dy), 0, 1)
            distance = np.minimum(distance, np.hypot(px - t*dx, py - t*dy))
        return np.clip(1 - (distance + .0014*chips + .0006*fine) / width, 0, 1)

    # Long accidental tool gouge across the lightning symbol and top stripe.
    path = ((.038,.603), (.081,.518), (.132,.416), (.171,.357), (.202,.291), (.237,.173), (.278,.052), (.308,-.012))
    abrasion = scratch(path, .011)
    gouge = scratch(path, .0042)
    # A shallow rub across the upper sections of the first two O glyphs.
    rub = patch(.391,.322,.061,.063,-.17)
    rub = np.maximum(rub, .6 * scratch(((.338,.352),(.384,.330),(.430,.305),(.451,.275)), .006))
    # Impacted edges and chipped caution strip. The shapes deliberately differ.
    top_chip = patch(.680,.080,.036,.086,-.38)
    edge_chip = patch(.988,.279,.039,.076,-.22)
    lower_chip = patch(.268,.932,.023,.076,.61)
    lower_large = np.maximum(patch(.499,.958,.039,.129,-.2), .66*patch(.532,.992,.025,.088,.42))
    localized = np.maximum.reduce([top_chip, edge_chip, lower_chip, lower_large])
    # Irregular worn printing reveals the original painted substrate. Deepest flakes expose metal.
    paint_loss = np.clip(.70 * abrasion + .74 * rub + .83 * localized, 0, .97)
    paint_loss *= np.clip(.72 + .34*chips + .21*fine, .20, 1)
    color = color * (1 - paint_loss[..., None]) + underlying * paint_loss[..., None]
    flake = np.clip((localized + .43*chips + .17*fine - .78) * 2.7, 0, .85)
    core = np.clip(gouge * (.77 + .24*chips + .18*fine), 0, .95)
    exposed = np.maximum(flake, core)
    steel = np.array((.46,.49,.49)) * (1 + .20*chips[..., None] + .12*mottling[..., None])
    color = color * (1 - exposed[..., None]) + steel * exposed[..., None]
    # A narrow dark groove and broken bright scratch edge. Keep all relief in the texture.
    groove = np.clip((gouge - .62)*2.15,0,.66) * np.clip(.77 + .35*fine,0,1)
    color *= 1 - .34*groove[..., None]
    edge = np.clip((abrasion - .22) * (1-gouge) * .34, 0, .18)
    color += edge[..., None] * np.array((.32,.34,.35))
    color = np.clip(color, 0, 1)

    roughness = np.clip(.62 + .09*broad + .065*mottling + .035*fine + .12*paint_loss - .17*exposed, .35, .86)
    metal = np.clip(.30 * (1-ink) + .05*ink + .50*exposed, .04, .82)
    height = .014*mottling + .009*chips - .032*localized - .056*gouge
    gy, gx = np.gradient(height)
    normals = np.stack((gx * -1.6, gy * 1.6, np.ones(shape)), axis=-1)
    normals /= np.linalg.norm(normals, axis=-1, keepdims=True)
    return color, normals * .5 + .5, roughness, metal


def create_textures(folder, prefix, artwork=ARTWORK):
    folder.mkdir(parents=True, exist_ok=True)
    rng = np.random.default_rng(32)
    n = ATLAS_SIZE
    y, x = np.mgrid[0:n, 0:n]
    grain = 1 + .022 * rng.normal(size=(n, n)) + .012 * np.sin(x * .33 + y * .12)
    slate = np.array((37, 56, 66), dtype=float) / 255
    diffuse = np.broadcast_to(slate, (n, n, 3)).copy() * grain[..., None]
    u0, v0, u1, v1 = TOP
    left, right = round(u0 * n), round(u1 * n)
    top, bottom = round((1 - v1) * n), round((1 - v0) * n)
    logo = sample_artwork(right - left, bottom - top, artwork)
    rgb = logo[..., :3] * logo[..., 3:4] + slate * (1 - logo[..., 3:4])
    color, normal_face, rough_face, metal_face = paint_wear(rgb, rng)
    diffuse[top:bottom, left:right] = color
    normal = np.empty((n, n, 3), np.float32)
    normal[...] = (.5, .5, 1)
    normal[top:bottom, left:right] = normal_face
    roughness = np.clip(.63 + .025 * rng.standard_normal((n, n)), .5, .75)
    metal = np.full((n, n), .35)
    roughness[top:bottom, left:right] = rough_face
    metal[top:bottom, left:right] = metal_face
    orm = np.stack((np.ones((n, n)), roughness, metal), axis=-1)
    for suffix, data in (('Diffuse', diffuse), ('Normal', normal), ('ORM', orm)):
        write_png(folder / f'{prefix}_{suffix}.png', data)

def plate_material(folder, prefix, material_name):
    mat = bpy.data.materials.new(material_name)
    mat.use_nodes = True
    tree = mat.node_tree
    bsdf = tree.nodes['Principled BSDF']

    def tex(suffix, data):
        node = tree.nodes.new('ShaderNodeTexImage')
        node.image = bpy.data.images.load(str(folder / f'{prefix}_{suffix}.png'), check_existing=True)
        if data:
            node.image.colorspace_settings.name = 'Non-Color'
        return node.outputs[0]

    tree.links.new(tex('Diffuse', False), bsdf.inputs['Base Color'])
    separate = tree.nodes.new('ShaderNodeSeparateColor')
    tree.links.new(tex('ORM', True), separate.inputs[0])
    tree.links.new(separate.outputs['Green'], bsdf.inputs['Roughness'])
    tree.links.new(separate.outputs['Blue'], bsdf.inputs['Metallic'])
    nm = tree.nodes.new('ShaderNodeNormalMap')
    tree.links.new(tex('Normal', True), nm.inputs['Color'])
    tree.links.new(nm.outputs[0], bsdf.inputs['Normal'])
    return mat


def build_placard(name, folder, prefix, material_name):
    """A simple square-edged 50 x 18 mm sheet-metal plate."""
    material = plate_material(folder, prefix, material_name)
    hx, hy = WIDTH / 2, DEPTH / 2
    verts = [(x, y, z) for z in (0, HEIGHT) for x, y in ((-hx, -hy), (hx, -hy), (hx, hy), (-hx, hy))]
    faces = [(3, 2, 1, 0), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7), (4, 5, 6, 7)]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    uv = mesh.uv_layers.new(name='UVMap')
    # Top image occupies one rectangle. Separate side/bottom islands keep the square edges
    # and dark metal edge from sharing a painted face. All triangles retain valid UV area.
    for p in mesh.polygons:
        if p.index == len(mesh.polygons) - 1:
            u0, v0, u1, v1 = TOP
            for li in p.loop_indices:
                x, y, _ = mesh.vertices[mesh.loops[li].vertex_index].co
                uv.data[li].uv = (u0 + (.5 - x / (WIDTH))*(u1-u0),
                                  v0 + (.5 - y / (DEPTH))*(v1-v0))
        elif p.index == 0:
            for li in p.loop_indices:
                x, y, _ = mesh.vertices[mesh.loops[li].vertex_index].co
                uv.data[li].uv = (.03 + (x/WIDTH+.5)*.28, .025 + (y/DEPTH+.5)*.13)
        else:
            slot = p.index - 1
            col, row = slot % 8, slot // 8
            u0, v0 = .34 + col*.077, .025 + row*.079
            for li, pt in zip(p.loop_indices, ((u0,v0), (u0+.067,v0), (u0+.067,v0+.065), (u0,v0+.065))):
                uv.data[li].uv = pt
    mesh.materials.append(material)
    collection = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(collection)
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    return collection


def add_template(root, model, subpart, material, texture_prefix, texture_id_prefix):
    for channel in ('Diffuse', 'Normal', 'ORM'):
        ET.SubElement(root, 'Texture', Id=f'{texture_id_prefix}_{channel}', Path=f'Textures/{texture_prefix}_{channel}.ktx2', Category='Vessel')
    mat = ET.SubElement(root, 'PbrMaterial', Id=material)
    for tag, channel in (('Diffuse','Diffuse'), ('Normal','Normal'), ('AoRoughMetal','ORM')):
        ET.SubElement(mat, tag, Ref=f'{texture_id_prefix}_{channel}')
    sub = ET.SubElement(root, 'SubPart', Id=subpart, Model=model)
    pm = ET.SubElement(ET.SubElement(sub, 'Components'), 'PartModel', Key=f'{subpart}_Model')
    ET.SubElement(pm, 'Material', Ref=material)
    ET.SubElement(pm, 'RayTracing').text = 'Enabled'
