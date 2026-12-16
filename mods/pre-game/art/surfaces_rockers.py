"""Surfaces of the rocker-bogies (picked up by surfaces.py: SURFACES keyed '<Set>_<Surface>'), painted with the motors'
builder. RockerBogieM as on Curiosity: black-coated titanium tubes worn to the metal on their edges, dark grey cast
pivot hubs, black ribbed actuators, white and amber harnesses. RockerBogieS as on Spirit and Opportunity: bare brushed
titanium tubes and light machined aluminium fittings.
"""
from surfaces_motors import (AMBER_WRAP, BARE_AL, BLACK_ANODISED, CAST_AL, OLIVE_CAD, RUBBER, STEEL_BOLT, TIE, WHITE_PAINT,
                             build)

BLACK_TI = dict(WHITE_PAINT, base='#1c1d1f', alt='#232426', metal=.25, rough=.42, chips=.3, edge=.4, dust=.45, film=.06,
                under='ti')
BARE_TI = dict(BARE_AL, base='#8e8b85', alt='#84817b', metal=1., rough=.36, machining='brushed', edge=.12, under='ti')
DARK_CAST = dict(CAST_AL, base='#46484b', alt='#3e4043', metal=.75, rough=.5)
WELD_TI = dict(CAST_AL, base='#857462', alt='#6f6a73', rough=.45, rough_var=.15, edge=.15, dust=.45, under='none')
BRUSHED_AL = dict(BARE_AL, machining='brushed')
WHITE_WRAP = dict(WHITE_PAINT, base='#dcdad2', alt='#d0cdc4', rough=.72, chips=0., edge=0., under='none', round=.0012)

COMMON = {'Machined': BRUSHED_AL, 'Black': BLACK_ANODISED, 'Bolt': STEEL_BOLT, 'Weld': WELD_TI, 'Amber': AMBER_WRAP,
          'White': WHITE_WRAP, 'Tie': TIE, 'Olive': OLIVE_CAD, 'Rubber': RUBBER}
LOOKS = {
    'RockerBogieM': dict(COMMON, Tube=BLACK_TI, Cast=DARK_CAST),
    'RockerBogieS': dict(COMMON, Tube=BARE_TI, Cast=dict(CAST_AL, base='#9c9ea1', alt='#929497')),
}

SURFACES = {f'{s}_{k}': dict(v, builder=build) for s, looks in LOOKS.items() for k, v in looks.items()}
