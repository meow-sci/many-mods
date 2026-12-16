"""Surfaces of the camera mast (picked up by surfaces.py: SURFACES keyed '<Set>_<Surface>'), painted with the motors'
builder: white painted tube and head, bare aluminium flanges and foot, black anodised actuators and lens barrels, dark
coated glass, amber harness, a gold calibration chip.
"""
from surfaces_motors import AMBER_WRAP, BARE_AL, BLACK_ANODISED, OLIVE_CAD, STEEL_BOLT, TIE, WHITE_PAINT, build

GLASS = dict(base='#0b0d12', alt='#10131a', metal=0., rough=.06, rough_var=.02, edge=0., dust=.25, film=.03, under='none',
             round=.0004, wear=.25)
GOLD = dict(BLACK_ANODISED, base='#a8822f', alt='#9a7529', metal=1., rough=.3, edge=.1, under='none')

SURFACES = {f'Mast_{k}': dict(v, builder=build) for k, v in {
    'White': WHITE_PAINT, 'Machined': dict(BARE_AL, machining='brushed'), 'Black': BLACK_ANODISED, 'Glass': GLASS,
    'Bolt': STEEL_BOLT, 'Amber': AMBER_WRAP, 'Tie': TIE, 'Olive': OLIVE_CAD, 'Gold': GOLD}.items()}
