"""Surfaces of the rover bodies (picked up by surfaces.py), painted by hard() of surfaces_cores.py."""
from surfaces_cores import hard


def S(**kw):
    return dict(builder=hard, **kw)


BOLT = dict(base='#a6a8ab', alt='#9a9c9f', metal=1., rough=.32, finish='cast', bare='#cfd1d3', edge=.5, dust=.5,
            corner_d=.004)

SURFACES = {
    # ChassisS: gold blanket, carbon deck, bare inserts.
    'ChassisS_Foil': S(base='#d6ad55', alt='#a87a2c', metal=1., rough=.14, rough_var=.12, finish='foil', bare='#e2cd88',
                       edge=.1, dust=.3, up_dust=.2, film=.025, low_dust=.35, low_z=(-.1, -.02), corner_d=.006,
                       crinkle=2.5),
    'ChassisS_Tape': S(base='#b9bbbe', alt='#aeb0b3', metal=1., rough=.32, finish='brushed', brush=1, edge=.1, dust=.5,
                       up_dust=.35, low_dust=.3, low_z=(-.1, .02)),
    'ChassisS_Button': S(base='#e4e1d8', alt='#d8d4c9', metal=0., rough=.55, finish='plastic', edge=.0, dust=.45),
    'ChassisS_Deck': S(base='#2b2c2e', alt='#333436', metal=.1, rough=.42, finish='cast', bare='#5a5c5f', bare_metal=.3,
                       edge=.35, dust=.35, up_dust=.22, film=.04),
    'ChassisS_Edge': S(base='#8f9194', alt='#85878a', metal=1., rough=.38, finish='anodised', brush=2, edge=.5, dust=.5),
    'ChassisS_Insert': S(base='#c3c5c8', alt='#b9bbbe', metal=1., rough=.28, finish='brushed', edge=.2, dust=.4),
    'ChassisS_Hole': S(base='#151617', alt='#1b1c1d', metal=.6, rough=.6, finish='cast', edge=.0, dust=.6),
    'ChassisS_Bracket': S(base='#8c8780', alt='#958f86', metal=.9, rough=.36, finish='cast', bare='#bdb8b0', edge=.45,
                          dust=.5, up_dust=.35),
    'ChassisS_Bolt': S(**BOLT),
    'ChassisS_Harness': S(base='#d6d0c1', alt='#c7bfad', metal=0., rough=.6, finish='plastic', edge=.0, dust=.5,
                          up_dust=.4),
    'ChassisS_Clamp': S(base='#6d6f72', alt='#76787b', metal=.8, rough=.4, finish='cast', edge=.4, dust=.5),
    'ChassisS_Belly': S(base='#a9abae', alt='#9fa1a4', metal=1., rough=.42, finish='brushed', brush=1, edge=.3, dust=.6,
                        streaks=.3),
    'ChassisS_Radiator': S(base='#e9e7e1', alt='#dfdcd4', metal=0., rough=.4, finish='paint', edge=.2, dust=.45,
                           streaks=.25),
    'ChassisS_Connector': S(base='#5b583c', alt='#66623f', metal=.75, rough=.45, finish='cast', bare='#a7a9ab', edge=.6,
                            dust=.45),
}
