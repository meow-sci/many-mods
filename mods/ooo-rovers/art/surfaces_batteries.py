"""Surfaces of the rover batteries (picked up by surfaces.py), painted by surfaces_cores.hard(): white thermal paint
that greys with dust, edges and chips through to aluminium, bare aluminium feet and handles, red and black terminal
boots, an orange high-voltage cable, a yellow and black hazard band, a dark gauge window with green bars."""
from surfaces_cores import hard


def S(**kw):
    return dict(builder=hard, **kw)


PAINT = dict(base='#bbb8b0', alt='#b1aea5', metal=0., rough=.62, rough_var=.06, finish='paint', edge=.4, chips=.25,
             dust=.5, up_dust=.3, film=.05, streaks=.35, low_dust=.35, low_z=(.0, .07))

SURFACES = {
    'Batteries_Case': S(**PAINT),
    'Batteries_Rib': S(**dict(PAINT, edge=.65, corner_d=.006)),
    'Batteries_Lid': S(**dict(PAINT, streaks=0., up_dust=.4)),
    'Batteries_Foot': S(base='#a9abae', alt='#9fa1a4', metal=1., rough=.4, finish='brushed', brush=1, edge=.3, dust=.55,
                        up_dust=.25),
    'Batteries_BootRed': S(base='#a3241c', alt='#951f18', metal=0., rough=.55, finish='rubber', edge=.0, dust=.35,
                           up_dust=.3),
    'Batteries_BootBlack': S(base='#1c1c1d', alt='#222224', metal=0., rough=.6, finish='rubber', edge=.0, dust=.4,
                             up_dust=.35),
    'Batteries_Cable': S(base='#d2601a', alt='#c45716', metal=0., rough=.5, finish='plastic', edge=.0, dust=.35,
                         up_dust=.3),
    'Batteries_Gland': S(base='#2a2b2d', alt='#303133', metal=.1, rough=.5, finish='plastic', edge=.25, dust=.45),
    'Batteries_Handle': S(base='#c7cace', alt='#bcbfc3', metal=1., rough=.3, finish='brushed', brush=1, edge=.35, dust=.3),
    'Batteries_Bolt': S(base='#a6a8ab', alt='#9a9c9f', metal=1., rough=.3, finish='cast', bare='#cfd1d3', edge=.5,
                        dust=.5, corner_d=.004),
    'Batteries_Plate': S(base='#c7cace', alt='#bcbfc3', metal=1., rough=.33, finish='brushed', brush=0, edge=.3, dust=.3),
    'Batteries_Hazard': S(base='#e0b31c', alt='#d6a915', metal=0., rough=.5, finish='paint', stripes='#1d1d1e',
                          stripe_pitch=.02, edge=.4, chips=.3, dust=.4, up_dust=.3),
    'Batteries_Gauge': S(base='#101214', alt='#15181a', metal=0., rough=.08, finish='plastic', edge=.0, dust=.2,
                         up_dust=.2, film=.03, wear=.4),
    'Batteries_Bar': S(base='#3fae49', alt='#3aa444', metal=0., rough=.2, finish='plastic', edge=.0, dust=.1, up_dust=.1, wear=.4),
    'Batteries_Text': S(base='#2a2b2d', alt='#2f3032', metal=0., rough=.5, finish='paint', edge=.2, dust=.3),
    'Batteries_Connector': S(base='#5b583c', alt='#66623f', metal=.75, rough=.45, finish='cast', bare='#a7a9ab', edge=.6,
                             dust=.45),
}
