"""The named surfaces bake.py paints into module atlases (Builds, Machines, Cart, Dish, Pad ...). Plain Python: kit.py
checks names against it, bake.py turns each into Cycles nodes.

A face gets a surface in a module: `with s.surface('YellowPaint'): s.box(...)` (kit.py). Faces of a baked piece without
one get 'Default'. Every surface is a base colour with a second tone in broad mottling, then, from the real shape (Cycles
ambient occlusion and bevel): grime in crevices, worn edges down to `edge_colour`, rust blooms, rain streaks on vertical
faces; optional patterns (plate seams, tread plate, perforation, ribs, hazard bands, weave, solar cells) and stencilled
text. Coordinates are the object's (site metres), so the pattern sizes are real.

Keys (D holds the defaults): base, alt (second tone, default base), grime (dirt colour), rough, rough_var, metal,
mottle (0..1 tone variation), streak (rain streaks on walls), crevice (dirt in corners), edge (wear on convex edges),
edge_colour, rust (rust blooms), bump (m), scale (bump/noise frequency per m), emit (0..1 glow of the base colour; 'night'
glows only after dusk), alpha (0..1, atlases with an Alpha map), pattern (None, 'plates', 'tread', 'perforated', 'ribs',
'hazard', 'weave', 'cells', 'slots', 'crinkle': creased foil, every facet tilted its own way), pattern_size (m), stencil (a text drawn in a sparse grid, e.g. 'NO STEP'),
stencil_colour, stencil_size (letter height, m), low (0..1 dust along the lower edge, rising to low_height m above the
object's z = 0, the ground for props), scuff (0..1 handling marks in the roughness: smudges, polish on faces that look up),
wear (light everyday wear, default 1: smudges, fine scratches, edge chips, dust on top, on steel faint rust runs and oil;
0.3 for flight hardware and clean-room white, 0 for living or burnt things; raise it in a module for hard-used kit).
"""

D = dict(base='#8a8a8a', alt=None, grime='#4f4a42', rough=.55, rough_var=.08, metal=0., mottle=.3, streak=.25, crevice=.45,
         edge=0., edge_colour='#c4c4c0', rust=0., bump=.0015, scale=3.0, emit=0., alpha=1., pattern=None, pattern_size=1.0,
         stencil=None, stencil_colour='#1c1c1c', stencil_size=.12, wear=1.)

BARE = '#a9abad'        # steel under paint
SURFACES = {
    'Default':        dict(),
    # paints on steel
    'YellowPaint':    dict(base='#c9a227', alt='#bb9420', rough=.5, edge=.35, edge_colour=BARE, rust=.12, mottle=.35),
    'WhitePaint':     dict(base='#cfcfca', alt='#c3c2bc', grime='#6d665b', rough=.45, edge=.2, edge_colour=BARE, rust=.06),
    'GreyPaint':      dict(base='#7c8186', alt='#71767b', rough=.5, edge=.3, edge_colour=BARE, rust=.1),
    'BluePaint':      dict(base='#27466e', alt='#22405f', rough=.45, edge=.3, edge_colour=BARE, rust=.08),
    'RedPaint':       dict(base='#9b2222', alt='#8a1f20', rough=.45, edge=.3, edge_colour=BARE, rust=.08),
    'GreenPaint':     dict(base='#3e5f45', alt='#36533c', rough=.5, edge=.3, edge_colour=BARE, rust=.1),
    'OrangePaint':    dict(base='#c8571e', alt='#b44d1a', rough=.5, edge=.3, edge_colour=BARE, rust=.08),
    'BlackPaint':     dict(base='#232426', alt='#2b2c2e', grime='#6b655b', rough=.55, edge=.35, edge_colour=BARE, rust=.06),
    'HazardPaint':    dict(base='#c9a227', alt='#bb9420', rough=.5, edge=.35, edge_colour=BARE, pattern='hazard', pattern_size=.25),
    'StencilYellow':  dict(base='#c9a227', alt='#bb9420', rough=.5, edge=.3, edge_colour=BARE, stencil='MSC  480V', stencil_size=.08),
    'StencilWhite':   dict(base='#cfcfca', alt='#c3c2bc', rough=.45, edge=.15, edge_colour=BARE, stencil='MEOW SPACE CENTER',
                           stencil_colour='#25313f', stencil_size=.25),
    'StencilGrey':    dict(base='#7c8186', alt='#71767b', rough=.5, edge=.3, edge_colour=BARE, stencil='NO STEP',
                           stencil_colour='#d9d2b8', stencil_size=.06),
    # metals
    'Galvanised':     dict(base='#9ea2a3', alt='#8c9192', grime='#5b5852', rough=.5, metal=.85, mottle=.7, rust=.05, scale=8),
    'Stainless':      dict(base='#b4b6b8', alt='#a7a9ab', rough=.28, rough_var=.12, metal=1., mottle=.3, streak=.1, crevice=.3),
    'BareSteel':      dict(base='#8f9194', alt='#7f8184', rough=.38, metal=1., mottle=.4, rust=.15, crevice=.5),
    'RustySteel':     dict(base='#6d4a33', alt='#5a3a26', grime='#3b2a1e', rough=.85, metal=.3, mottle=.8, rust=.7, bump=.003, scale=6),
    'DeflectorPlate': dict(base='#57514a', alt='#4b4640', grime='#2e2924', rough=.62, metal=.5, mottle=.6, rust=.45, crevice=.6, edge=.25,
                           edge_colour='#8c8882', bump=.002, scale=5, streak=.35),     # flame deflector: mill scale, rust
    'BurntSteel':     dict(base='#2c2927', alt='#3a3640', grime='#131110', rough=.7, metal=.4, mottle=.85, rust=.08, crevice=.6,
                           bump=.002, scale=4),                                         # heat-tinted, sooted by the flame
    'CastIron':       dict(base='#3e3f41', alt='#353638', rough=.75, metal=.7, mottle=.5, rust=.3, bump=.002, scale=20),
    'Aluminium':      dict(base='#b9bcbf', alt='#adb0b3', rough=.35, metal=1., mottle=.3, streak=.1, crevice=.35),
    'Chrome':         dict(base='#d6d8da', rough=.08, rough_var=.03, metal=1., mottle=.1, streak=.05, crevice=.2),
    'Copper':         dict(base='#b06c45', alt='#8f5a3c', rough=.35, metal=1., mottle=.5, crevice=.5),
    'Brass':          dict(base='#b59a5a', alt='#a68a4c', rough=.35, metal=1., mottle=.4, crevice=.5),
    'TreadPlate':     dict(base='#9a9d9f', alt='#8a8d8f', rough=.45, metal=.9, mottle=.5, edge=.0, pattern='tread', pattern_size=.03),
    'Perforated':     dict(base='#7c8186', alt='#71767b', rough=.5, metal=.4, pattern='perforated', pattern_size=.02),
    'Grille':         dict(base='#3a3c3e', alt='#323436', rough=.5, metal=.5, pattern='slots', pattern_size=.03),
    'PanelPlates':    dict(base='#cfcfca', alt='#c1c0ba', rough=.45, edge=.15, edge_colour=BARE, pattern='plates', pattern_size=1.2),
    # non-metals
    'RubberBlack':    dict(base='#202022', alt='#29292b', grime='#33312f', rough=.85, mottle=.25, crevice=.25, streak=.05),   # grey dust, not mud
    'RubberHose':     dict(base='#1d1d1f', alt='#252527', grime='#2e2d2b', rough=.8, crevice=.2, streak=.04, mottle=.15, pattern='ribs', pattern_size=.015),
    'PlasticWhite':   dict(base='#d4d3cf', alt='#cbcac5', rough=.4, mottle=.15, crevice=.3, streak=.05),
    'PlasticBlack':   dict(base='#1f2022', alt='#25262a', rough=.45, mottle=.2, crevice=.25, streak=.05),
    'PlasticGrey':    dict(base='#8b8e91', alt='#808386', rough=.45, mottle=.2, crevice=.3, streak=.05),
    'Concrete':       dict(base='#9a968e', alt='#8a867e', rough=.9, mottle=.6, streak=.45, crevice=.5, bump=.003, scale=14),
    'Wood':           dict(base='#9a7048', alt='#7f5a38', grime='#4a3a2a', rough=.7, mottle=.7, scale=1.5, pattern='grain'),
    'Canvas':         dict(base='#7d7a62', alt='#6f6c56', rough=.95, mottle=.5, pattern='weave', pattern_size=.004, bump=.0008),
    'FoilGold':       dict(base='#c79a3c', alt='#9a6e22', grime='#5a4a30', rough=.16, rough_var=.12, metal=1., mottle=.8,
                           bump=.0005, scale=9, crevice=.15, streak=0, pattern='crinkle', pattern_size=.05),
    'FoilSilver':     dict(base='#c8cacb', alt='#9ea1a4', rough=.14, rough_var=.12, metal=1., mottle=.8, bump=.0005, scale=9,
                           crevice=.15, streak=0, pattern='crinkle', pattern_size=.05),
    'SolarCells':     dict(base='#1c2a4a', alt='#22325a', rough=.2, metal=.3, mottle=.2, crevice=.1, pattern='cells', pattern_size=.156),
    'CarbonFibre':    dict(base='#1d1e20', alt='#2c2d30', rough=.3, metal=.2, mottle=.1, pattern='weave', pattern_size=.006),
    'Insulation':     dict(base='#d8d4c8', alt='#cdc8ba', grime='#8a8170', rough=.9, mottle=.4, bump=.004, scale=10, streak=.3),
    'CircuitGreen':   dict(base='#2c5a3a', alt='#244c31', rough=.4, mottle=.3, pattern='plates', pattern_size=.05),
    # glass, lights, screens
    'DarkGlass':      dict(base='#1c2328', alt='#232b31', rough=.08, rough_var=.02, mottle=.2, streak=.1, crevice=.1, bump=0),
    'LampLens':       dict(base='#efe8d6', rough=.2, mottle=.1, crevice=.1, streak=0, emit='night'),
    'LampAlways':     dict(base='#f2ecdc', rough=.2, mottle=.1, crevice=.1, streak=0, emit=1.),
    'WarningLight':   dict(base='#d8401c', rough=.25, mottle=.1, crevice=.1, streak=0, emit=1.),
    'ScreenGlow':     dict(base='#2b5a86', alt='#1f4467', rough=.1, mottle=.4, crevice=.05, streak=0, emit=1., pattern='plates',
                           pattern_size=.04),
    # cut-outs (atlases with an Alpha map)
    'Soot':           dict(base='#2a2622', alt='#3a342e', rough=.95, mottle=.8, alpha=.75, crevice=0, streak=0),
    'Paint':          dict(base='#e9e6dc', rough=.6, mottle=.2, alpha=.95, crevice=0, streak=0),
    # appended later (indexes of the ones above stay put)
    'GrowLight':      dict(base='#f4b8e8', rough=.2, mottle=.1, crevice=.1, streak=0, emit=1.),          # pink-white LED bars
    'LeafGreen':      dict(base='#4d7a2e', alt='#6a9a3a', grime='#2e3a1e', rough=.6, mottle=.8, crevice=.6, streak=0, scale=12,
                           bump=.002),
    'Kapton':         dict(base='#b5701c', alt='#9a5a14', grime='#4a3018', rough=.2, rough_var=.1, metal=.2, mottle=.6, bump=.0004,
                           crevice=.15, streak=0, pattern='crinkle', pattern_size=.03),                # amber polyimide tape
    'Basalt':         dict(base='#4a3b33', alt='#6b4c3a', grime='#8a5a3e', rough=.9, mottle=.8, crevice=.7, streak=.2, bump=.006,
                           scale=7),                                                                    # dark vesicular rock, red dust
    # golf carts
    'VinylSeat':      dict(base='#c9b48a', alt='#bca67b', grime='#6a5c46', rough=.5, mottle=.3, crevice=.55, streak=0,
                           pattern='ribs', pattern_size=.07, scuff=.5),                                # tan pleated vinyl
    'CartLivery':     dict(base='#1f4f8f', alt='#1c4782', rough=.4, mottle=.15, crevice=.3, streak=.05,
                           stencil='MEOW SPACE CENTER', stencil_colour='#f1efe8', stencil_size=.045),   # canopy fascia
    'NumberPlate':    dict(base='#e9e6dc', alt='#dedbd0', rough=.4, mottle=.1, crevice=.4, streak=0, edge=.2,
                           stencil='MSC 07', stencil_colour='#1c1c1c', stencil_size=.03),
    # proving grounds: bedded rock with dust on top, a workshop tent's PVC
    'Sandstone':      dict(base='#b28f63', alt='#94734f', grime='#54412f', rough=.92, mottle=.55, crevice=.65, streak=.2,
                           bump=.005, scale=5, pattern='strata', pattern_size=.11, wear=0),
    'Limestone':      dict(base='#bcb19b', alt='#a19682', grime='#5f584b', rough=.9, mottle=.5, crevice=.6, streak=.25,
                           bump=.004, scale=6, pattern='strata', pattern_size=.17, wear=0),
    'TentFabric':     dict(base='#e3e1da', alt='#d6d3cb', grime='#7a7468', rough=.7, mottle=.25, crevice=.35, streak=.4,
                           pattern='weave', pattern_size=.003, bump=.0004),

    # golf carts in use: dust thrown up round the wheel arches and along the sills, handled edges, a scuffed mat, a worn wheel
    'CartBodyWhite':  dict(base='#d4d3cf', alt='#cbcac5', grime='#7a6f5c', rough=.4, mottle=.2, crevice=.35, streak=.08,
                           edge=.15, edge_colour='#a9a7a0', low=.9, low_height=.45, scuff=.35),
    'CartBodyBlue':   dict(base='#27466e', alt='#22405f', grime='#7a6f5c', rough=.42, mottle=.2, crevice=.35, streak=.08,
                           edge=.2, edge_colour='#5b6a7c', low=.9, low_height=.45, scuff=.35),
    'CartBodyOrange': dict(base='#c8571e', alt='#b44d1a', grime='#7a6f5c', rough=.45, mottle=.2, crevice=.35, streak=.08,
                           edge=.2, edge_colour='#d9a27c', low=.9, low_height=.45, scuff=.35),
    'CartMat':        dict(base='#232325', alt='#2d2d2f', grime='#5d5a55', rough=.85, mottle=.45, crevice=.5, streak=0,
                           scuff=.9, low=.3, low_height=.3),
    'WornGrip':       dict(base='#1d1e20', alt='#26272a', grime='#4a4640', rough=.6, mottle=.3, crevice=.2, streak=0,
                           edge=.45, edge_colour='#3b3c3f', scuff=1.),
    # Science Center: test hardware shows use, flight hardware only the faintest handling marks (art.md, Wear)
    'UsedWhitePaint':  dict(base='#cbcbc5', alt='#bdbcb5', grime='#6d665b', rough=.5, mottle=.45, edge=.45, edge_colour='#a9abad',
                            crevice=.6, streak=.3, rust=.08, scuff=.7, low=.5),
    'UsedAluminium':   dict(base='#b3b6b9', alt='#a6a9ac', rough=.4, rough_var=.14, metal=1., mottle=.4, streak=.2, crevice=.55,
                            edge=.2, edge_colour='#d6d8da', scuff=.8, low=.4),
    'UsedGreyPaint':   dict(base='#797e83', alt='#6c7176', rough=.55, edge=.5, edge_colour='#a9abad', rust=.14, crevice=.6,
                            scuff=.6, low=.5),
    'UsedBluePaint':   dict(base='#284569', alt='#213c5a', rough=.5, edge=.5, edge_colour='#a9abad', rust=.1, crevice=.55,
                            scuff=.6, low=.5),
    'UsedYellowPaint': dict(base='#c49d27', alt='#b48f20', rough=.52, edge=.5, edge_colour='#a9abad', rust=.12, mottle=.4,
                            scuff=.5, low=.3),
    'FlightWhite':     dict(base='#d3d3ce', alt='#cacac4', grime='#8a8478', rough=.42, mottle=.2, edge=.05,
                            edge_colour='#bfc1c2', crevice=.2, streak=0, scuff=.15),
    'FlightAluminium': dict(base='#bcbfc2', alt='#b2b5b8', rough=.32, metal=1., mottle=.25, streak=0, crevice=.2, scuff=.15),
    'FlightPlates':    dict(base='#d3d3ce', alt='#c7c6c0', grime='#8a8478', rough=.42, edge=.05, edge_colour='#bfc1c2',
                            crevice=.2, streak=0, scuff=.15, pattern='plates', pattern_size=1.2),
    # grounds: road paint worn by tyres, the flag, render with splash dirt along its foot
    'LinePaint':      dict(base='#e6e4dc', alt='#d2d0c7', grime='#4a4a48', rough=.6, mottle=.6, crevice=.2, streak=0, scuff=.6,
                           bump=.0005, scale=6),
    'FlagMeow':       dict(base='#1f4f8f', alt='#1c4782', rough=.75, mottle=.2, crevice=.1, streak=0, pattern='weave',
                           pattern_size=.004, stencil='MEOW SPACE CENTER', stencil_colour='#f1efe8', stencil_size=.16),
    'RenderWall':     dict(base='#d8d5cc', alt='#ccc8be', grime='#6f6656', rough=.8, mottle=.4, crevice=.45, streak=.35,
                           low=.7, low_height=.35, bump=.001, scale=8),
}
NAMES = list(SURFACES)          # the face layer 'surface' holds NAMES.index(name) + 1 (0: none)


LOW_WEAR = {'FlightWhite': .3, 'FlightAluminium': .3, 'FlightPlates': .3, 'WhitePaint': .5, 'PlasticWhite': .5,
            'ScreenGlow': .3, 'LampAlways': .4, 'WarningLight': .4, 'GrowLight': .4, 'LampLens': .5, 'DarkGlass': .6,
            'LeafGreen': 0, 'Soot': 0, 'Basalt': 0, 'BurntSteel': .5, 'SolarCells': .4, 'FoilGold': .4, 'FoilSilver': .4}
for _k, _v in LOW_WEAR.items():
    if _k in SURFACES:
        SURFACES[_k].setdefault('wear', _v)


def get(name):
    assert name in SURFACES, f'unknown surface {name}: add it to surfaces/library.py'
    p = dict(D, **SURFACES[name])
    p['alt'] = p['alt'] or p['base']
    return p
