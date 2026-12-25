"""Layout of the three tiling texture sheets, shared by the texture painter (textures.py) and the UV mapping of the
model (../tools/blender_drum.py). Each sheet is SIZE pixels square: U repeats along the image, V is cut into bands with a
gutter on both sides so that mipmaps do not bleed between neighbours. Lengths are metres in the world.
"""
SIZE = 2048
GUTTER = 5
HALF_FACET = 4.888                 # half of one floor facet: 224 m * tan(1.25 degrees)

# sheet -> (metres per U repeat, [(band, metres high)])
SHEETS = {
    'Floor': (20.0, [('green', HALF_FACET), ('tan', HALF_FACET), ('deck', HALF_FACET), ('road', HALF_FACET)]),
    # The farmland on the three strips between the land: five crops and the irrigation channel between fields.
    'Farm': (20.0, [('wheat', HALF_FACET), ('greens', HALF_FACET), ('maize', HALF_FACET), ('lavender', HALF_FACET),
                    ('soil', HALF_FACET), ('ditch', HALF_FACET)]),
    'Hull': (20.0, [('light', 5.0), ('dark', 5.0), ('window', 5.0), ('rib', 2.5), ('longeron', 2.5)]),
    'Structure': (16.0, [('plate', 4.0), ('decal', 4.0), ('hazard', 1.0), ('truss', 2.0), ('tread', 2.0), ('accent', 1.0),
                         ('ports', 2.0), ('lamps', 0.8), ('cable', 1.0), ('lens', 1.0), ('digits', 1.0), ('sign', 1.4)]),
}
CROPS = ['wheat', 'greens', 'maize', 'lavender', 'soil']
# One lit colour each, tiny, no bands: (paint, glow). The game's glow is white, so the colour of the lamp that slides with a counterweight
# is its paint's and its glow stays weak. A lit lamp of the row along a tube does not glow at all: it is bright red paint, and the mod's code puts a small red light over it.
# The pieces of the light bar on the spine are warm white and glow fully.
FLAT_SHEETS = {'Lamp': ('#ff6a00', .26), 'TubeLight': ('#ff1408', 0.), 'Strip': ('#fff0d2', 1.)}
LIGHT_SHEET = 'RoadLight'           # one lit road light, 128 px: the frame and the glowing pane
TUBE_LAMPS_PER_TILE = 8             # the 'lamps' band has this many lenses along its 16 m; the model maps one spacing onto each
DIGITS = 8                          # the 'digits' band: number plates 1 to 8, each 1 m wide and 2 m high, lying on their sides along the band
# (No longer on the model: the cabins' plates carry number and end now, on the Labels sheet below. The band stays, or every other one moves.)
# The 'sign' band: the cabins' warning sign USE GRAB HANDLES fills its first SIGN_U metres over the band's whole height (stretched: on the
# wall it is SIGN metres wide and high, upright as painted); the rest is matt black plate for the insides of the floodlights' shades.
SIGN = (1.9, 0.6)
SIGN_U = 8.0
DECALS = ['pad', 'hatch', 'vent', 'equipment']      # four 4 m squares along the 'decal' band


def rows(sheet):
    """band -> (first content row, last content row, metres high); row 0 is the top of the image."""
    _, bands = SHEETS[sheet]
    free = SIZE - 2 * GUTTER * len(bands)
    total = sum(h for _, h in bands)
    out, y = {}, 0.0
    for name, height in bands:
        size = free * height / total
        out[name] = (y + GUTTER, y + GUTTER + size, height)
        y += size + 2 * GUTTER
    return out


def uv(sheet, band, u_m, v_m):
    """Metres along and across a band -> Blender UV (V up). v_m = 0 is the band's top row."""
    first, last, height = rows(sheet)[band]
    return u_m / SHEETS[sheet][0], 1 - (first + (last - first) * v_m / height) / SIZE


# ---- the names: one small sheet of cells, not tiling ----
# Each cell is one plate, painted upright (its top at the top of the image) with a gutter inside its border. LABEL_METRES is the size a
# plate is painted for; the model stretches the ends' letters: 36 m square on the boards, tall and narrow on the spokes' inner faces,
# larger still on the hull.
LABELS = 'Labels'
LABEL_SIZE = 2048
ENDS = 'AB'
LABEL_METRES = {'end': (26.0, 26.0), 'sled': (3.6, 1.8), 'cabin': (1.1, 2.2)}
SLEDS_PER_END, CABINS_PER_END = 4, 8


def label_names():
    """Every plate: (name, kind). 'A'; 'SLED 2B'; '7A'."""
    return ([(e, 'end') for e in ENDS] + [(f'SLED {i}{e}', 'sled') for e in ENDS for i in range(1, SLEDS_PER_END + 1)]
            + [(f'{i}{e}', 'cabin') for e in ENDS for i in range(1, CABINS_PER_END + 1)])


def label_cell(name):
    """(left, top, wide, high) of a plate's cell in pixels: the two letters over the top half, then two rows of sleds' plates (end A's
    above end B's), then two rows of the cabins'."""
    end = ENDS.index(name[-1])
    if len(name) == 1:
        return 1024 * end, 0, 1024, 1024
    if name.startswith('SLED '):
        return 512 * (int(name[5]) - 1), 1024 + 256 * end, 512, 256
    return 256 * (int(name[0]) - 1), 1536 + 256 * end, 256, 256


def label_uv(name, across, down):
    """A place on a plate, 0..1 from its left and from its top -> Blender UV (V up)."""
    left, top, wide, high = label_cell(name)
    return ((left + GUTTER + (wide - 2 * GUTTER) * across) / LABEL_SIZE, 1 - (top + GUTTER + (high - 2 * GUTTER) * down) / LABEL_SIZE)
