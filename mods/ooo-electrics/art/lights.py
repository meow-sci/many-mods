"""Legacy procedural starter geometry. Local dimensions below are in mm, +X up, +Z forward.
Writes new scratch models and UV layouts under out/legacy. Import selected geometry explicitly for authoring.

    blender --background --factory-startup --python-exit-code 1 --python lights.py -- --legacy-preview
"""
import os
import sys
from pathlib import Path

import bmesh
import bpy

ART = Path(__file__).resolve().parent
os.environ['KSA_ROVER_ART_ROOT'] = str(ART)
sys.path[:0] = [str(ART), str(ART.parents[1] / 'ooo-rovers' / 'art')]
import cores
import geo
import spec
from wheels import Slots

SIDES = (-1, 1)
FINISHES = ['Case', 'Rubber', 'Foot', 'Nickel', 'Orange', 'Screw', 'Cooler']
OPTICS = {
    'Lights': ['Amber', 'Red', 'Flood', 'Pod', 'Twin', 'PlateFlood', 'PlatePod', 'PlateTwin'],
    'LightsMini': ['ButtonAmber', 'ButtonRed', 'StripS', 'StripL', 'FloodS', 'PlateFloodS'],
}
# Dimensions of the original procedural recipes. The current art assemblies
# have separate bracket, pin and guard placements and are authored in Blender.
LEGACY_AIMED = {
    'LightFlood': ([.082, .45, .058], [.054, .418, .058], .055),
    'LightTwin': ([.114, .36, .078], [.084, .328, .078], .072),
    'LightPod': ([.12, .12, .084], [.09, .088, .084], .075),
    'LightFloodS': ([.082, .25, .058], [.054, .218, .058], .055),
}


class Shell(geo.Shape):
    """Each operation adds a closed solid in coordinates relative to the object's own pivot."""
    def __init__(self, slots):
        super().__init__()
        self.paint = cores.Painter(self, slots)
        self.socket_back = self.bm.faces.layers.int.new('socket_back')
        self.vm = geo.Shape()

    def plate(self, surface, x, y, h, w, z0, z1, cut, bevel=0):
        """Octagonal face plate with clipped corners and a narrow chamfer around the exposed rim."""
        def ring(z, inset):
            a, b, c = h / 2 - inset, w / 2 - inset, cut - inset / 2
            outline = [(-a, -b+c), (-a+c, -b), (a-c, -b), (a, -b+c),
                       (a, b-c), (a-c, b), (-a+c, b), (-a, b-c)]
            return [(x+u, y+v, z) for u, v in outline]

        loops = [ring(z0, 0)]
        if bevel:
            loops.append(ring(z1 - bevel, 0))
        loops.append(ring(z1, bevel))
        with self.paint(surface):
            self.rings(loops)

    def screw(self, point, axis=(0, 0, 1), radius=2.6):
        """Bright retaining screw with a dark hex socket."""
        p, d = geo.V(*point), geo.V(*axis)
        with self.paint('Screw'):
            self.cylinder(p - d * .5, p + d * .85, radius, 10, radius * .9)
        with self.paint('Rubber'):
            back, _ = self.cylinder(p + d * .6, p + d * .99, radius * .46, 6)
            self.bm.faces.get(back)[self.socket_back] = 1

    def make(self, name, sub):
        pivot = sub['pivot']
        for shape, suffix in ((self, ''), (self.vm, '_VM')):
            bmesh.ops.scale(shape.bm, vec=(.001,) * 3, verts=shape.bm.verts[:])
            bm = shape.finish(smooth_angle=36 if not suffix else None, uv='box' if suffix else None)
            key = f"{name}_{sub['name']}" + suffix
            obj = geo.to_object(key, bm, pivot, geo.collection(name))
            if suffix:
                obj.hide_render = True
                obj.hide_set(True)
            else:
                self.paint.slots.attach(obj)
                visible = obj
        return visible


def taper_sockets(obj):
    """Keep the UV layout of the full cylinders. A point inside each screw closes the socket with ten fewer triangles."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    tag = bm.faces.layers.int['socket_back']
    for face in [f for f in bm.faces if f[tag]]:
        apex = face.calc_center_median() + face.normal * .001
        bmesh.ops.pointmerge(bm, verts=face.verts[:], merge_co=apex)
    bm.faces.layers.int.remove(tag)
    print('BUILT', obj.name, geo.tris(bm), 'triangles', flush=True)
    bm.to_mesh(obj.data)
    bm.free()


def marker(s, p):
    """Press-fit diffuser, retaining lips and two through-screws on a flat EPDM pad."""
    h, w, d = (v * 1000 for v in p['size'])
    s.vm.box((-h/2, -w/2, 0), (h/2, w/2, d))
    s.plate('Rubber', 0, 0, h-2, w-2, 0, 3, 6)
    s.plate('Case', 0, 0, h, w, 2.5, 12.5, 7, 1.8)
    s.plate('Nickel', 0, 0, 28, 210, 12, 14, 6, .7)
    s.plate('Rubber', 0, 0, 26, 208, 13.5, 15.2, 5.5)
    s.plate(p['name'].removeprefix('Light'), 0, 0, 24, 206, 15, d, 5, 2.5)
    for side in SIDES:
        y = side * 114.5
        with s.paint('Rubber'):
            s.cylinder((0, y, 12), (0, y, 13.2), 6.3, 12, 5.7)
        s.screw((0, y, 13.1), radius=4.5)
        with s.paint('Foot'):
            for sign in SIDES:
                s.box((sign*11-1, y-4, 12), (sign*11+1, y+4, 13))


def button(s, p):
    """Single sealed marker. Round gasket, twelve-sided lock ring and a captive dome."""
    diameter, _, d = (v * 1000 for v in p['size'])
    r = diameter / 2
    s.vm.cylinder((0, 0, 0), (0, 0, d), r, 16)
    with s.paint('Rubber'):
        s.cylinder((0, 0, 0), (0, 0, 3.1), r, 24)
    with s.paint('Case'):
        s.cylinder((0, 0, 2.5), (0, 0, 9.2), r, 12, r-.5)
    with s.paint('Nickel'):
        s.cylinder((0, 0, 8.6), (0, 0, 10.5), r-1, 24, r-2)
    with s.paint('Case'):
        s.cylinder((0, 0, 10), (0, 0, 11.6), r-2.9, 24, r-3.6)
    for y in SIDES:
        s.screw((0, y*13, 11.5), radius=1.45)
    with s.paint(p['name'].removeprefix('Light')):
        s.lathe([(0, 11), (11.5, 11), (11.5, 13), (10.1, 15.5), (7.2, d-.75), (0, d)], (0, 0, 0), 'Z', 24)


def strip(s, p):
    """Very shallow white lamp. The polycarbonate extrusion seats between two edge rails in a sealed channel."""
    h, w, d = (v * 1000 for v in p['size'])
    s.vm.box((-h/2, -w/2, 0), (h/2, w/2, d))
    s.plate('Rubber', 0, 0, h-1, w-1, 0, 2.1, 2.5)
    s.plate('Case', 0, 0, h, w, 1.8, 9.5, 3.5, 1)
    s.plate('Nickel', 0, 0, 12.8, w-24, 9, 10.5, 1.4, .45)
    s.plate('Rubber', 0, 0, 11.3, w-25, 10, 11, 1.2)
    s.plate(p['name'].removeprefix('Light'), 0, 0, 9.8, w-26, 10.7, d, 1.2, 1.1)
    for t in SIDES:
        # Compression blocks, a thin seal indicator and a visible screw for each end.
        y = t * (w/2 - 7)
        s.plate('Cooler', 0, y, 14.2, 11.2, 9, 11.7, 2.4, .9)
        s.screw((0, y, 11.5), radius=3.5)
        with s.paint('Orange'):
            y -= t * 7.5
            s.rbox((-7.9, y-.8, 2.6), (7.9, y+.8, 9.4), .55, 1)


def bracket(s, p):
    """Separate bent titanium feet. Current enters through the right trunnion so there is no moving cable."""
    pivot = p['subparts'][1]['pivot'][0] * 1000
    edge = p['size'][1] * 500
    pod = p['name'] == 'LightPod'
    if pod:
        with s.paint('Foot'):
            s.rbox((1, -32, -17), (6, 32, 17), 1.5, 1)
        s.vm.box((0, -25, -16), (6, 25, 16))
    for t in SIDES:
        y = t * (edge - 10)
        def foot(inset):
            width = 17.5 - inset
            centre = t * (edge - 23.5)
            return (centre - width, centre + width)

        a, b = foot(0)
        s.vm.box((0, a, -25), (8, b, 25))
        s.vm.box((7, y-4, -15), (pivot+12, y+4, 15))
        with s.paint('Rubber'):
            s.rbox((0, a, -25), (3, b, 25), 1.2, 1)
        a, b = foot(.6)
        with s.paint('Foot'):
            s.rbox((2.5, a, -24.5), (8, b, 24.5), 1.3, 1)
            outline = [(6, -23), (13, -23), (pivot-6, -14), (pivot+6, -14), (pivot+14, -6),
                       (pivot+14, 6), (pivot+6, 14), (pivot-6, 14), (13, 23), (6, 23)]
            s.rings([[(x, yy, z) for x, z in outline] for yy in (y-3, y+3)])
        # Two tensioners on the foot, one large axle with a keyed lock nut on the upright.
        for dz in SIDES:
            s.screw((8, t * (edge - 30), dz*14), (1, 0, 0), 4.7)
        def axle(surface, i, j, r, n=16):
            with s.paint(surface):
                s.cylinder((pivot, t*(edge-i), 0), (pivot, t*(edge-j), 0), r, n)
        axle('Rubber', 23, 5, 12)
        axle('Orange', 5.5, 3, 10.8)
        axle('Screw', 4, .35, 8.1, 6)
        axle('Rubber', 1, 0, 4.2, 6)
        # Stamped rib running down the outside of each ear.
        with s.paint('Case'):
            s.rbox((13, y+t*3-1, -6), (pivot-16, y+t*3+1, 6), .9, 1)
        with s.paint('Orange'):
            s.box((16, y+t*4-.45, -4), (20, y+t*4+.45, 4))


def service_plate(s, lens, x, y, z):
    """Thin serial plate on the cooler, legible from the rear when elevated."""
    with s.paint('Plate' + lens):
        s.box((x-.45, y-25, z-9), (x+.55, y+25, z+9))
    for t in SIDES:
        with s.paint('Nickel'):
            s.cylinder((x+.2, y+22*t, z), (x+.9, y+22*t, z), 1.4, 8)


def flood(s, p):
    h, w, d = (v * 500 for v in p['headSize'])
    lens = p['name'].removeprefix('Light')
    small = lens == 'FloodS'
    cells, pitch = (4, 44) if small else (8, 47)
    s.vm.box((-h, -w, -d), (h, w, d))
    # Extruded finned heat sink, slim compression gasket and screw-on faceplate.
    s.plate('Cooler', 0, 0, 2*h-4, 2*w-4, -17, 9, 7)
    s.plate('Rubber', 0, 0, 2*h-2, 2*w-2, 8, 12.5, 7)
    s.plate('Case', 0, 0, 2*h, 2*w, 12, d-3, 8, 2.3)
    s.plate('Rubber', 0, 0, 41, cells*pitch+3, d-3.5, d-2.5, 5)
    service_plate(s, lens, h-2, 0, -5)
    with s.paint('Cooler'):
        for i in range(-2, 3):
            x = 9*i
            s.rbox((x-1.65, 12-w, -d+abs(i)*1.8), (x+1.65, w-12, -16), 1.2, 1)
    for t in SIDES:
        # Cross caps strengthen the pivot. Two orange seal witnesses run over the top.
        y = t * (w - 6)
        with s.paint('Case'):
            s.rbox((-h, y-6, -23), (h, y+6, 17), 4, 1)
        with s.paint('Orange'):
            s.rbox((-26, y-t*9-2, -19), (26, y-t*9+2, 10), 1.3, 1)
        end = t*(w-11)
        for x in (-14, 14):
            s.screw((x, end, d-3), radius=3.5)
        for y in ((58,) if small else (50, 102, 154)):
            s.screw((h-2, t*y, -6), (1, 0, 0), 2.9)
        with s.paint('Orange'):
            s.box((-5, end-1.5, d-3.3), (5, end+1.5, d-2.2))
    for i in range(cells):
        y = (i - (cells-1)/2)*pitch
        s.plate('Nickel', 0, y, 38.5, pitch-2, d-3, d-1.3, 5, .7)
        s.plate(lens, 0, y, 35.5, pitch-5, d-2, d, 4, 1.2)


def projector(s, y, h, w, d, lens):
    """Stepped casting, copper-coloured seal, spun reflector lip and a slightly domed Fresnel lens."""
    s.vm.box((-h, y-w, -d), (h, y+w, d))
    s.plate('Cooler', 0, y, 2*h-11, 2*w-8, -d+14, 12, 12, 2)
    s.plate('Rubber', 0, y, 2*h-4, 2*w-4, 10, 15.5, 14)
    s.plate('Case', 0, y, 2*h, 2*w, 15, d-7, 13, 3)
    service_plate(s, lens, h-5.5, y, -8)
    r = h - 5
    # Fan-like cooling fins broaden at the waist of the lamp.
    with s.paint('Cooler'):
        for i in range(-3, 4):
            x, extent = 9*i, w-6-max(abs(i)-1, 0)*3
            s.rbox((x-1.7, y-extent, -d+abs(i)*2), (x+1.7, y+extent, -d+15), 1.35, 1)
    def disc(surface, a, b, radius, end):
        with s.paint(surface):
            s.cylinder((0, y, d+a), (0, y, d+b), radius, 24, end)
    disc('Rubber', -8, -5, r, r)
    disc('Orange', -6, -3.7, r-1.3, r-1.6)
    disc('Nickel', -4.5, -1.8, r-3.2, r-4.6)
    disc('Case', -2.5, -.4, r-6.5, r-6.5)
    with s.paint(lens):
        rr = r-8
        s.lathe([(0, d-2), (rr, d-2), (rr, d-1), (rr*.85, d-.4), (0, d)], (0, y, 0), 'Z', 24)
    for xt in SIDES:
        # Folded protective brows stiffen the face and shield the seal along each rim.
        with s.paint('Case'):
            s.rbox((xt*(h-1.7)-1.65, y-22, d-10), (xt*(h-1.7)+1.65, y+22, d-.5), 1.15, 1)
        for yt in SIDES:
            s.screw(((h-11.7)*xt, y+(w-11.7)*yt, d-7), radius=3.6)


def spot(s, p):
    h, w, d = (v * 500 for v in p['headSize'])
    if p['name'] == 'LightPod':
        projector(s, 0, h, w, d, 'Pod')
    else:
        # The exposed bridge gives the beams a 168 mm baseline. Cabling runs inside the square tube.
        with s.paint('Case'):
            s.rbox((-16, -w, -14), (16, w, 14), 3, 1)
        s.vm.box((-16, -w, -14), (16, w, 14))
        for t in SIDES:
            projector(s, t*84, h, 50, d, 'Twin')
            for y in (t*26, t*142):
                with s.paint('Cooler'):
                    s.rbox((-19, y-7, -17), (19, y+7, 17), 3.5, 1)
                with s.paint('Orange'):
                    s.rbox((-20, y-2.6, -18), (20, y+2.6, 18), 1.5, 1)
        s.plate('Rubber', 0, 0, 21, 33, 13, 16, 4)
        with s.paint('Nickel'):
            for i in range(-1, 2):
                y = i*8
                s.beam((-6, y-2, 16), (6, y+2, 16), 3.6, 2, up=(0, 0, 1))


def build(atlas, parts):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    slots = Slots(atlas, FINISHES + OPTICS[atlas])
    names, objects = [], []
    for name, p in parts.items():
        if p['set'] != atlas:
            continue
        names.append(name)
        body = button if name.startswith('LightButton') else strip if name.startswith('LightStrip') else marker
        for sub in p['subparts']:
            s = Shell(slots)
            make = {'Body': body, 'Base': bracket, 'Head': flood if name.startswith('LightFlood') else spot}[sub['name']]
            scale = p.get('modelScale', 1)
            # Author the original proportions, then scale the complete shell and picking mesh together.
            make(s, dict(p, size=[v / scale for v in p['size']]) if scale != 1 else p)
            if scale != 1:
                for shape in (s, s.vm):
                    bmesh.ops.scale(shape.bm, vec=(scale,) * 3, verts=shape.bm.verts[:])
            objects.append(s.make(name, sub))
    # A 400 mm strip must fit across the whole atlas. Give smaller lenses more density.
    density = {atlas + '_' + s: 3.5 if s.startswith('Plate') else 1.25 if s.startswith('Strip') else 2.25
               for s in OPTICS[atlas]}
    cores.pack(objects, angle=58, margin=.0015, mount=False, density=density)
    for obj in objects:
        taper_sockets(obj)
    cores.save_each(names, atlas)


if __name__ == '__main__':
    if '--legacy-preview' not in sys.argv:
        raise SystemExit('Use --legacy-preview to generate scratch geometry. The committed Library.blend is the source.')
    spec.OUT = spec.OUT / 'legacy'
    spec.OUT.mkdir(parents=True, exist_ok=True)
    parts = spec.load()['parts']
    # The old recipes build whole housings. They are a starting point for new geometry,
    # while the shared prototypes and assembled lights remain authored in Blender.
    for name in ('LightButtonGreen', 'LightButtonBlue', 'LightButtonWhite', 'LightBar8'):
        parts.pop(name)
    for part in parts.values():
        part['subparts'] = [piece for piece in part['subparts'] if not piece['name'].startswith('Bolt')]
    for name in ('LightButtonAmber', 'LightButtonRed'):
        parts[name]['subparts'] = parts[name]['subparts'][:1]
    # Restore the old atlas assignment for the archived compact flood recipe.
    parts['LightFloodS']['set'] = 'LightsMini'
    for name, (size, head_size, pivot) in LEGACY_AIMED.items():
        parts[name].update(size=size, headSize=head_size, subparts=[
            {'name': 'Base', 'pivot': [0, 0, 0]},
            {'name': 'Head', 'pivot': [pivot, 0, 0]},
        ])
    atlases = OPTICS
    if '--part' in sys.argv:
        requested = sys.argv[sys.argv.index('--part')+1]
        if requested not in parts:
            raise SystemExit(f'{requested} has no archived procedural recipe. Use the authored assembly instead.')
        atlases = [parts[requested]['set']]
    for atlas in atlases:
        build(atlas, parts)
