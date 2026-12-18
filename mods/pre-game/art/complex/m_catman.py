"""Small maker's plates on approved equipment. One shared prop and one moving-platform mesh.

The panel locations are defined in the equipment's own frames; existing prop positions come from the
ground, admin and proving scene fragments. No base mesh, collider or light is replaced.
"""
import json
import math

from kit import Module, layout as lay, L
from interior_panels import panel
from railway_kit import Local
from admin_common import local_pt, local_vec, site as admin_site, YAW as ADMIN_YAW
from crew_geo import ROOT
from crew_training import CF, PIT_Z
from science_kit import site as science_site, S
from proving_track import lines, START, gz
import proving_terrain as PT

M = Module('catman')
CELL = 'CatmanBadge'
RATIO = 3.1
views = {}


def angle(normal):
    return math.degrees(math.atan2(normal[1], normal[0]))


def direction(yaw):
    return (math.cos(math.radians(yaw)), math.sin(math.radians(yaw)), 0)


def plate(s, centre, normal, width):
    across = (-normal[1], normal[0], 0)
    panel(s, CELL, centre, lay.mul(across, width / 2), (0, 0, width / (2 * RATIO)))


with M.prop('CatmanBadge', 'Catman', cell=CELL, distance=40, smooth=None) as s:
    plate(s, (0, 0, 0), (1, 0, 0), 1.0)


def record(name, centre, normal, width):
    if name:
        views[name] = dict(centre=centre, normal=normal, width=width)


def badge(centre, normal, width, zone, name=None, distance=40):
    M.place('CatmanBadge', centre, angle(normal), scale=width, zone=zone, collider=False, distance=distance)
    record(name, centre, normal, width)


def placements(module, prop):
    fragment = json.loads((lay.FRAGMENTS / f'{module}.json').read_text(encoding='utf-8'))
    return [p for p in fragment['placements'] if p['prop'] == prop]


def on_prop(p, point, width, zone, name=None, rear=False):
    yaw = p['yaw']
    centre = local_pt(p['pos'], yaw, tuple(v * p['scale'] for v in point))
    normal = direction(yaw + (180 if rear else 0))
    badge(centre, normal, width * p['scale'], zone, name)


# 1. Charging posts: the existing white face between the control panel and the top cap.
# The first group is the plaza row; every bay reuses the very same four-triangle plaque.
for i, p in enumerate(placements('grounds', 'ChargePost')):
    on_prop(p, (.122, 0, .906), .142, 'grounds', 'cart-charging' if i == 3 else None)

# 3. Two overhead crane hoist gearboxes, in the VAB frame used by m_vab.py.
for i, (u, v) in enumerate(((-3.0, 19.0), (9.0, -17.0))):
    centre = lay.VAB.site(u + 1.903, v + .51, 127.42 + .60)
    normal = (*lay.VAB.vec(1, 0), 0)
    badge(centre, normal, .28, 'vab', 'crane-hoist' if i == 0 else 'crane-hoist-2', distance=65)

# 4. Crawler cabinet doors and locomotive builder's plates. Use the very same platform pose as the
# source railway module, so the badges follow the crawler along its curved route.
px, py, heading = lay.RAIL.platform(0.0)
yaw = math.degrees(heading)
pivot = (px, py, L['rail']['topZ'])
frame = Local((px, py, 0), yaw)
half = L['rail']['trackSpacing'] / 2
loco_u = -L['platform']['length'] / 2 - 7.1
with M.piece('PlatformBadges', 'Catman', zone='railway', distance=90, shadow=False,
             moves='platform', pivot=pivot, yaw=yaw, smooth=None) as s:
    for su in (-1, 1):
        for sg in (-1, 1):
            cabinet = frame.sub(su * 4.2, sg * 9.5, 0, 0 if sg > 0 else 180)
            centre = cabinet.site(-.30, .338, 7.51)
            normal = cabinet.v3(0, 1)
            plate(s, centre, normal, .32)
            record('crawler-cabinet' if su == 1 and sg == -1 else None, centre, normal, .32)
    for side in (-1, 1):
        loco = frame.sub(loco_u, side * half)
        for sg in (-1, 1):
            centre = loco.site(4.36, sg * 1.504, 2.38)
            normal = loco.v3(0, sg)
            plate(s, centre, normal, .40)
            record('crawler-locomotive' if side == -1 and sg == -1 else None, centre, normal, .40)

# 7. Science Center: roughing pump beside the thermal vacuum chamber and the solid side of the glove box.
normal = (*S.vec(0, -1), 0)
badge(science_site(-23.6 - 2.12, -3.6 - 3.503, lay.FLOOR + .84), normal, .22,
      'science', 'science-vacuum-pump')
badge(science_site(-7.703, -14.21, lay.FLOOR + 1.21), (*S.vec(-1, 0), 0), .16,
      'science', 'science-glovebox')

# 8. Timing equipment, in the bottom-right casing margin of each clock face. Workshop tool chest
# and the two workshop charging posts are the only workshop props marked.
x, y, h = lines()['main'].at(START + .35)
f = (math.cos(h), math.sin(h), 0)
u = (-f[1], f[0], 0)
leg = PT.WR + 1.1
zt = max(gz(x + u[0] * leg * sign, y + u[1] * leg * sign) for sign in (-1, 1)) + 4.6
zc = zt + .60
for sign in (-1, 1):
    centre = (x + sign * f[0] * .143 - sign * u[0] * .775,
              y + sign * f[1] * .143 - sign * u[1] * .775, zc - .282)
    badge(centre, lay.mul(f, sign), .19, 'proving', 'proving-clock' if sign == -1 else None)
for p in placements('proving', 'ToolChest'):
    on_prop(p, (.312, .24, .662), .18, 'proving', 'proving-workshop')
for p in placements('proving', 'ChargePost'):
    on_prop(p, (.122, 0, .906), .142, 'proving')

# 11. Manufacturer plate on the fixed centrifuge drive terminal housing; clear of the rotating arm.
centre = ROOT.p((CF[0] - 1.203, CF[1], PIT_Z + .5 + .43))
badge(centre, ROOT.d((-1, 0, 0)), .29, 'crew', 'centrifuge-drive')

# 12. Selected upper-deck stand monitors and the office printer, using their original prop frames.
# A mark on the rear housing is visible to an operator looking over the desks, not on any screen.
monitors = [p for p in placements('admin', 'Monitor') if p['pos'][2] > 10]
for i, p in enumerate(monitors[:5]):
    on_prop(p, (-.032, .135, .105), .076, 'admin', 'mission-monitor' if i == 2 else None, rear=True)
centre = admin_site(-9.763, -15.798, lay.FLOOR + .61)
badge(centre, direction(ADMIN_YAW + 90), .12, 'admin', 'office-printer')


def shot_list():
    """Matched camera views anchored to each labelled surface, useful when the layout changes."""
    shots = [{"name": "prepare", "picture": False,
              "calls": [{"call": "ui.set", "params": {"visible": False}},
                        {"call": "bridge.rescan"},
                        {"call": "complex.options", "params": {"lights": True}},
                        {"call": "complex.platform", "params": {"at": "vab"}},
                        {"call": "complex.sun", "params": {"hours": 10.6}}],
              "settle": {"call": "complex.sun", "until": [{"path": "running", "equals": False}], "timeoutSeconds": 90}}]
    context = {
        'cart-charging': (1.45, -.38, .38),
        'crane-hoist': (5.0, -.35, .3), 'crane-hoist-2': (4.0, -.35, .3),
        'crawler-cabinet': (.85, -.2, -.28), 'crawler-locomotive': (1.8, .28, .17),
        'proving-workshop': (.65, -1.2, .23), 'science-glovebox': (2.25, -.5, .22),
        'proving-clock': (4.2, .32, .14), 'science-vacuum-pump': (4, -.32, .20),
    }

    def add_view(name, view, suffix, distance, side, rise):
        centre, normal, width = view['centre'], view['normal'], view['width']
        tangent = (-normal[1], normal[0], 0)
        pos = lay.add(centre, lay.add(lay.mul(normal, distance),
                                      lay.add(lay.mul(tangent, distance * side), (0, 0, distance * rise))))
        shots.append({"name": f'{name}-{suffix}', "calls": [{"call": "complex.camera", "params": {
            "pos": [round(v, 4) for v in pos], "at": [round(v, 4) for v in centre], "fov": 48 if suffix == 'detail' else 62}}]})

    for name, view in views.items():
        width = view['width']
        add_view(name, view, 'detail', max(.34, width * 3.6), .20, .14)
        add_view(name, view, 'context', *context.get(name, (max(.95, width * 15), -.36, .14)))

    # Photograph both moving components again in afternoon light at LC-1, proving that their plates move with them.
    shots.append({"name": "platform-at-pad", "picture": False,
                  "calls": [{"call": "complex.platform", "params": {"at": "pad"}},
                            {"call": "complex.sun", "params": {"hours": 15.4}}],
                  "settle": {"call": "complex.sun", "until": [{"path": "running", "equals": False}], "timeoutSeconds": 90}})
    xpad, ypad, pad_heading = lay.RAIL.platform(lay.RAIL.length)
    turn = pad_heading - heading
    def rotate(point):
        return (point[0] * math.cos(turn) - point[1] * math.sin(turn),
                point[0] * math.sin(turn) + point[1] * math.cos(turn), point[2])
    for name in ('crawler-cabinet', 'crawler-locomotive'):
        original = views[name]
        centre = lay.add((xpad, ypad, 0), rotate(lay.sub(original['centre'], (px, py, 0))))
        at_pad = dict(centre=centre, normal=rotate(original['normal']), width=original['width'])
        add_view(name + '-pad', at_pad, 'detail', max(.34, original['width'] * 3.6), .22, -.1)
        add_view(name + '-pad', at_pad, 'context', *context[name])

    # A different sun direction reveals the subdued plates that sit in shadow in the morning view.
    for name in ('centrifuge-drive', 'mission-monitor', 'office-printer', 'proving-workshop'):
        add_view(name + '-afternoon', views[name], 'detail', max(.34, views[name]['width'] * 4.0), -.25, .22)
    shots.append({'name': 'release-camera', 'picture': False,
                  'calls': [{'call': 'complex.camera', 'params': {'release': True}}]})
    path = lay.OUT / 'complex-catman.json'
    lay.OUT.mkdir(exist_ok=True)
    path.write_text(json.dumps({"name": "complex-catman", "description": "Matched close and contextual views of the approved catman equipment plates.",
                                "defaults": {"warmFrames": 22, "scale": 1}, "shots": shots}, indent=2) + '\n', encoding='utf-8')


shot_list()
