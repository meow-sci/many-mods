#!/usr/bin/env python3
"""Writes the nine ready-made rovers of docs/rovers/parts.md, "Ready-made rovers", into assets/Vehicles/ (shipped with
the mod and registered in the stock vehicle catalogue).

    python3 mods/ooo-rovers/tools/make-ready-made.py

Built with the craft writer of tests/game/make-part-vehicles.py (part axes +X up, +Y outboard, +Z forward). Every wheel
has a motor. Stock parts top the robots up to the table's mass: small solar panels and radial batteries, which also
add charge. The Moon Buggy carries two Rover Seats, the Dune Runner two Rover Bucket Seats (our own: no other mod needed).
The Baja trucks hang everything on the nodes of their frames, whose places come from art/dims.json: a part taken off in
the editor snaps back where it was.
"""
import importlib.util
import json
import math
from pathlib import Path

MOD = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('pv', MOD.parent / 'ooo-rovers-core/tests/game/make-part-vehicles.py')
pv = importlib.util.module_from_spec(spec)
spec.loader.exec_module(pv)

OUT = MOD / 'assets/Vehicles'
R = pv.R
I, FLIP, LYING = pv.I, pv.FLIP, pv.LYING
SOLAR, RADIAL_S, RADIAL_M = ('CoreElectricalA_Prefab_SolarPanelFixedSmallV1A', 'CoreElectricalA_Prefab_RadialBatterySmallV1A',
                             'CoreElectricalA_Prefab_RadialBatteryMediumV1A')
STRUT, TANK = 'CoreStructuralA_Prefab_StrutCubeNode1W1WA', 'CoreFuelTankA_Prefab_LF1W1HA'
pv.PARTS[SOLAR] = {'subparts': pv.stock_subparts(SOLAR), 'connectors': ['_connector5']}
pv.PARTS[RADIAL_S] = {'subparts': pv.stock_subparts(RADIAL_S), 'connectors': ['_connector3']}
pv.PARTS[RADIAL_M] = {'subparts': pv.stock_subparts(RADIAL_M), 'connectors': ['_connector4']}
pv.PARTS[STRUT] = {'subparts': pv.stock_subparts(STRUT), 'connectors': ['_connector157', '_connector158', '_connector159', '_connector160', '_connector161', '_connector162']}
# A stock radial part's connector sits on its +Z at this distance from its origin and faces +Z.
RADIAL_REACH = {SOLAR: 0.1588, RADIAL_S: 0.1317, RADIAL_M: 0.1725}
BACK = pv.ry(math.pi)   # +Z turned to -Z: a radial part on a front face


def on_top(c, body, pid, at):
    """A stock radial part standing on an upward face at `at` (its +Z into the face)."""
    return c.surface(body, pid, pv.PARTS[pid]['connectors'][0], pv.add(at, [RADIAL_REACH[pid], 0, 0]), LYING)


def on_front(c, body, pid, at):
    return c.surface(body, pid, pv.PARTS[pid]['connectors'][0], pv.add(at, [0, 0, RADIAL_REACH[pid]]), BACK)


def on_rear(c, body, pid, at):
    return c.surface(body, pid, pv.PARTS[pid]['connectors'][0], pv.add(at, [0, 0, -RADIAL_REACH[pid]]), I)


def scout(c=None):
    """The Scout; given a craft whose root is (for now) a Scout chassis, builds it there (tests/game/make-carried.py)."""
    c = c or pv.Craft('Scout', R + 'ChassisS')
    c.surface(c.root, R + 'CoreS', 'Mount', [0.10, 0, 0.18])
    c.surface(c.root, R + 'BatteryS', 'Mount', [0.10, 0, -0.15])
    for y in (0.16, -0.16):
        on_top(c, c.root, SOLAR, [0.10, y, -0.12])
        on_front(c, c.root, RADIAL_S, [0, y * 0.75, 0.35])
        on_rear(c, c.root, RADIAL_S, [0, y * 0.75, -0.35])
    pv.rockers(c, c.root, 'S', [0, 0.23, 0.12], [0, -0.23, 0.12], 'MotorS', ['WheelScout'] * 3)
    return c


def surveyor():
    c = pv.Craft('Surveyor', R + 'ChassisM')
    c.surface(c.root, R + 'CoreM', 'Mount', [0.21, 0, 0.55])
    c.surface(c.root, R + 'BatteryM', 'Mount', [0.21, 0, -0.45])
    c.surface(c.root, R + 'Mast', 'Bottom', [0.21, 0.35, 0.75])
    for y in (0.36, -0.36):
        for z in (0.05, -0.55):
            on_top(c, c.root, SOLAR, [0.21, y, z])
    on_rear(c, c.root, RADIAL_M, [0, 0, -0.9])
    pv.rockers(c, c.root, 'M', [0, 0.55, 0.27], [0, -0.55, 0.27], 'MotorM', ['WheelFineTread'] * 3)
    return c


def frame_l(name, zs, seats):
    c = pv.Craft(name, R + 'ChassisL')
    c.surface(c.root, R + 'BatteryL', 'Mount', [-0.068, 0, 1.17])
    c.surface(c.root, R + 'CoreM', 'Mount', [0.08, 0, -1.1])
    for z in zs:
        pv.corner(c, c.root, 'CornerL', [0, 0.50, z], True, 'MotorL', 'WheelMesh', [-0.16, 0.42, 0])
        pv.corner(c, c.root, 'CornerL', [0, -0.50, z], False, 'MotorL', 'WheelMesh', [-0.16, 0.42, 0])
    if seats:
        pv.two_seats(c, c.root, 0.08, -0.13)
    return c


def buggy_defaults(c):
    """Use the same editable launch defaults and rear steering switches as the part menus."""
    core, = [part for part in c.root['children'] if part['id'] == R + 'CoreM']
    core['assists'] = (1, 1)
    for corner in c.root['children']:
        if corner['id'].startswith(R + 'Corner') and corner['at'][2] < 0:
            motor, = corner['children']
            wheel, = motor['children']
            wheel['steering'] = False
    return c


def tank_crawler():
    """A stock 1 m tank lying along the rover, a stock 1 m strut node cube stacked on each end, a Wishbone Corner L on
    each side of each cube (low, for ground clearance under the tank), CoreM and BatteryM on the tank."""
    c = pv.Craft('TankCrawler', TANK, LYING)
    c.surface(c.root, R + 'CoreM', 'Mount', [0.5, 0, 0.2])
    c.surface(c.root, R + 'BatteryM', 'Mount', [0.5, 0, -0.25])
    front = c.stack(c.root, '_connector17', STRUT, '_connector157', [0, 0, 1.0344], LYING)
    rear = c.stack(c.root, '_connector18', STRUT, '_connector159', [0, 0, -1.0344], LYING)
    for strut, z in ((front, 1.0344), (rear, -1.0344)):
        pv.corner(c, strut, 'CornerL', [-0.25, 0.53, z], True, 'MotorL', 'WheelMesh', [-0.16, 0.42, 0])
        pv.corner(c, strut, 'CornerL', [-0.25, -0.53, z], False, 'MotorL', 'WheelMesh', [-0.16, 0.42, 0])
    return c


def plank():
    c = pv.Craft('Plank', 'CoreStructuralA_Prefab_PanelAA', pv.FLAT)
    c.surface(c.root, R + 'CoreS', 'Mount', [0.0185, 0, 0.1])
    c.surface(c.root, R + 'BatteryS', 'Mount', [0.0185, 0, -0.12])
    for z in (0.15, -0.15):
        m = c.surface(c.root, R + 'MotorS', 'Surface', [0, 0.2412, z])
        c.stack(m, 'Outer', R + 'WheelScout', 'Hub', [0, 0.3612, z])
        m = c.surface(c.root, R + 'MotorS', 'Surface', [0, -0.2439, z], FLIP)
        c.stack(m, 'Outer', R + 'WheelScout', 'Hub', [0, -0.3639, z], FLIP)
    return c


def baja(name, frame, planet, batteries, turned, large, small):
    """A Baja truck: corners, motors, wheels, core, batteries, two bucket seats and lamps on its frame's nodes."""
    dims = json.loads((MOD / 'art/dims.json').read_text(encoding='utf-8'))['parts']
    node = {k: v['at'] for k, v in dims[frame]['connectors'].items()}
    c = pv.Craft(name, R + frame)
    c.stack(c.root, 'Core', R + 'CoreM', 'Node', node['Core'])
    for key in batteries:
        c.stack(c.root, key, R + 'BatteryL', 'Node', node[key], pv.rx(math.pi / 2) if turned else I)
    for key in ('SeatRight', 'SeatLeft'):
        c.stack(c.root, key, pv.BUCKET, 'Node', pv.add(node[key], [0.1421768, 0, 0]), LYING)
    for end in ('Front', 'Rear'):
        for side, turn in (('Right', I), ('Left', FLIP)):
            at = node[f'Corner{end}{side}']
            arm = c.stack(c.root, f'Corner{end}{side}', f'{R}Corner{planet}Baja', 'Node', at, turn)
            hub = pv.add(at, pv.apply(turn, dims[f'Corner{planet}Baja']['hub']))
            pv.wheel_on(c, arm, 'Hub', hub, f'Motor{planet}Baja', f'Wheel{planet}Baja', turn)
    for size, numbers in (('L', large), ('S', small)):
        for i in numbers:
            c.stack(c.root, f'Lamp{i}', f'{R}RallyLamp{size}', 'Node', node[f'Lamp{i}'])
    return c


def build():
    return [baja('EarthBaja', 'BodyEarthBaja', 'Earth', ('BatteryFront', 'BatteryRear'), True, (1, 2, 3, 4), (5, 6)),
            baja('MarsBaja', 'BodyMarsBaja', 'Mars', ('BatteryLeft', 'BatteryRight'), False, (1, 2), (3, 4, 5, 6)),
            scout(), surveyor(), frame_l('Hauler', (1.2, 0, -1.2), False),
            buggy_defaults(frame_l('MoonBuggy', (1.15, -1.15), True)),
            buggy_defaults(pv.chassis_dune('DuneRunner', True)), tank_crawler(), plank()]


if __name__ == '__main__':
    for craft in build():
        craft.write(OUT)
        print(f'{craft.name}: {craft.next - 1} ids')
