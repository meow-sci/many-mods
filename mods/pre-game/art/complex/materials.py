"""The material table of the launch complex: every tiling material and atlas, its texture size, metres per tile, flat
placeholder colour, bucket and maps. Also writes the placeholder textures and assets/PreGameComplex_Materials.xml.

    python materials.py [--force]      (any Python; no packages)

Texture files: assets/Textures/Complex_<Name>_{Diffuse,Normal,ORM[,Emissive][,Alpha]}.png. Placeholders are 64 px flat
colours and are written only where no file exists yet (--force overwrites), so the surface task (art/complex/surfaces/)
replaces them by writing the same names at full size. Material ids: PreGameComplex_<Name>.

UVs: a tiling material is laid out in metres by kit.py (u, v = site metres / `tile`), continuous across pieces. An atlas
material's pieces carry their own UVs (the block-out puts every face on the atlas's middle texel).
"""
import struct
import sys
import zlib
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import layout  # noqa: E402

MAPS = ('Diffuse', 'Normal', 'ORM')

# name: kind, texture size, metres per tile (tiling only), flat colour (sRGB hex), roughness, metal, extras.
# extras: 'alpha' (Blended bucket, an Alpha map), 'emissive' (an Emissive map, glows with our shader), 'terrain'
# (Terrain bucket: samples the ground colour).
TABLE = {
    'CastConcrete':  ('tile', 2048, 4, '#a8a49c', .85, 0, ()),
    'FloorConcrete': ('tile', 2048, 6, '#9d9a94', .55, 0, ()),
    'PadConcrete':   ('tile', 2048, 8, '#8f8b84', .9, 0, ()),
    'Firebrick':     ('tile', 2048, 2, '#9a6a4c', .9, 0, ()),
    'Paver':         ('tile', 2048, 3, '#b2aca2', .8, 0, ()),
    'Asphalt':       ('tile', 2048, 5, '#3c3d3f', .9, 0, ()),
    'Kerb':          ('tile', 2048, 2, '#bdb9b1', .8, 0, ()),
    'Terrazzo':      ('tile', 2048, 3, '#d8d2c6', .35, 0, ()),
    'CarpetTile':    ('tile', 2048, 2, '#4a5560', .95, 0, ()),
    'PaintedWall':   ('tile', 2048, 4, '#e6e3dc', .8, 0, ()),
    'WhiteSteel':    ('tile', 2048, 3, '#eeeeea', .45, .1, ()),
    'GreySteel':     ('tile', 2048, 2, '#7d8287', .5, .6, ()),
    'Grating':       ('tile', 2048, 1, '#9a9c98', .6, .8, ()),
    'HazardStripe':  ('tile', 2048, 1, '#e0b020', .6, 0, ()),
    'OakSlats':      ('tile', 2048, 2, '#a97a4c', .6, 0, ()),
    'CeilingPanel':  ('tile', 2048, 2, '#e9e9e6', .8, 0, ()),
    'RedSand':       ('tile', 2048, 4, '#a5583a', .95, 0, ()),
    'Ballast':       ('tile', 2048, 3, '#77736d', .95, 0, ()),
    'RailSteel':     ('tile', 2048, 2, '#6c625a', .4, .9, ()),
    'Glass':         ('tile', 2048, 4, '#b8d4dc', .05, 0, ('alpha',)),
    'NetGlass':      ('atlas', 2048, None, '#b8d4dc', .05, 0, ('alpha',)),
    'Lawn':          ('tile', 2048, 4, '#5f7d3e', .95, 0, ('terrain',)),
    'Props':         ('atlas', 4096, None, '#8a8a8a', .6, 0, ('emissive',)),
    'Screens':       ('atlas', 2048, None, '#20303c', .3, 0, ('emissive',)),
    'Signs':         ('atlas', 2048, None, '#2c5f8a', .5, 0, ('emissive',)),
    'Foliage':       ('atlas', 2048, None, '#476b2e', .9, 0, ('alpha',)),
    'Builds':        ('atlas', 4096, None, '#c9c2b4', .5, .3, ()),
    'Machines':      ('atlas', 4096, None, '#d6a23a', .5, .3, ('emissive',)),
    'Cart':          ('atlas', 2048, None, '#e8e6e0', .4, .1, ()),
    'Dish':          ('atlas', 2048, None, '#d9d9d4', .5, .2, ()),
    'Pad':           ('atlas', 2048, None, '#9c968c', .6, .2, ('emissive',)),
    'PadDecals':     ('atlas', 2048, None, '#3a3632', .8, 0, ('alpha',)),
}

PLACEHOLDER = 64

# Net glass: every triangular pane of the bubbles maps its corners 0, 1, 2 onto these UVs (one pane fills the texture's
# triangle; bars along all three edges, a steel star at each corner, faint glass inside). NET_BAR_UV is a texel on a bar:
# the pane's thin edge faces use it.
NET_UV = ((0.0, 0.0), (1.0, 0.0), (0.5, 1.0))
NET_BAR_UV = (0.5, 0.004)


def mat_id(name):
    return f'PreGameComplex_{name}'


def tex_name(name, which):
    return f'Complex_{name}_{which}'


def maps(name):
    extra = TABLE[name][6]
    return MAPS + (('Emissive',) if 'emissive' in extra else ()) + (('Alpha',) if 'alpha' in extra else ())


def is_tiling(name):
    return TABLE[name][0] == 'tile'


def tile(name):
    return TABLE[name][2]


def terrain(name):
    return 'terrain' in TABLE[name][6]


def blended(name):
    return 'alpha' in TABLE[name][6]


def linear(hexcode):
    c = [int(hexcode[i:i + 2], 16) / 255 for i in (1, 3, 5)]
    return tuple(x / 12.92 if x <= .04045 else ((x + .055) / 1.055) ** 2.4 for x in c)


def srgb(hexcode):
    return tuple(int(hexcode[i:i + 2], 16) / 255 for i in (1, 3, 5))


def write_png(path, size, rgb):
    """A flat size x size RGB PNG (rgb 0..1)."""
    px = bytes(int(max(0, min(1, c)) * 255 + .5) for c in rgb)
    raw = b''.join(b'\x00' + px * size for _ in range(size))

    def chunk(tag, body):
        return struct.pack('>I', len(body)) + tag + body + struct.pack('>I', zlib.crc32(tag + body))

    path.write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', size, size, 8, 2, 0, 0, 0))
                     + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b''))


def placeholder(name, which):
    kind, size, t, colour, rough, metal, extra = TABLE[name]
    if which == 'Diffuse':
        return srgb(colour)
    if which == 'Normal':
        return (.5, .5, 1.)
    if which == 'ORM':
        return (1., rough, metal)
    if which == 'Emissive':
        return (0., 0., 0.)
    return (.35, .35, .35) if name in ('Glass', 'NetGlass') else (1., 1., 1.)       # Alpha


def textures(force=False):
    layout.TEXTURES.mkdir(parents=True, exist_ok=True)
    made = 0
    for name in TABLE:
        for which in maps(name):
            path = layout.TEXTURES / f'{tex_name(name, which)}.png'
            if force or not path.exists():
                write_png(path, PLACEHOLDER, placeholder(name, which))
                made += 1
    print('FLAT', made, 'placeholder textures')


def xml():
    """assets/PreGameComplex_Materials.xml: one Texture per map and one PbrMaterial per material."""
    out = ['<Assets>',
           '  <!-- pre-game launch complex: the shared materials (art/complex/materials.py writes this file).',
           '       Tiling materials are laid out in metres; atlases carry their own UVs. -->']
    for name in TABLE:
        for which in maps(name):
            t = tex_name(name, which)
            out.append(f'  <Texture Id="{mat_id(name)}_{which}" Path="Textures/{t}.png" Category="Vessel" />')
        out.append(f'  <PbrMaterial Id="{mat_id(name)}">')
        tags = {'Diffuse': 'Diffuse', 'Normal': 'Normal', 'ORM': 'AoRoughMetal', 'Emissive': 'Emissive', 'Alpha': 'Alpha'}
        for which in maps(name):
            out.append(f'    <{tags[which]} Ref="{mat_id(name)}_{which}" />')
        out.append('  </PbrMaterial>')
    out.append('</Assets>')
    path = layout.ASSETS / 'PreGameComplex_Materials.xml'
    path.write_text('\n'.join(out) + '\n', encoding='utf-8')
    print('XML', path.name)


if __name__ == '__main__':
    textures('--force' in sys.argv)
    xml()
