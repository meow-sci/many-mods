"""Module admin, Mission Control: everything inside the largest bubble except its shell.

Ground floor: the atrium (terrazzo with an inlaid emblem, the grand reception desk, lounge, coffee bar, planting beds, a
probe in the crown, a capsule on a plinth, signs, the countdown board) and the offices at the back under the second
floor (cube farm, glass meeting rooms, kitchenette, printers). On the left the sweeping stair. Up high the second
floor, floating on white arched steel ribs: Mission Control's two curved tiers of consoles and the viewing tier, all
facing the pad over the atrium, screen banks either side, and the gallery arm to the clear glass of the VAB.

Files: admin_common (frame and helpers), admin_props (the office props of kit.PROPS), admin_structure (deck, ribs,
balustrades, stair), admin_mc (the control room), admin_atrium, admin_offices; admin_preview.py and admin_rays.py judge.
Frame A: u toward the pad (axis), v to its left; azimuths from u, counter-clockwise."""
import kit
from kit import Module

M = Module('admin')

import admin_common as C  # noqa: E402
import admin_props  # noqa: E402
import admin_structure  # noqa: E402
import admin_mc  # noqa: E402
import admin_atrium  # noqa: E402
import admin_offices  # noqa: E402
import admin_garden  # noqa: E402

M.slab('Floor', kit.layout.floor_outline('admin'), C.F0, .75, 'Terrazzo')
admin_props.build(M)
admin_structure.build(M)
admin_mc.build(M)
admin_atrium.build(M)
admin_offices.build(M)
admin_garden.build(M)

M.visit('reception', 'Reception', C.site(C.RC['u'] + C.RC['radius'] + 2.0, 0, C.F0), C.YAW + 180)
M.visit('mission-control', 'Mission Control', C.site(C.MZ['frontU'] - 1.0, 0.0, C.Z), C.YAW)
