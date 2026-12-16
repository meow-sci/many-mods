"""Surfaces of the rover bodies (picked up by surfaces.py), painted by hard() of surfaces_cores.py."""
from surfaces_cores import hard


def S(**kw):
    return dict(builder=hard, **kw)


BOLT = dict(base='#acaeb1', alt='#a0a2a5', metal=1., rough=.32, finish='cast', bare='#cfd1d3', edge=.5, dust=.5,
            corner_d=.004)

WHITE = dict(base='#bebcb6', alt='#b2afa7', metal=0., rough=.55, rough_var=.09, finish='paint', edge=.5, chips=.3,
             dust=.55, up_dust=.3, film=.06, streaks=.55, low_dust=.45, low_z=(-.21, -.08))

FRAME_L = dict(base='#5d6b78', alt='#54606c', metal=.15, rough=.55, rough_var=.08, finish='paint', bare='#c9ccd0',
               edge=.55, chips=.35, dust=.5, up_dust=.4, film=.06, streaks=.3, low_dust=.35, low_z=(-.08, .0))

TUBE = dict(base='#3d4248', alt='#353a3f', metal=.25, rough=.5, rough_var=.1, finish='cast', bare='#7e7a73',
            bare_metal=.85, bare_rough=.45, edge=.55, chips=.45, dust=.6, up_dust=.55, film=.08, streaks=.3,
            low_dust=.55, low_z=(-.175, .1))

SURFACES = {
    # ChassisS: gold blanket, carbon deck, bare inserts.
    'ChassisS_Foil': S(base='#dcab47', alt='#b07c26', metal=1., rough=.14, rough_var=.12, finish='foil', bare='#e2cd88',
                       edge=.1, dust=.3, up_dust=.2, film=.025, low_dust=.35, low_z=(-.1, -.02), corner_d=.006,
                       crinkle=2.5, wear=.5),
    'ChassisS_Tape': S(base='#c9ccd0', alt='#bec1c5', metal=1., rough=.32, finish='brushed', brush=1, edge=.1, dust=.5,
                       up_dust=.35, low_dust=.3, low_z=(-.1, .02)),
    'ChassisS_Button': S(base='#c3c0b7', alt='#bab6ab', metal=0., rough=.55, finish='plastic', edge=.0, dust=.45),
    'ChassisS_Deck': S(base='#2b2c2e', alt='#333436', metal=.1, rough=.42, finish='cast', bare='#5a5c5f', bare_metal=.3,
                       edge=.35, dust=.35, up_dust=.22, film=.04),
    'ChassisS_Edge': S(base='#8f9194', alt='#85878a', metal=1., rough=.38, finish='anodised', brush=2, edge=.5, dust=.5),
    'ChassisS_Insert': S(base='#cdd0d4', alt='#c3c6ca', metal=1., rough=.28, finish='brushed', edge=.2, dust=.4),
    'ChassisS_Hole': S(base='#151617', alt='#1b1c1d', metal=.6, rough=.6, finish='cast', edge=.0, dust=.6),
    'ChassisS_Bracket': S(base='#8c8780', alt='#958f86', metal=.9, rough=.36, finish='cast', bare='#bdb8b0', edge=.45,
                          dust=.5, up_dust=.35),
    'ChassisS_Bolt': S(**BOLT),
    'ChassisS_Harness': S(base='#bdb7a8', alt='#b2aa98', metal=0., rough=.6, finish='plastic', edge=.0, dust=.5,
                          up_dust=.4),
    'ChassisS_Clamp': S(base='#6d6f72', alt='#76787b', metal=.8, rough=.4, finish='cast', edge=.4, dust=.5),
    'ChassisS_Belly': S(base='#a9abae', alt='#9fa1a4', metal=1., rough=.42, finish='brushed', brush=1, edge=.3, dust=.6,
                        streaks=.3),
    'ChassisS_Radiator': S(base='#c2c0ba', alt='#bab7b0', metal=0., rough=.4, finish='paint', edge=.2, dust=.45,
                           streaks=.25),
    'ChassisS_Connector': S(base='#5b583c', alt='#66623f', metal=.75, rough=.45, finish='cast', bare='#a7a9ab', edge=.6,
                            dust=.45),

    # ChassisM: white thermal paint over aluminium panels, bare machined pads, amber harnesses.
    'ChassisM_Panel': S(**WHITE),
    'ChassisM_Splice': S(**dict(WHITE, edge=.6, chips=.3)),
    'ChassisM_Angle': S(**dict(WHITE, base='#bab8b1', edge=.7, chips=.35)),
    'ChassisM_Deck': S(**dict(WHITE, base='#b4b3ae', alt='#aaa8a2', rough=.6, streaks=0., up_dust=.42, film=.08)),
    'ChassisM_Insert': S(base='#cdd0d4', alt='#c3c6ca', metal=1., rough=.28, finish='brushed', edge=.2, dust=.45),
    'ChassisM_Hole': S(base='#151617', alt='#1b1c1d', metal=.6, rough=.6, finish='cast', edge=.0, dust=.6),
    'ChassisM_Pad': S(base='#c7cace', alt='#bcbfc3', metal=1., rough=.3, finish='brushed', brush=0, edge=.35, dust=.45,
                      up_dust=.3),
    'ChassisM_Bolt': S(**BOLT),
    'ChassisM_Rivet': S(**dict(WHITE, edge=.8, corner_d=.003, streaks=0.)),
    'ChassisM_Harness': S(base='#c08a3a', alt='#a8742c', metal=.35, rough=.38, finish='foil', crinkle=.6, wear=.6, edge=.0,
                          dust=.45, up_dust=.35),
    'ChassisM_Clamp': S(base='#6d6f72', alt='#76787b', metal=.8, rough=.4, finish='cast', edge=.4, dust=.5),
    'ChassisM_Connector': S(base='#5b583c', alt='#66623f', metal=.75, rough=.45, finish='cast', bare='#a7a9ab', edge=.6,
                            dust=.45),
    'ChassisM_Handle': S(base='#c7cace', alt='#bcbfc3', metal=1., rough=.3, finish='brushed', brush=1, edge=.35, dust=.35),
    'ChassisM_Frame': S(base='#9a9c9f', alt='#8f9194', metal=1., rough=.4, finish='anodised', brush=1, edge=.45, dust=.5),
    'ChassisM_Louvre': S(base='#3a3c3f', alt='#34363a', metal=.6, rough=.45, finish='anodised', brush=1, edge=.5,
                         dust=.6, up_dust=.6),
    'ChassisM_Belly': S(base='#a9abae', alt='#9fa1a4', metal=1., rough=.42, finish='brushed', brush=1, edge=.3, dust=.6,
                        streaks=.3),
    'ChassisM_Diff': S(base='#2f3135', alt='#383a3e', metal=.4, rough=.45, finish='anodised', brush=1, bare='#b9bbbe',
                       edge=.5, chips=.2, dust=.45, up_dust=.4),
    'ChassisM_Radiator': S(base='#c4c2bc', alt='#bcb9b2', metal=0., rough=.35, finish='paint', edge=.25, dust=.4,
                           streaks=.3),
    'ChassisM_Pipe': S(base='#cbced2', alt='#c0c3c7', metal=1., rough=.25, finish='brushed', brush=1, edge=.2, dust=.4),

    # ChassisL: grey-blue painted aluminium frame, bare beaded floors.
    'ChassisL_Frame': S(**FRAME_L),
    'ChassisL_Gusset': S(**dict(FRAME_L, edge=.6)),
    'ChassisL_Plate': S(base='#a9acaf', alt='#9ea1a4', metal=1., rough=.36, finish='brushed', brush=2, edge=.35, dust=.5,
                        up_dust=.35, low_dust=.35, low_z=(-.08, .02)),
    'ChassisL_Floor': S(base='#c9c9c6', alt='#b9b8b3', metal=.85, rough=.5, rough_var=.1, finish='brushed', brush=0,
                        edge=.3, dust=.55, up_dust=.5, film=.07),
    'ChassisL_Tread': S(base='#8e9093', alt='#86888b', metal=1., rough=.45, finish='cast', edge=.6, dust=.5, up_dust=.4),
    'ChassisL_Bay': S(base='#a3a5a8', alt='#999b9e', metal=1., rough=.45, finish='brushed', brush=1, edge=.3, dust=.6,
                      up_dust=.55),
    'ChassisL_Bumper': S(base='#232425', alt='#2a2b2c', metal=0., rough=.8, finish='rubber', edge=.0, dust=.5),
    'ChassisL_Bolt': S(**BOLT),
    'ChassisL_Rivet': S(base='#b9bbbd', alt='#adafb1', metal=1., rough=.35, finish='cast', edge=.5, dust=.5,
                        corner_d=.003),
    'ChassisL_Hinge': S(base='#8d8f92', alt='#85878a', metal=1., rough=.35, finish='cast', bare='#c9cbcd', edge=.55,
                        dust=.5),
    'ChassisL_Cable': S(base='#c1bdb2', alt='#b7b1a3', metal=0., rough=.55, finish='plastic', edge=.0, dust=.5,
                        up_dust=.4),
    'ChassisL_Clamp': S(base='#6d6f72', alt='#76787b', metal=.8, rough=.4, finish='cast', edge=.4, dust=.5),
    'ChassisL_Connector': S(base='#5b583c', alt='#66623f', metal=.75, rough=.45, finish='cast', bare='#a7a9ab', edge=.6,
                            dust=.45),
    'ChassisL_Hole': S(base='#151617', alt='#1b1c1d', metal=.6, rough=.6, finish='cast', edge=.0, dust=.6),
    'ChassisL_Fitting': S(base='#9a9c9f', alt='#909295', metal=1., rough=.33, finish='anodised', brush=0, edge=.5,
                          dust=.5),

    # ChassisDune: satin powder-coated chromoly, bare aluminium floor and skid plate, a desert-tan hood.
    'ChassisDune_Tube': S(**TUBE),
    'ChassisDune_Weld': S(**dict(TUBE, finish='cast', edge=.7, chips=.5, corner_d=.004)),
    'ChassisDune_Gusset': S(**dict(TUBE, edge=.65)),
    'ChassisDune_Plate': S(**dict(TUBE, base='#33373c', edge=.6, chips=.45)),
    'ChassisDune_Floor': S(base='#b3b4b3', alt='#a4a4a2', metal=.9, rough=.5, rough_var=.12, finish='brushed', brush=1,
                           edge=.35, dust=.65, up_dust=.6, film=.1, streaks=.2),
    'ChassisDune_Skid': S(base='#a7a8a8', alt='#98999a', metal=1., rough=.45, rough_var=.15, finish='brushed', brush=1,
                          edge=.6, chips=.6, dust=.65, up_dust=.3, streaks=.4, low_dust=.6, low_z=(-.18, -.1)),
    'ChassisDune_Hood': S(base='#a3916c', alt='#8f7f5c', metal=.1, rough=.62, rough_var=.08, finish='paint', bare='#55585c',
                          bare_metal=.6, edge=.55, chips=.4, dust=.6, up_dust=.45, film=.08, streaks=.4),
    'ChassisDune_Fastener': S(base='#9fa1a3', alt='#939597', metal=1., rough=.35, finish='cast', edge=.4, dust=.55),
    'ChassisDune_Bolt': S(**BOLT),
    'ChassisDune_Rivet': S(base='#b9bbbd', alt='#adafb1', metal=1., rough=.4, finish='cast', edge=.5, dust=.6,
                           corner_d=.003),
    'ChassisDune_Lamp': S(base='#1c1d1f', alt='#232426', metal=.3, rough=.45, finish='cast', bare='#6b6e72', edge=.5,
                          chips=.3, dust=.55, up_dust=.4),
    'ChassisDune_Reflector': S(base='#d6d8da', alt='#cacccf', metal=1., rough=.12, finish='brushed', edge=.0, dust=.25, wear=.4),
    'ChassisDune_Lens': S(base='#d9dcdc', alt='#cfd2d2', metal=.2, rough=.08, finish='plastic', edge=.0, dust=.35,
                          up_dust=.2, film=.08, wear=.4),
    'ChassisDune_Strap': S(base='#2c3a2a', alt='#334230', metal=0., rough=.85, finish='rubber', edge=.0, dust=.6,
                           up_dust=.5),
    'ChassisDune_Tab': S(**dict(TUBE, base='#3a3e44', edge=.6)),
}
