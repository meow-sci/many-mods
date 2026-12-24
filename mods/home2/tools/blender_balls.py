"""Paint and build home2's balls: assets/Textures/Balls_{Diffuse,Normal,ORM}.png, assets/Meshes/Home2Balls.glb and
art/home2-balls.blend. With a folder after "--" it also renders a line-up of them there (balls.png).

    blender --background --factory-startup --python-exit-code 1 --python tools/blender_balls.py [-- <folder>]

Every ball has its own tile of one 2048 px atlas, longitude by latitude. The paint is worked out from the direction of each
texel, so there is no seam and nothing is squeezed at the poles. The meshes are plain spheres of exactly the collider's
radius (assets/Home2Balls.xml). Blender +Z is the game's +X: up when a ball is put down. Each ball has a band with its name
and weight, two caps and something that runs from pole to pole, so its rolling and its spinning both show.
"""
import math
import os
import sys
import tempfile
from pathlib import Path

import blf
import bpy
import imbuf
import numpy as np
from mathutils import Vector

MOD = Path(__file__).resolve().parents[1]
ROOT = MOD.parents[1]
sys.dont_write_bytecode = True
sys.path[:0] = [str(MOD / 'art'), str(ROOT / 'tools' / 'modeling')]
from export_parts import evaluated_geometry  # noqa: E402
from part_format import Glb  # noqa: E402
from textures import rgb, smooth, write_png  # noqa: E402

SIZE, COLUMNS, ROWS, GUTTER = 2048, 2, 4, 8
WIDE, HIGH = SIZE // COLUMNS, SIZE // ROWS
CAPS, MARGIN = 88, 34
# name -> (radius m, words on the band, two sides each)
BALLS = {
    'SteelSmall': (.1, None),
    'Foam': (.3, ('FOAM', '3.4 kg')),
    'Wood': (.3, ('WOOD', '79 kg')),
    'Rubber': (.3, ('RUBBER', '124 kg')),
    'Aluminium': (.3, ('ALUMINIUM', '305 kg')),
    'Steel': (.3, ('STEEL', '888 kg')),
    'Tungsten': (.3, ('TUNGSTEN', '2183 kg')),
    'Beach': (1.0, None),
}


def hashed(x, y, z, seed):
    h = (x * 374761393 + y * 668265263 + z * 1440662683 + seed * 974634777) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFF).astype(np.float32) / 65535


def noise(p, seed):
    cell = np.floor(p).astype(np.int64)
    f = p - cell
    f = f * f * (3 - 2 * f)
    total = 0
    for i in range(8):
        a, b, c = i & 1, i >> 1 & 1, i >> 2
        weight = (f[..., 0] if a else 1 - f[..., 0]) * (f[..., 1] if b else 1 - f[..., 1]) * (f[..., 2] if c else 1 - f[..., 2])
        total = total + weight * hashed(cell[..., 0] + a, cell[..., 1] + b, cell[..., 2] + c, seed)
    return total


def written(text):
    """White text on black as an array, bottom row first: CAPS pixels of capital letter with MARGIN above and below."""
    blf.size(0, CAPS * 1.4)
    image = imbuf.new((math.ceil(blf.dimensions(0, text)[0]) + 8, CAPS + 2 * MARGIN))
    blf.color(0, 1, 1, 1, 1)
    with blf.bind_imbuf(0, image):
        blf.position(0, 4, MARGIN, 0)
        blf.draw_buffer(0, text)
    path = os.path.join(tempfile.mkdtemp(), 'text.png')
    imbuf.write(image, filepath=path)
    loaded = bpy.data.images.load(path)
    pixels = np.empty(len(loaded.pixels), np.float32)
    loaded.pixels.foreach_get(pixels)
    pixels = pixels.reshape(loaded.size[1], loaded.size[0], -1)
    bpy.data.images.remove(loaded)
    return pixels[..., 3] * pixels[..., 0]


class Skin:
    """One tile being painted: the direction of every texel, on a ball of radius 1, and the layers."""

    def __init__(self, name, seed):
        self.name, self.seed, self.radius = name, seed, BALLS[name][0]
        x, y = np.meshgrid(np.arange(WIDE) - GUTTER + .5, np.arange(HIGH) - GUTTER + .5)
        self.lon = x / (WIDE - 2 * GUTTER) * math.tau
        self.lat = math.pi / 2 - y / (HIGH - 2 * GUTTER) * math.pi          # goes on over the poles in the gutter
        flat = np.cos(self.lat)
        self.d = np.stack([flat * np.cos(self.lon), flat * np.sin(self.lon), np.sin(self.lat)], -1)
        self.z = self.d[..., 2]
        self.lon = np.arctan2(self.d[..., 1], self.d[..., 0])
        shape = self.z.shape
        self.color, self.height = np.zeros((*shape, 3), np.float32), np.zeros(shape, np.float32)
        self.rough, self.metal, self.ao = np.full(shape, .6, np.float32), np.zeros(shape, np.float32), np.ones(shape, np.float32)

    def fbm(self, scale, salt=0, octaves=4, stretch=(1, 1, 1)):
        total, weight, amp = 0, 0, 1.
        for o in range(octaves):
            total = total + amp * noise(self.d * np.array(stretch) * scale * (1 << o) + 40, self.seed * 100 + salt + 17 * o)
            weight += amp
            amp *= .55
        return total / weight

    def paint(self, mask, color=None, rough=None, metal=None):
        mask = np.clip(mask, 0, 1).astype(np.float32)
        if color is not None:
            self.color = self.color * (1 - mask[..., None]) + (rgb(color) if isinstance(color, str) else color) * mask[..., None]
        if rough is not None:
            self.rough = self.rough * (1 - mask) + rough * mask
        if metal is not None:
            self.metal = self.metal * (1 - mask) + metal * mask

    def shade(self, factor):
        self.color = self.color * np.asarray(factor)[..., None]

    def band(self, half, soft=.006):
        """Round the equator, up to `half` of the radius from it."""
        return 1 - smooth(half - soft, half + soft, np.abs(self.z))

    def cap(self, half_angle, soft=.012):
        return 1 - smooth(half_angle - soft, half_angle + soft, np.arccos(np.clip(np.abs(self.z), 0, 1)))

    def meridians(self, count, width, phase=0.):
        """Lines from pole to pole: 1 on them; `width` as a part of the radius."""
        off = np.abs((self.lon / math.tau * count + phase + .5) % 1 - .5) / count * math.tau
        return 1 - smooth(width * .6, width, off * np.cos(self.lat))

    def words(self, colour, half):
        """The two texts, each twice round the band, turned so that they read upright with +Z up."""
        texts = BALLS[self.name][1]
        for k in range(4):
            tile = written(texts[k % 2])
            tall, wide = tile.shape
            high = 1.05 * half * tall / CAPS                     # of the radius, for the whole text box
            across = min(high * wide / tall, 1.32)
            high = across * tall / wide
            off = (self.lon - k * math.pi / 2 + math.pi) % math.tau - math.pi
            u, v = off / across + .5, np.arcsin(np.clip(self.z, -1, 1)) / high + .5
            inside = (u > 0) & (u < 1) & (v > 0) & (v < 1) & (np.cos(self.lat) > .5)
            ink = np.zeros_like(self.z)
            ink[inside] = tile[(v[inside] * (tall - 1)).astype(int), (u[inside] * (wide - 1)).astype(int)]
            self.paint(ink * smooth(.12, .3, self.fbm(14, 61 + k, 3)), colour, .6, 0)

    def wear(self, dirt=.4, bare=None):
        """Scuffs, soil from the floor and, where `bare` names what is under the paint, chips."""
        fine, broad = self.fbm(16, 11), self.fbm(2.6, 23)
        self.shade(1 + (fine - .5) * .16)
        self.rough += (fine - .5) * .18
        soil = smooth(.50, .74, broad) * dirt
        self.paint(soil * .5, '#5d5138')
        self.rough += soil * .16
        scuff = smooth(.66, .73, self.fbm(5, 37, 3, (1, 5, 1))) * .5 + smooth(.67, .74, self.fbm(5, 41, 3, (6, 1, 2))) * .5
        self.shade(1 - .22 * scuff)
        self.rough += scuff * .1
        if bare:
            chip = smooth(.69, .72, self.fbm(9, 47))
            self.paint(chip * .85, *bare)
            self.height -= chip * .0004

    def finish(self):
        """Colour, normal and occlusion-roughness-metal. Heights are in metres."""
        dy = np.zeros_like(self.height)
        dx = np.zeros_like(self.height)
        up, east = math.pi * self.radius / (HIGH - 2 * GUTTER), math.tau * self.radius / (WIDE - 2 * GUTTER)
        dy[1:-1] = (self.height[:-2] - self.height[2:]) / (2 * up)
        dx[:, 1:-1] = (self.height[:, 2:] - self.height[:, :-2]) / (2 * east * np.maximum(np.abs(np.cos(self.lat[:, 1:-1])), .05))
        gentle = 1 / np.sqrt(1 + (dx * dx + dy * dy) / .5 ** 2)
        normal = np.stack([-dx * gentle, -dy * gentle, np.ones_like(dx)], -1)
        normal /= np.linalg.norm(normal, axis=-1, keepdims=True)
        orm = np.stack([self.ao, np.clip(self.rough, .14, .97), np.clip(self.metal, 0, 1)], -1)
        return self.color, normal * .5 + .5, orm


# ---- the balls ----

def foam(s):
    s.color[:] = rgb('#e8702a')
    s.rough[:] = .95
    pores = smooth(.60, .70, s.fbm(34, 3, 2))
    s.height -= pores * .0015
    s.shade(1 - .38 * pores)
    s.ao *= 1 - .4 * pores
    s.shade(1 + (s.fbm(3, 5) - .5) * .25)
    s.paint(s.cap(.42), '#f2d7a6', .95)
    s.paint(s.meridians(4, .035), '#f2d7a6', .95)
    band = s.band(.24)
    s.paint(band, '#f2e6cf', .92)
    s.shade(1 - .16 * pores * band)
    s.words('#3a2415', .24)
    s.wear(.5)


def wood(s):
    # A turned block: rings round an axis that lies aslant, so they show as arches on the sides.
    axis = Vector((.94, .22, .26)).normalized()
    wobble = (s.fbm(2.2, 3)[..., None] - .5) * .30
    p = s.d + wobble
    away = np.linalg.norm(p - (p @ np.array(axis))[..., None] * np.array(axis) + np.array((0, .35, .2)), axis=-1)
    ring = (away * 9) % 1
    grain = smooth(.0, .75, ring) * (1 - smooth(.88, 1., ring))
    s.color[:] = rgb('#c08a4e')
    s.paint(grain * .75, '#7d4c22')
    s.shade(1 + (s.fbm(20, 7, 3, (1, 5, 5)) - .5) * .42)
    s.rough[:] = .62
    s.height -= grain * .0004
    crack = smooth(.735, .75, s.fbm(3, 13, 3, (1, 6, 6)))
    s.paint(crack * .7, '#2d1a0c', .9)
    s.height -= crack * .001
    s.paint(s.cap(.36), '#2f5f3a', .5)
    s.paint(s.meridians(2, .045, .25), '#2f5f3a', .5)
    for z in (.31, -.31):
        s.paint(1 - smooth(.022, .03, np.abs(s.z - z)), '#f0e4c4', .5)
    s.paint(s.band(.23), '#2f5f3a', .5)
    s.words('#f0e4c4', .23)
    s.wear(.35, ('#a87440', .7, 0))


def rubber(s):
    s.color[:] = rgb('#26282b')
    s.rough[:] = .84
    ribs = s.meridians(16, .032) * (1 - s.cap(.40)) * (1 - s.band(.29))
    s.height -= ribs * .004
    s.ao *= 1 - .5 * ribs
    s.shade(1 - .4 * ribs)
    s.paint(s.cap(.33), '#d8362c', .7)
    s.paint(s.meridians(2, .05) * (1 - s.band(.25)), '#d8362c', .7)
    s.paint(s.band(.24), '#d8362c', .7)
    s.words('#f3efe6', .24)
    s.shade(1 + .5 * smooth(.55, .8, s.fbm(4, 9)) * (s.color.max(-1) < .25))      # chalky bloom of old rubber
    s.wear(.6)


def metal_base(s, colour, rough, brushed):
    s.color[:] = rgb(colour)
    s.rough[:] = rough
    s.metal[:] = 1
    streaks = s.fbm(7, 5, 3, (1, 1, 14))                       # turned on a lathe: rings about the poles
    s.shade(1 + (streaks - .5) * brushed)
    s.rough += (streaks - .5) * brushed * .5


def aluminium(s):
    metal_base(s, '#dcdee0', .34, .30)
    s.paint(s.cap(.36), '#1f63c4', .4, .35)
    s.paint(s.meridians(4, .028) * (1 - s.band(.24)), '#1f63c4', .4, .35)
    s.paint(s.band(.23), '#1f63c4', .4, .35)
    s.words('#ffffff', .23)
    s.wear(.2, ('#dcdee0', .34, 1))


def steel(s):
    metal_base(s, '#8b8f94', .42, .22)
    blue = smooth(.45, .7, s.fbm(2.4, 31))
    s.shade(1 - .22 * blue)
    groove = s.meridians(2, .02, .25)
    s.height -= groove * .003
    s.ao *= 1 - .5 * groove
    s.shade(1 - .5 * groove)
    rust = np.maximum(smooth(.60, .72, s.fbm(5, 33)), smooth(.40, .8, groove) * smooth(.45, .6, s.fbm(6, 35)))
    s.paint(rust * .75, '#7a4526', .85, 0)
    s.paint(s.cap(.40), '#e9e6de', .5, 0)
    s.paint(s.cap(.22), '#b3261e', .5, 0)
    s.paint(s.band(.24), '#b3261e', .5, 0)
    s.paint(s.band(.24) * s.meridians(4, .11, .5), '#e9e6de', .5, 0)
    s.words('#ffffff', .24)
    s.wear(.35, ('#73767a', .45, 1))


def tungsten(s):
    metal_base(s, '#3d4148', .30, .30)
    slant = ((s.lon / math.tau * 16 + s.z * 3.2) % 1) < .5
    s.paint(s.band(.38), '#17181a', .55, 0)
    s.paint(s.band(.38) * slant, '#e8b414', .55, 0)
    s.paint(s.band(.25), '#e8b414', .55, 0)
    s.paint(s.cap(.30), '#e8b414', .55, 0)
    s.paint(s.meridians(2, .04, .25) * (1 - s.band(.38)), '#e8b414', .55, 0)
    s.words('#17181a', .25)
    s.wear(.25, ('#4a4e55', .35, 1))


def steel_small(s):
    # The checked ball of a crash test: eighths, bare steel against blue.
    metal_base(s, '#b4b8bc', .26, .2)
    dark = (s.d[..., 0] * s.d[..., 1] * s.z) > 0
    s.paint(dark, '#153a8a', .45, 0)
    s.paint(s.cap(.22), '#f0efe9', .45, 0)
    s.wear(.25, ('#8b8f94', .4, 1))


def beach(s):
    gore = np.floor(s.lon / math.tau * 6) % 6
    s.rough[:] = .42
    for k, colour in enumerate(('#e23b2e', '#f4f1ea', '#1f7fd0', '#f4f1ea', '#f5c21b', '#2fa35a')):
        s.paint(gore == k, colour)
    weld = s.meridians(6, .012)
    s.height += weld * .003
    s.shade(1 - .22 * weld)
    crease = smooth(.45, .8, s.fbm(3, 5, 3, (4, 4, 1))) * smooth(.35, .9, np.abs(s.z))
    s.height += crease * .008                                  # it puckers towards the ends
    s.shade(1 - .08 * crease)
    s.paint(s.cap(.17), '#f4f1ea', .4)
    ring = np.abs(np.arccos(np.clip(np.abs(s.z), 0, 1)) - .17)
    s.paint(1 - smooth(.006, .012, ring), '#9b978e', .5)
    s.paint((s.z > 0) * s.cap(.035), '#2f6fb0', .4)           # the valve
    s.wear(.3)


PAINTERS = {'SteelSmall': steel_small, 'Foam': foam, 'Wood': wood, 'Rubber': rubber, 'Aluminium': aluminium, 'Steel': steel,
            'Tungsten': tungsten, 'Beach': beach}


def textures():
    maps = [np.zeros((SIZE, SIZE, 3), np.float32) for _ in range(3)]
    for i, name in enumerate(BALLS):
        skin = Skin(name, i + 1)
        PAINTERS[name](skin)
        top, left = i // COLUMNS * HIGH, i % COLUMNS * WIDE
        for target, layer in zip(maps, skin.finish()):
            target[top:top + HIGH, left:left + WIDE] = layer
    for kind, image in zip(('Diffuse', 'Normal', 'ORM'), maps):
        path = MOD / 'assets' / 'Textures' / f'Balls_{kind}.png'
        write_png(path, image)
        print('TEXTURE', path.name, path.stat().st_size // 1024, 'KB', flush=True)


# ---- model ----

def sphere(name, radius, around, tile=0):
    """A sphere of quads by longitude and latitude, its corners at exactly `radius`."""
    down = around // 2
    points, faces, corners = [Vector((0, 0, radius)), Vector((0, 0, -radius))], [], []
    for r in range(1, down):
        a = math.pi * r / down
        points += [Vector((math.sin(a) * math.cos(b), math.sin(a) * math.sin(b), math.cos(a))) * radius
                   for b in (math.tau * k / around for k in range(around))]

    def at(r, k):
        return 0 if r == 0 else 1 if r == down else 2 + (r - 1) * around + k % around

    def uv(r, k):
        left, top = tile % COLUMNS * WIDE + GUTTER, tile // COLUMNS * HIGH + GUTTER
        return (left + k / around * (WIDE - 2 * GUTTER)) / SIZE, 1 - (top + r / down * (HIGH - 2 * GUTTER)) / SIZE
    for r in range(down):
        for k in range(around):
            ring = [(r, k), (r + 1, k), (r + 1, k + 1), (r, k + 1)]
            if r == 0:
                ring = [(0, k + .5), *ring[1:3]]
            elif r == down - 1:
                ring = [ring[0], (down, k + .5), ring[3]]
            faces.append([at(q, int(c)) for q, c in ring])
            corners += [uv(*corner) for corner in ring]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(points, [], faces)
    mesh.uv_layers.new(name='UVMap').uv.foreach_set('vector', [v for pair in corners for v in pair])
    mesh.shade_smooth()
    mesh.normals_split_custom_set_from_vertices([p.normalized() for p in points])
    mesh.validate()
    return bpy.data.objects.new(name, mesh)


def material():
    m = bpy.data.materials.new('Home2_Balls')
    m.use_nodes = True
    tree = m.node_tree
    shader = next(n for n in tree.nodes if n.type == 'BSDF_PRINCIPLED')

    def image(kind):
        node = tree.nodes.new('ShaderNodeTexImage')
        node.image = bpy.data.images.load(str(MOD / 'assets' / 'Textures' / f'Balls_{kind}.png'))
        node.image.colorspace_settings.name = 'sRGB' if kind == 'Diffuse' else 'Non-Color'
        return node.outputs[0]
    tree.links.new(image('Diffuse'), shader.inputs['Base Color'])
    bump = tree.nodes.new('ShaderNodeNormalMap')
    tree.links.new(image('Normal'), bump.inputs['Color'])
    tree.links.new(bump.outputs[0], shader.inputs['Normal'])
    split = tree.nodes.new('ShaderNodeSeparateColor')
    tree.links.new(image('ORM'), split.inputs[0])
    tree.links.new(split.outputs[1], shader.inputs['Roughness'])
    tree.links.new(split.outputs[2], shader.inputs['Metallic'])
    return m


def picture(folder, balls):
    """The set in a row, each turned a little, for a look at the paint."""
    scene = bpy.context.scene
    x = 0
    for obj in balls:
        r = BALLS[obj.name.removeprefix('Home2_Ball')][0]
        x += r + .12
        obj.location, obj.rotation_euler = (x, 0, r), (math.radians(-14), math.radians(8), math.radians(-90 - 12))
        x += r
    ground = bpy.data.meshes.new('ground')
    ground.from_pydata([(-20, -20, 0), (30, -20, 0), (30, 20, 0), (-20, 20, 0)], [], [(0, 1, 2, 3)])
    scene.collection.objects.link(bpy.data.objects.new('ground', ground))
    sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN'))
    sun.data.energy, sun.rotation_euler = 3.5, (math.radians(40), math.radians(20), 0)
    scene.collection.objects.link(sun)
    world = bpy.data.worlds.new('sky')
    world.use_nodes = True
    world.node_tree.nodes['Background'].inputs[0].default_value = (.45, .55, .7, 1)
    scene.world = world
    camera = bpy.data.objects.new('camera', bpy.data.cameras.new('camera'))
    camera.location, camera.rotation_euler, camera.data.lens = (x / 2 + .1, -7.6, 1.5), (math.radians(83), 0, 0), 38
    scene.collection.objects.link(camera)
    scene.camera = camera
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 48
    scene.render.resolution_x, scene.render.resolution_y = 1920, 760
    scene.render.filepath = str(Path(folder) / 'balls.png')
    bpy.ops.render.render(write_still=True)
    print('RENDERED', scene.render.filepath)


def main():
    folder = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else None
    textures()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    paint = material()
    balls = []
    for i, (name, (radius, _)) in enumerate(BALLS.items()):
        obj = sphere(f'Home2_Ball{name}', radius, 80 if radius > .5 else 64 if radius > .2 else 40, i)
        obj.data.materials.append(paint)
        scene.collection.objects.link(obj)
        balls.append(obj)
    picking = [sphere(f'Home2_Ball{round(r * 20)}_VM', r, 16) for r in sorted({r for r, _ in BALLS.values()})]
    for obj in picking:
        scene.collection.objects.link(obj)
    bpy.context.view_layer.update()
    graph = bpy.context.evaluated_depsgraph_get()
    glb = Glb()
    for obj in balls + picking:
        vertices, indices = evaluated_geometry(obj, graph, True)
        glb.mesh(obj.name, vertices, indices)
        far = [math.dist((0, 0, 0), v[:3]) for v in vertices]
        print('MESH', obj.name, len(indices) // 3, 'triangles, radius', round(min(far), 5), 'to', round(max(far), 5))
    target = MOD / 'assets' / 'Meshes' / 'Home2Balls.glb'
    target.write_bytes(glb.bytes())
    print('EXPORT', target.name, target.stat().st_size // 1024, 'KB')
    for obj in picking:
        bpy.data.objects.remove(obj)
    x = 0
    for obj in balls:                                          # side by side in the file
        r = BALLS[obj.name.removeprefix('Home2_Ball')][0]
        obj.location.x = x + r
        x += 2 * r + .2
    bpy.context.preferences.filepaths.save_version = 0
    blend = MOD / 'art' / 'home2-balls.blend'
    blend.unlink(missing_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(blend), compress=True, relative_remap=True)
    if folder:
        picture(folder, balls)


if __name__ == '__main__':
    main()
