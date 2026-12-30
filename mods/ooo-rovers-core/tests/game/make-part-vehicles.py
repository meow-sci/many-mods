#!/usr/bin/env python3
"""Writes the test craft of the `parts` scenario and shot list into tests/game/vehicles/: every rover part attached as a
player would, on our chassis and on a stock tank, panel and strut.

    python3 mods/ooo-rovers-core/tests/game/make-part-vehicles.py

The pg-seats-* craft carry two of our seats each (Rover Seats on Rover Frame L, Rover Bucket Seats on the Dune Frame),
for the seat pictures of shots/seats.json (docs/game-tests.md, "Seats").

Part axes are those of docs/rovers/parts.md (+X up, +Y outboard, +Z forward). A craft's parts are saved with their place
and turn in the craft's frame; a stack joint is listed on both parts, a joint to a surface only on the part that sits
on it (its ToSurface connector). Connector indexes come from assets/OutOfOptionsRovers.xml, so a reordered connector shows
up here as a craft that no longer holds together.
"""
from itertools import count
import math
import xml.etree.ElementTree as ET
from pathlib import Path

MOD = Path(__file__).resolve().parents[2]
OUT = MOD / 'tests/game/vehicles'
SEAT, BUCKET = 'OutOfOptions_Rover_Seat', 'OutOfOptions_Rover_SeatBucket'
VERSION = 'v2026.12.7.6067'

# Stock parts used as bodies: their sub-parts (template order) and connectors, from Content/Core.
STOCK = {
    'CoreFuelTankA_Prefab_LF1W1HA': {
        'subparts': ['CoreFuelTankA_Subpart_Skin1W1HA', 'CoreFuelTankA_Subpart_EndcapLF1WA', 'CoreFuelTankA_Subpart_EndcapLF1WA'],
        'connectors': ['_connector17', '_connector18']},
    'CoreStructuralA_Prefab_PanelAA': {
        'subparts': ['CoreStructuralA_Subpart_PanelAA'],
        'connectors': ['_connectorEdge1', '_connectorEdge2', '_connectorEdge3']},
    'CoreStructuralA_Prefab_StrutCubeHalfW1HalfHA': {
        'subparts': None,  # read from the game's content below
        'connectors': ['_connector45', '_connector46']},
}


def stock_subparts(part_id):
    core = MOD.parents[2] / 'ksa-game-assemblies/current/Content/Core'  # beside the repository
    for f in core.glob('*Assets.xml'):
        for p in ET.parse(f).getroot().iter('Part'):
            if p.get('Id') == part_id:
                return [s.get('Ref') for s in p.find('SubParts').findall('SubPart')]
    raise SystemExit(f'{part_id} not in {core}')


def stock_part(part_id):
    core = MOD.parents[2] / 'ksa-game-assemblies/current/Content/Core'
    for f in core.glob('*Assets.xml'):
        for p in ET.parse(f).getroot().iter('Part'):
            if p.get('Id') == part_id:
                return {'subparts': [s.get('Ref') for s in p.find('SubParts').findall('SubPart')],
                        'connectors': [c.get('Key') for c in p.find('Connectors').findall('Connector')]}
    raise SystemExit(f'{part_id} not in {core}')


def our_parts(path=MOD.parent / 'ooo-rovers/assets/OutOfOptionsRovers.xml'):
    root = ET.parse(path).getroot()
    parts = {}
    for p in root.iter('Part'):
        parts[p.get('Id')] = {
            'subparts': [s.get('Ref') for s in p.find('SubParts').findall('SubPart')],
            'connectors': [c.get('Key') for c in p.find('Connectors').findall('Connector')]}
    return parts


PARTS = {**STOCK, **our_parts()}
PLATE = 'CoreStructuralA_Prefab_PanelCA'    # the game's 2 x 0.5 m plate, 37 mm thick
PARTS[PLATE] = stock_part(PLATE)
PARTS['CoreStructuralA_Prefab_StrutCubeHalfW1HalfHA']['subparts'] = stock_subparts('CoreStructuralA_Prefab_StrutCubeHalfW1HalfHA')


# Turns as 3x3 matrices (rows), applied to column vectors.
def rx(a):
    c, s = math.cos(a), math.sin(a)
    return [[1, 0, 0], [0, c, -s], [0, s, c]]


def ry(a):
    c, s = math.cos(a), math.sin(a)
    return [[c, 0, s], [0, 1, 0], [-s, 0, c]]


I = [[1, 0, 0], [0, 1, 0], [0, 0, 1]]
FLIP = rx(math.pi)          # a corner, motor or wheel turned for the other side
LYING = ry(-math.pi / 2)    # a stock part's +X (its stack axis) along the craft's +Z: lying down
FLAT = ry(math.pi / 2)      # a stock panel's +Z (its face) up


def mul(a, b):
    return [[sum(a[i][k] * b[k][j] for k in range(3)) for j in range(3)] for i in range(3)]


def apply(m, v):
    return [sum(m[i][k] * v[k] for k in range(3)) for i in range(3)]


def euler(m):
    """The game's Rotation: radians about X, then Y, then Z (QuaternionEx.CreateFromXyzRadians, R = Rz Ry Rx)."""
    y = math.asin(max(-1.0, min(1.0, -m[2][0])))
    if abs(m[2][0]) < 0.9999:
        x = math.atan2(m[2][1], m[2][2])
        z = math.atan2(m[1][0], m[0][0])
    else:
        x, z = math.atan2(-m[1][2], m[1][1]), 0.0
    return x, y, z


class Craft:
    def __init__(self, name, root, turn=I):
        self.name = name
        self.next = 1
        self.root = self.part(root, [0, 0, 0], turn, None)

    def part(self, pid, at, turn, parent):
        p = {'id': pid, 'at': list(at), 'turn': turn, 'iid': self.next, 'children': [], 'joints': []}
        self.next += 1 + len(PARTS[pid]['subparts'])
        if parent:
            parent['children'].append(p)
        return p

    def stack(self, parent, pkey, pid, ckey, at, turn=I):
        """A part whose connector ckey sits on the parent's stack connector pkey, at `at` in the craft."""
        c = self.part(pid, at, turn, parent)
        parent['joints'].append((PARTS[parent['id']]['connectors'].index(pkey), c['iid']))
        c['joints'].append((PARTS[pid]['connectors'].index(ckey), parent['iid']))
        return c

    def surface(self, parent, pid, ckey, at, turn=I):
        """A part whose ToSurface connector ckey sits on the parent's surface."""
        c = self.part(pid, at, turn, parent)
        c['joints'].append((PARTS[pid]['connectors'].index(ckey), parent['iid']))
        return c

    def xml(self):
        out = ['<?xml version="1.0" encoding="utf-8"?>', f'<VehicleSaveData Id="{self.name}" ActiveSequence="0">']

        module_ids = count(self.next)

        def emit(p, depth, tag):
            sp = '  ' * depth
            x, y, z = euler(p['turn'])
            out.append(f'{sp}<{tag} InstanceOf="{p["id"]}" LocalInstanceId="{p["iid"]}" Stage="0">')
            out.append(f'{sp}  <Transform>')
            out.append(f'{sp}    <Position X="{n(p["at"][0])}" Y="{n(p["at"][1])}" Z="{n(p["at"][2])}" />')
            out.append(f'{sp}    <Rotation X="{n(x)}" Y="{n(y)}" Z="{n(z)}" />')
            out.append(f'{sp}    <Scale X="1" Y="1" Z="1" />')
            out.append(f'{sp}  </Transform>')
            for index, other in sorted(p['joints']):
                out.append(f'{sp}  <PartConnectorRef Index="{index}" ConnectedLocalInstanceId="{other}" />')
            if 'assists' in p:
                traction, steering = p['assists']
                out.append(f'{sp}  <OutOfOptionsRoverDefaults InstanceOf="OutOfOptionsRoverDefaults" LocalInstanceId="{next(module_ids)}" Schema="1">')
                out.append(f'{sp}    <Controls TractionLevel="{traction}" SteeringLevel="{steering}" />')
                out.append(f'{sp}  </OutOfOptionsRoverDefaults>')
            if p.get('steering') is False:
                out.append(f'{sp}  <OutOfOptionsWheelSettings InstanceOf="OutOfOptionsWheelSettings" Schema="2" Steering="false" />')
            for i, sub in enumerate(PARTS[p['id']]['subparts']):
                out.append(f'{sp}  <SubPartRef InstanceOf="{sub}" LocalInstanceId="{p["iid"] + 1 + i}" Stage="0" />')
            for c in p['children']:
                emit(c, depth + 1, 'PartRef')
            out.append(f'{sp}</{tag}>')

        emit(self.root, 1, 'RootPartRef')
        out.append('</VehicleSaveData>')
        return '\n'.join(out) + '\n'

    def write(self, out=OUT):
        d = out / self.name
        d.mkdir(parents=True, exist_ok=True)
        (d / 'vehicle.xml').write_text(self.xml(), newline='\n')
        (d / 'meta.toml').write_text(f'name = "{self.name}"\ncreated = 2026-12-16T00:00:00\nupdated = 2026-12-16T00:00:00\n'
                                     f'version = "{VERSION}"\nsystems = [ "Sol", ]\n', newline='\n')
        return self


def n(v):
    s = f'{v:.5f}'.rstrip('0').rstrip('.')
    return '0' if s in ('-0', '') else s


def add(a, b):
    return [a[0] + b[0], a[1] + b[1], a[2] + b[2]]


R = 'OutOfOptions_Rover_'
MOTOR_LENGTH = {'MotorS': 0.12, 'MotorM': 0.20, 'MotorL': 0.16, 'MotorXL': 0.22, 'MotorEarthBaja': 0.25, 'MotorMarsBaja': 0.20}


def wheel_on(craft, holder, hub_key, hub_at, motor, wheel, turn):
    """A motor on a hub connector and a wheel on the motor, both turned like their side."""
    m = craft.stack(holder, hub_key, R + motor, 'Inner', hub_at, turn)
    craft.stack(m, 'Outer', R + wheel, 'Hub', add(hub_at, apply(turn, [0, MOTOR_LENGTH[motor], 0])), turn)
    return m


def corner(craft, body, name, at, right, motor, wheel, hub):
    turn = I if right else FLIP
    c = craft.surface(body, R + name, 'Mount', at, turn)
    wheel_on(craft, c, 'Hub', add(at, apply(turn, hub)), motor, wheel, turn)


def rockers(craft, body, size, at_right, at_left, motor, wheels):
    """A left and a right rocker-bogie on the body's sides; wheels: front, middle, rear."""
    hubs = {'S': {'HubFront': [-0.355, 0.17, 0.486], 'HubMiddle': [-0.355, 0.21, -0.169], 'HubRear': [-0.355, 0.17, -0.764]},
            'M': {'HubFront': [-0.642, 0.40, 0.880], 'HubMiddle': [-0.642, 0.52, -0.304], 'HubRear': [-0.642, 0.40, -1.380]}}[size]
    for side, at in (('Right', at_right), ('Left', at_left)):
        rb = craft.surface(body, f'{R}RockerBogie{size}{side}', 'Mount', at)
        sign = 1 if side == 'Right' else -1
        for (key, hub), wheel in zip(hubs.items(), wheels):
            wheel_on(craft, rb, key, add(at, [hub[0], sign * hub[1], hub[2]]), motor, wheel, I if sign > 0 else FLIP)


def seat(craft, body, floor, pid=SEAT):
    """One of our seats (Wing Walker's External Seat axes: +X forward, -Z up) upright and facing ahead, its feet on the
    floor point."""
    # LYING turns the seat's -Z onto +X (up) and its +X onto +Z (ahead); its Mount is 0.142 m below its origin.
    return craft.surface(body, pid, 'Mount', add(floor, [0.1421768, 0, 0]), LYING)


def chassis_l(name, seats):
    """Rover Frame L as the LRV: the BatteryL in the open front bay, CoreM on the rear deck, four CornerLs."""
    c = Craft(name, R + 'ChassisL')
    c.surface(c.root, R + 'BatteryL', 'Mount', [-0.068, 0, 1.17])
    c.surface(c.root, R + 'CoreM', 'Mount', [0.08, 0, -1.1])
    for z in (1.1, -1.1):
        corner(c, c.root, 'CornerL', [0, 0.50, z], True, 'MotorL', 'WheelMesh', [-0.16, 0.42, 0])
        corner(c, c.root, 'CornerL', [0, -0.50, z], False, 'MotorL', 'WheelMesh', [-0.16, 0.42, 0])
    if seats:
        two_seats(c, c.root, 0.08, -0.13)
    return c


ACROSS = [[0, 0, 1], [1, 0, 0], [0, 1, 0]]    # a stock plate's long side (its X) across the craft, its face (+Z) up
SEAT_APART = 0.46    # half the way between two seats: a kitten's helmet is the widest thing in one


def two_seats(craft, body, top, z, pid=SEAT):
    """Two seats far enough apart for two helmets, on a stock plate laid across the craft on a surface at height top."""
    plate = craft.surface(body, PLATE, bottom_connector(), [top + 0.0185, 0, z], ACROSS)
    for y in (SEAT_APART, -SEAT_APART):
        seat(craft, plate, [top + 0.037, y, z], pid)


def bottom_connector():
    """The plate's middle connector on its underside."""
    core = MOD.parents[2] / 'ksa-game-assemblies/current/Content/Core/CoreStructuralAAssets.xml'
    part = next(p for p in ET.parse(core).getroot().iter('Part') if p.get('Id') == PLATE and p.find('Connectors') is not None)
    best = None
    for c in part.find('Connectors').findall('Connector'):
        at = c.find('Transform/Position')
        x, y, z = (float(at.get(k, 0)) for k in 'XYZ')
        if z < -0.01 and (best is None or x * x + y * y < best[0]):
            best = (x * x + y * y, c.get('Key'))
    return best[1]


def chassis_dune(name, seats):
    """The Dune Frame: CoreM on the hood, two BatteryL in the rear tray, four CornerXLs."""
    c = Craft(name, R + 'ChassisDune')
    c.surface(c.root, R + 'CoreM', 'Mount', [0.175, 0, 1.0])
    c.surface(c.root, R + 'BatteryL', 'Mount', [-0.10, 0.25, -1.1])
    c.surface(c.root, R + 'BatteryL', 'Mount', [-0.10, -0.25, -1.1])
    for z in (1.25, -1.25):
        corner(c, c.root, 'CornerXL', [0, 0.60, z], True, 'MotorXL', 'WheelSpring', [-0.28, 0.62, 0])
        corner(c, c.root, 'CornerXL', [0, -0.60, z], False, 'MotorXL', 'WheelSpring', [-0.28, 0.62, 0])
    if seats:
        two_seats(c, c.root, 0.175, 0.05, BUCKET)   # on the upper side rails: the floor pan between them is too narrow for two
    return c


def build_show():
    """Every rover part alone, as the root of a craft of its own: the close pictures of shots/parts-close.json."""
    return [Craft('pg-show-' + pid[len(R):], pid) for pid in our_parts()]


def build_seats():
    return [chassis_l('pg-seats-chassis-l', True), chassis_dune('pg-seats-chassis-dune', True)]


def build():
    crafts = []

    # Our chassis, as the ready-made designs of parts.md use them.
    c = Craft('pg-on-chassis-s', R + 'ChassisS')
    c.surface(c.root, R + 'CoreS', 'Mount', [0.10, 0, 0.18])
    c.surface(c.root, R + 'BatteryS', 'Mount', [0.10, 0, -0.15])
    rockers(c, c.root, 'S', [0, 0.23, 0.12], [0, -0.23, 0.12], 'MotorS', ['WheelScout'] * 3)
    crafts.append(c)

    c = Craft('pg-on-chassis-m', R + 'ChassisM')
    c.surface(c.root, R + 'CoreM', 'Mount', [0.21, 0, 0.55])
    c.surface(c.root, R + 'BatteryM', 'Mount', [0.21, 0, -0.45])
    c.surface(c.root, R + 'Mast', 'Bottom', [0.21, 0.35, 0.75])
    rockers(c, c.root, 'M', [0, 0.55, 0.27], [0, -0.55, 0.27], 'MotorM', ['WheelChevron', 'WheelFineTread', 'WheelFineTread'])
    crafts.append(c)

    crafts.append(chassis_l('pg-on-chassis-l', False))
    crafts.append(chassis_dune('pg-on-chassis-dune', False))

    # A stock tank lying down: corners on its round side, core and battery on top, a bare motor and a bare wheel at the back.
    c = Craft('pg-on-tank', 'CoreFuelTankA_Prefab_LF1W1HA', LYING)
    c.surface(c.root, R + 'CoreM', 'Mount', [0.5, 0, 0.2])
    c.surface(c.root, R + 'BatteryM', 'Mount', [0.5, 0, -0.25])
    corner(c, c.root, 'CornerL', [0, 0.5, 0.25], True, 'MotorL', 'WheelMesh', [-0.16, 0.42, 0])
    corner(c, c.root, 'CornerL', [0, -0.5, 0.25], False, 'MotorL', 'WheelMesh', [-0.16, 0.42, 0])
    m = c.surface(c.root, R + 'MotorS', 'Surface', [0, 0.5, -0.3])
    c.stack(m, 'Outer', R + 'WheelScout', 'Hub', [0, 0.62, -0.3])
    c.surface(c.root, R + 'WheelScout', 'Surface', [0, -0.5, -0.3], FLIP)
    crafts.append(c)

    # One stock panel lying flat, motors straight on its edges (parts.md's Plank).
    c = Craft('pg-on-panel', 'CoreStructuralA_Prefab_PanelAA', FLAT)
    c.surface(c.root, R + 'CoreS', 'Mount', [0.0185, 0, 0.1])
    c.surface(c.root, R + 'BatteryS', 'Mount', [0.0185, 0, -0.12])
    for z in (0.15, -0.15):
        m = c.surface(c.root, R + 'MotorS', 'Surface', [0, 0.2412, z])
        c.stack(m, 'Outer', R + 'WheelScout', 'Hub', [0, 0.3612, z])
        m = c.surface(c.root, R + 'MotorS', 'Surface', [0, -0.2439, z], FLIP)
        c.stack(m, 'Outer', R + 'WheelScout', 'Hub', [0, -0.3639, z], FLIP)
    crafts.append(c)

    # A stock strut lying down: corners on its sides, one on its front structural connector (Node), a bare motor and
    # a bare wheel at the back.
    c = Craft('pg-on-strut', 'CoreStructuralA_Prefab_StrutCubeHalfW1HalfHA', LYING)
    c.surface(c.root, R + 'CoreM', 'Mount', [0.25, 0, 0.3])
    c.surface(c.root, R + 'BatteryS', 'Mount', [0.25, 0, -0.4])
    corner(c, c.root, 'CornerXL', [0, 0.25, 0.3], True, 'MotorXL', 'WheelSpring', [-0.28, 0.62, 0])
    corner(c, c.root, 'CornerXL', [0, -0.25, 0.3], False, 'MotorXL', 'WheelSpring', [-0.28, 0.62, 0])
    ahead = rx(math.pi / 2)  # the corner's outboard (+Y) along the strut's front connector (+Z)
    front = c.stack(c.root, '_connector45', R + 'CornerL', 'Node', [0, 0, 0.7506], ahead)
    wheel_on(c, front, 'Hub', add([0, 0, 0.7506], apply(ahead, [-0.16, 0.42, 0])), 'MotorL', 'WheelMesh', ahead)
    m = c.surface(c.root, R + 'MotorS', 'Surface', [0, -0.25, -0.5], FLIP)
    c.stack(m, 'Outer', R + 'WheelScout', 'Hub', [0, -0.37, -0.5], FLIP)
    c.surface(c.root, R + 'WheelScout', 'Surface', [0, 0.25, -0.5])
    crafts.append(c)

    return crafts


if __name__ == '__main__':
    for craft in build():
        craft.write()
        print(f'{craft.name}: {craft.next - 1} ids')
    for craft in build_show():
        craft.write()
    print(f'pg-show-*: {len(build_show())} craft of one part each')
    for craft in build_seats():
        craft.write()
        print(f'{craft.name}: {craft.next - 1} ids')
