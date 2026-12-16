"""Surfaces of the corner suspensions (picked up by surfaces.py: SURFACES keyed '<Set>_<Surface>'), painted with the
motors' builder. CornerL after the Lunar Roving Vehicle: off-white painted aluminium tubes, bare aluminium bracket and
fittings, a gold anodised damper. CornerXL after desert race trucks: gunmetal powder-coated chromoly arms and bracket,
a blue anodised coil-over with its reservoir, black springs.
"""
from surfaces_motors import (AMBER_WRAP, BARE_AL, BLACK_ANODISED, CAST_AL, RUBBER, STEEL_BOLT, TIE, WHITE_PAINT, build)

WELD = dict(CAST_AL, base='#9a9890', alt='#8a857a', rough=.48, rough_var=.15, edge=.2, dust=.45, film=.06, under='none')
CHROME = dict(base='#cdd0d3', alt='#c3c6c9', metal=1., rough=.12, rough_var=.04, edge=0., dust=.2, film=.02,
              under='none', round=.0008, wear=.5)
GOLD = dict(BLACK_ANODISED, base='#9c7a35', alt='#8f6e2e', metal=.8, rough=.33, edge=.4)
BLUE = dict(BLACK_ANODISED, base='#1f3f7a', alt='#24468a', metal=.6, rough=.33, edge=.45)
POWDER = dict(WHITE_PAINT, base='#45494e', alt='#4d5157', metal=.15, rough=.55, chips=.45, edge=.35, dust=.45,
              under='steel')
OFF_WHITE = dict(WHITE_PAINT, base='#bab8b0', alt='#b1aea5', rough=.6)
BRUSHED_AL = dict(BARE_AL, machining='brushed')
SPRING_BLACK = dict(POWDER, base='#26272a', alt='#2c2d30', rough=.42, chips=.25, edge=.3)
SPRING_STEEL = dict(STEEL_BOLT, base='#76787b', alt='#7e8083', rough=.38, edge=.3, dust=.3)

LOOKS = {
    'CornerL': {'Plate': BRUSHED_AL, 'Machined': BRUSHED_AL, 'Tube': OFF_WHITE, 'Paint': OFF_WHITE, 'Gold': GOLD,
                'Black': BLACK_ANODISED, 'Chrome': CHROME, 'Spring': SPRING_STEEL, 'Rubber': RUBBER,
                'Bolt': STEEL_BOLT, 'Weld': WELD, 'Amber': AMBER_WRAP, 'Tie': TIE, 'Blue': BLUE},
    'CornerXL': {'Plate': BRUSHED_AL, 'Machined': BRUSHED_AL, 'Tube': POWDER, 'Paint': POWDER, 'Gold': GOLD,
                 'Black': BLACK_ANODISED, 'Chrome': CHROME, 'Spring': SPRING_BLACK, 'Rubber': RUBBER,
                 'Bolt': STEEL_BOLT, 'Weld': dict(WELD, base='#4a4c50', alt='#565049'), 'Amber': AMBER_WRAP,
                 'Tie': TIE, 'Blue': BLUE},
}

SURFACES = {f'{s}_{k}': dict(v, builder=build) for s, looks in LOOKS.items() for k, v in looks.items()}
