"""LED lenses in the Lights atlas. Draw the refractor and the dies behind it in object space, then bake them
with the bodywork. KSA gets just the standard four images. Emissive contains only the active region of each lens.
"""
import bpy
import numpy as np

from surfaces import Nodes
from surfaces_cores import S


def metal(base, alt, strength, rough, edge, wear=1.1):
    return S(base=base, alt=alt, metal=strength, rough=rough, finish='anodised', brush=0, edge=edge, round=.00125,
             chips=.35, wear=wear, dust=.26, up_dust=.08, film=.04, ao=.011, corner_d=.0035, streaks=.34)


SURFACES = {
    'Lights_Case': metal('#26313a', '#394654', .6, .4, .68, 1.5),
    'Lights_Cooler': metal('#202630', '#272c31', .5, .43, .55),
    'Lights_Rubber': S(base='#17191c', alt='#21252b', finish='rubber', rough=.65, edge=0, dust=.18,
                       up_dust=.06, ao=.007, corner_d=.002),
    'Lights_Foot': metal('#888681', '#a9a9aa', .96, .44, .52),
    'Lights_Nickel': metal('#c9cac6', '#afb7be', 1., .31, .42, .5),
    'Lights_Screw': metal('#b3b3ad', '#93969b', 1., .34, .36, .6),
    'Lights_Orange': metal('#e0701b', '#f58c29', .55, .34, .52, .8),
}


def clip(v):
    return np.clip(v, 0., 1.)


def mix(d, a, b):
    return a + clip(d)[..., None] * (np.asarray(b) - a)


def stripe(x, half, softness=.03):
    return clip((half + softness - np.abs(x)) / softness)


def marker(x, z, amber):
    """Ten closely spaced TIR lenses under a tinted horizontal ribbed cover."""
    u = (x % 20 - 10.) / 10.
    v = z / 10.
    border = stripe(x, 99., 2.) * stripe(v, .85, .16)
    dim, bright = ((81, 29, 8), (244, 131, 12)) if amber else ((54, 6, 13), (218, 20, 16))
    r = np.hypot(u, v)
    rings = np.cos(24 * r)
    ribs = np.sin(z * 2.7)
    die = stripe(u, .35, .04) * stripe(v, .32, .04)
    a = border * clip(.64 + .15 * rings + .16 * ribs + .18 * np.cos(3*u))
    colour = mix(a, dim, bright)
    colour = mix(.83 * die, colour, (255, 215, 116) if amber else (255, 106, 74))
    # MeshIndirect uses the red channel as a white mask. Keep most of the lens unlit so its tint survives.
    glow = (.012 * a + (.18 * die + .025 * stripe(r, .7)) * border)[..., None]
    return colour, glow * ([1., .19, .005] if amber else [1., .005, .002]), .09 * ribs + .035 * rings


def button(x, z, amber):
    """Single die behind a molded prismatic dome. The perimeter flutes reflect light to either side."""
    u, v = x / 11.5, z / 11.5
    r, a = np.hypot(u, v), np.arctan2(v, u)
    dim, bright = ((92, 27, 4), (248, 126, 14)) if amber else ((61, 5, 11), (233, 26, 18))
    rib = np.cos(a*18) * stripe(r-.72, .16, .08)
    fresnel = np.sin(r*42)
    light = clip(.72 - .4*r + .17*rib + .09*fresnel + .18*np.cos(2*a))
    die = stripe(u, .24, .035) * stripe(v, .24, .035)
    colour = mix(light, dim, bright)
    colour = mix(die, colour, (255, 221, 139) if amber else (255, 134, 82))
    glow = (.006*light + .20*die + .03*stripe(r, .43, .25))[..., None]
    return colour, glow * ([1., .19, .005] if amber else [1., .005, .002]), .04*rib + .035*fresnel


def strip(x, z, short):
    """Clear bar with a ribbed frost layer. Eight or thirty-two dies lie on an 11.5 mm pitch."""
    u = ((x % 11.5) - 5.75) / 5.75
    v = z / 4.
    outer = stripe(v, .84, .2) * stripe(x, 44 if short else 182, 2)
    fresnel = np.cos(z*3.6)
    r = np.hypot(u, v)
    die = stripe(u, .36, .07) * stripe(v, .4, .08) * outer
    texture = (.55 + .12*fresnel + .15*np.cos(2*u) + .13*np.cos(r*12))
    colour = mix(texture * outer, (76, 93, 106), (210, 225, 232))
    colour = mix(.8*die, colour, (250, 228, 165))
    glow = (.28*texture*outer + .42*die + .19*np.exp(-r*r*4)*outer)[..., None]
    return colour, glow * [.88, .95, 1.], .055*fresnel + .025*np.cos(r*12)


def flood(x, z, small):
    """Pressed-square beam spreader with four or eight cells. Two rows of stepped reflector facets per cell."""
    pitch = 44. if small else 47.
    u = ((x % pitch) - pitch/2) / (17.5 if small else 19.)
    v = z / 16.
    r = np.hypot(u, v)
    a = np.arctan2(v, u)
    outer = np.maximum(abs(u), abs(v))
    reflect = .22 * np.sin(6 * a) + .16 * np.sin(11 * r) + .17 * np.cos(np.floor(a * 8.) * .65)
    prism = np.sin(13*u) * np.sin(13*v)
    brightness = .48 + 1.4 * reflect + .22 * prism
    colour = mix(brightness, (32, 44, 53), (213, 228, 239))
    inside = stripe(outer, .9, .09)
    colour = mix(inside, (35, 47, 57), colour)
    die = stripe(abs(u) - .138, .10) * stripe(abs(v) - .15, .11)
    colour = mix(die, colour, (252, 217, 132))
    colour = mix(.3*stripe(r-.54, .04), colour, (238, 247, 253))
    glow = clip(.085 + .32 * clip(brightness) + .60 * die + .18 * stripe(r, .53)) * inside
    return colour, glow[..., None] * [.83, .94, 1.], .12*prism + .45*np.cos(5*r)


def projector(x, z, twin):
    """Concentric refractor, faceted reflector, centre phosphor bonded to its carrier."""
    u = (abs(x) - 84) / 29. if twin else x / 32.
    v = z / (29. if twin else 32.)
    r, a = np.hypot(u, v), np.arctan2(v, u)
    # Two broad bright banks in the reflector, broken into separate facets by the flutes.
    facets = np.floor(a * 16. / np.pi) * np.pi / 16.
    banks = .46 + .28*np.cos(facets * 2.) + .22*np.sin(facets * 7.) + .13*np.cos(facets * 13.)
    flutes = np.sin(r * 82)
    colour = mix(banks + .1 * flutes, (28, 39, 49), (207, 227, 232))
    colour = mix(stripe(r-.86, .015, .012), colour, (213, 221, 235))
    centre = mix(.5 + .48*v + .19*np.cos(19*r), (14, 23, 36), (76, 117, 142))
    centre = mix(stripe(r-.6, .023), centre, (13, 28, 40))
    centre = mix(stripe(r-.49, .01), centre, (193, 223, 228))
    centre = mix(stripe(r-.24, .04), centre, (25, 34, 43))
    centre = mix(stripe(r, .19), centre, (217, 211, 187))
    die = stripe(u, .105, .016) * stripe(v, .105, .016)
    centre = mix(die, centre, (255, 211, 112))
    colour = mix(stripe(r, .63), colour, centre)
    edge = stripe(r, .915, .06)
    colour = mix(edge, (26, 32, 42), colour)
    glow = mix(stripe(r, .64), (.075 + .26 * clip(banks))[..., None], (.63*np.exp(-6*r*r) + .4*die)[..., None])
    glow += .09 * stripe(r-.48, .014)[..., None]
    return colour, glow * [.86, .94, 1.] * edge[..., None], .067*flutes + .26*np.cos(11*r)


def serial(x, z, kind):
    """Screen-printed wattage and a registration mark on the inspection plate."""
    glyphs = {'0': [7, 5, 5, 5, 7], '1': [2, 6, 2, 2, 7], '2': [7, 1, 7, 4, 7],
              '7': [7, 1, 2, 2, 2], 'W': [17, 17, 21, 21, 10]}
    # Each of the twin bar's two housings carries one 7 W emitter.
    label = {'PlateFlood': '20W', 'PlateFloodS': '10W'}.get(kind, '7W')
    col = mix(stripe(x, 24, .5) * stripe(z, 8, .5), (107, 109, 112), (30, 37, 43))
    for i in range(3):
        ink = stripe(x + 16 - .32*z - 3.35*i, 1.05, .2) * stripe(z, 4, .3)
        col = mix(ink, col, (231, 134, 41))
    start = -4 if len(label) == 3 else 2
    for ch in label:
        n = 5 if ch == 'W' else 3
        for row, value in enumerate(glyphs[ch]):
            for bit in range(n):
                if value & (1 << (n-bit-1)):
                    ink = stripe(x-start-bit*1.7, .78, .14) * stripe(z+(row-2)*1.7, .78, .14)
                    col = mix(ink, col, (218, 219, 208))
        start += 1.7*(n+1)
    return col, np.zeros((*x.shape, 3)), np.zeros_like(x)


def optics(mat, p):
    n = Nodes(mat)
    # Oversampled planar projection in physical coordinates, independent of how pack() rotated each island.
    kind = p['lens']
    tag = kind.startswith('Plate')
    areas = dict(Amber=(212, 28), Red=(212, 28), Flood=(390, 40), Twin=(240, 64), Pod=(68, 68),
                 ButtonAmber=(26, 26), ButtonRed=(26, 26), StripS=(100, 12), StripL=(380, 12), FloodS=(180, 40))
    w, h = (52, 20) if tag else areas[kind]
    v, u = np.mgrid[:h*5, :w*5].astype(np.float32)
    x, z = (u + .5) / 5 - w/2, (v + .5) / 5 - h/2
    if tag:
        colour, glow, height = serial(x, z, kind)
    elif kind in ('Amber', 'Red'):
        colour, glow, height = marker(x, z, kind == 'Amber')
    elif kind.startswith('Button'):
        colour, glow, height = button(x, z, kind == 'ButtonAmber')
    elif kind.startswith('Strip'):
        colour, glow, height = strip(x, z, kind == 'StripS')
    elif kind.startswith('Flood'):
        colour, glow, height = flood(x, z, kind == 'FloodS')
    else:
        colour, glow, height = projector(x, z, kind == 'Twin')
    obj = n.new('TexCoord').outputs['Object']
    xyz = n.new('SeparateXYZ', {0: obj}).outputs
    x, z = xyz[0], xyz[2]
    if tag:
        if kind == 'PlateTwin':
            x = n.add(x, n.mul(n.math('SIGN', x), -.084))
        z = n.add(xyz[1], .005 if kind.startswith('PlateFlood') else .008)
    coord = n.vec(n.add(.5, n.mul(x, 1000/w)), n.add(.5, n.mul(z, 1000/h)))

    def project(field, name):
        im = bpy.data.images.new(kind + name, width=w*5, height=h*5, float_buffer=True, is_data=True)
        pixels = np.ones((h*5, w*5, 4), np.float32)
        pixels[..., :3] = field
        im.pixels.foreach_set(pixels.ravel())
        return n.new('TexImage', {'Vector': coord}, image=im, extension='EXTEND').outputs[0]

    col = project((colour/255.)**2.2, 'Tint')
    orm = n.new('CombineColor', {0: 1., 1: n.add(.35 if tag else .09, n.mul(n.noise(obj, 42.), .19)), 2: .1}).outputs[0]
    bump = n.new('Bump', {'Height': project((height+1)[..., None], 'Flutes'), 'Distance': .001,
                          'Strength': .76}).outputs[0]
    shader = n.new('BsdfPrincipled', {'Normal': bump, 'Base Color': col, 'Roughness': .19})
    emission = n.new('Emission')
    out = n.new('OutputMaterial')
    n.t.links.new(shader.outputs[0], out.inputs['Surface'])
    colours = {'Diffuse': col, 'ORM': orm, 'Emissive': project(glow, 'Emitter')}
    target = n.new('TexImage')
    n.t.nodes.active = target
    return dict(nodes=n, colours=colours, shader=shader.outputs[0], emission=emission, out=out, target=target)


for key, settings in list(SURFACES.items()):
    SURFACES[key.replace('Lights_', 'LightsMini_')] = settings
for name in ('Amber', 'Red', 'Flood', 'Pod', 'Twin', 'PlateFlood', 'PlatePod', 'PlateTwin'):
    SURFACES['Lights_' + name] = dict(builder=optics, lens=name)
for name in ('ButtonAmber', 'ButtonRed', 'StripS', 'StripL', 'FloodS', 'PlateFloodS'):
    SURFACES['LightsMini_' + name] = dict(builder=optics, lens=name)
