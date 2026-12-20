#!/usr/bin/env python3
"""Writes tests/game/shots/parts-close.json: every rover part alone (the pg-show-* craft of make-part-vehicles.py), held
250 km over Earth by day and seen from 1.6 to 5 m, to judge the finished models in the game's light against the
renders in art/out/previews and art/out/day.

    python3 mods/ooo-rovers-core/tests/game/make-close-shots.py [--luna-noon <longitude>]
    harness/ksa-agent --mod ooo-rovers-core --instance ooo-rovers-core --profile high shots mods/ooo-rovers-core/tests/game/shots/parts-close.json --sheet

--luna-noon also writes parts-ground.json: the four rover test craft standing on the Moon by day (the longitude where
the Sun stands overhead on the Moon right now: `ksa-agent call game.bodies`, Luna's subsolar longitude), sun from the
east at about 55 degrees, each from four sides and from low down. On airless ground nothing lights the shadow side, so
these show how the parts read in sun alone.

Views (the Surface frame; elevation counts down from the horizon, so -25 looks down with Earth behind):
every part from ahead (azimuth 35), from the side (125) and from behind (215); bodies also from above (-75); cores
also on the night side, where only their nose lamp lights them; both hands of each rocker-bogie, also from 1.6 m on
either side, to see whether the mirrored left's bumps look inside out.
"""
import argparse
import json
import xml.etree.ElementTree as ET
from pathlib import Path

MOD = Path(__file__).resolve().parents[2]
R = 'OutOfOptions_Rover_'
SIZE = {  # metres from the part's centre
    'Wheel': 1.6, 'Motor': 1.6, 'CoreS': 1.6, 'CoreM': 1.8, 'BatteryS': 1.6, 'BatteryM': 1.8, 'BatteryL': 2.2,
    'CornerL': 2.2, 'CornerXL': 3.0, 'RockerBogieS': 2.6, 'RockerBogieM': 4.0, 'ChassisS': 2.2, 'ChassisM': 3.6,
    'ChassisL': 4.5, 'ChassisDune': 5.0, 'Mast': 2.4,
}


def distance(name):
    for prefix in sorted(SIZE, key=len, reverse=True):
        if name.startswith(prefix):
            return SIZE[prefix]
    raise SystemExit(f'no distance for {name}')


def place(craft, solar_time):
    return [
        {'call': 'vehicle.release', 'optional': True},
        {'call': 'vehicle.spawn', 'params': {'save': craft, 'id': 'CloseTest', 'replace': True, 'clearSite': True}},
        {'call': 'vehicle.place', 'params': {'id': 'CloseTest', 'latitude': 0, 'localSolarTime': solar_time,
                                             'altitude': 250000, 'speed': 7750, 'attitude': 'up', 'hold': 'state'}},
    ]


def view(name, azimuth, elevation, metres):
    return {'name': name, 'calls': [{'call': 'camera.orbit', 'params': {
        'target': 'CloseTest', 'frame': 'Surface', 'azimuth': azimuth, 'elevation': elevation, 'distance': metres}}]}


def ground(noon):
    """The four rover test craft on the Moon by day (sun 55 degrees up in the east)."""
    shots = [{'name': 'start', 'picture': False, 'calls': [
        {'call': 'time.set', 'params': {'speed': 1}},
        {'call': 'vehicle.protect', 'params': {'enabled': True, 'clear': True}},
        {'call': 'ui.set', 'params': {'visible': False}}]}]
    for craft, metres in (('chassis-s', 2.2), ('chassis-m', 3.4), ('chassis-l', 4.0), ('chassis-dune', 4.5)):
        shots.append({'name': f'ground-{craft}-place', 'picture': False, 'calls': [
            {'call': 'vehicle.release', 'optional': True},
            {'call': 'vehicle.spawn', 'params': {'save': f'pg-on-{craft}', 'id': 'GroundTest', 'replace': True,
                                                 'clearSite': True}},
            {'call': 'vehicle.land', 'params': {'id': 'GroundTest', 'body': 'Luna', 'latitude': 0,
                                                'longitude': round(noon - 35, 2)}}]})
        for label, az, el in (('ahead', 35, -22), ('side', 125, -22), ('behind', 215, -22), ('other-side', 305, -22),
                              ('low', 80, -6)):
            shots.append({'name': f'ground-{craft}-{label}', 'calls': [{'call': 'camera.orbit', 'params': {
                'target': 'GroundTest', 'frame': 'Surface', 'azimuth': az, 'elevation': el, 'distance': metres}}]})
    shots.append({'name': 'end', 'picture': False, 'calls': [{'call': 'vehicle.release', 'optional': True}]})
    return {
        'name': 'parts-ground',
        'description': f'The four rover test craft standing on the Moon at longitude {round(noon - 35, 2)} (Luna\'s '
                       f'noon at {noon}), sun 55 degrees up in the east, from four sides and low down. Written by '
                       'tests/game/make-close-shots.py --luna-noon.',
        'defaults': {'warmFrames': 60},
        'stopOnError': False,
        'shots': shots,
    }


def daishi():
    """The marked body faces at a useful inspection distance, in addition to the whole parts list."""
    shots = [{'name': 'start', 'picture': False, 'calls': [
        {'call': 'complex.camera', 'params': {'release': True}, 'optional': True},
        {'call': 'time.set', 'params': {'speed': 1}},
        {'call': 'vehicle.protect', 'params': {'enabled': True, 'clear': True}},
        {'call': 'ui.set', 'params': {'visible': False}}]}]
    # Orient each marked face toward the Sun. The Surface camera then looks down on that face.
    cases = {
        'CoreM': (.60, 32, [(65, -77), (140, -50)]),
        'CoreS': (.30, 32, [(65, -77), (140, -50)]),
        'BatteryM': (.70, 34, [(65, -77), (140, -50)]),
        'BatteryL': (.90, 34, [(65, -77), (140, -50)]),
        'ChassisM': (2.20, 38, [(0, -82), (70, -56)]),
        'ChassisL': (2.85, 38, [(0, -89), (25, -73)]),
        'ChassisDune': (4.50, 45, [(180, -83), (225, -68)]),
        'ChassisS': (.85, 36, [(90, -82), (135, -60)]),
    }
    for name, (metres, fov, angles) in cases.items():
        calls = place(f'pg-show-{name}', 11)
        forward, up = {'ChassisM': ([1, 0, 0], [0, -1, 0]),
                       'ChassisL': ([1, 0, 0], [0, 0, 1]),
                       'ChassisS': ([0, 0, -1], [0, -1, 0])}.get(name, ([0, 0, 1], [0, -1, 0]))
        calls[-1]['params'].update(attitude='explicit', forwardEnu=forward, upEnu=up)
        shots.append({'name': f'{name}-place', 'picture': False, 'calls': calls})
        for i, (az, el) in enumerate(angles):
            shot = view(f'{name}-{i+1}', az, el, metres)
            shot['calls'][0]['params']['fieldOfView'] = fov
            shots.append(shot)
    shots.append({'name': 'end', 'picture': False, 'calls': [{'call': 'vehicle.release', 'optional': True}]})
    return {'name': 'parts-daishi', 'description': 'Eight approved grease-pencil marks on rover bodies, cores and batteries.',
            'defaults': {'warmFrames': 30}, 'stopOnError': False, 'shots': shots}


def main():
    a = argparse.ArgumentParser()
    a.add_argument('--luna-noon', type=float, help="Luna's subsolar longitude now (game.bodies)")
    a.add_argument('--daishi', action='store_true', help='Write just the memorial mark review shots.')
    a = a.parse_args()
    if a.daishi:
        doc = daishi()
        out = MOD / 'tests/game/shots/parts-daishi.json'
        out.write_text(json.dumps(doc, indent=2) + '\n', newline='\n')
        return
    if a.luna_noon is not None:
        doc = ground(a.luna_noon)
        out = MOD / 'tests/game/shots/parts-ground.json'
        out.write_text(json.dumps(doc, indent=2) + '\n', newline='\n')
        print(f'{out.name}: {sum(1 for s in doc["shots"] if s.get("picture", True))} pictures')
    names = [p.get('Id')[len(R):] for p in ET.parse(MOD.parent / 'ooo-rovers/assets/OutOfOptionsRovers.xml').getroot().iter('Part')]
    shots = [{'name': 'start', 'picture': False, 'calls': [
        {'call': 'time.set', 'params': {'speed': 1}},
        {'call': 'vehicle.protect', 'params': {'enabled': True, 'clear': True}},
        {'call': 'ui.set', 'params': {'visible': False}}]}]
    for name in names:
        d = distance(name)
        shots.append({'name': f'{name}-place', 'picture': False, 'calls': place(f'pg-show-{name}', 11)})
        for label, az in (('ahead', 35), ('side', 125), ('behind', 215)):
            shots.append(view(f'{name}-{label}', az, -25, d))
        if name.startswith('RockerBogie'):  # close on the beams, from either side: are the mirrored left's bumps right?
            shots.append(view(f'{name}-near-a', 10, -20, 1.6))
            shots.append(view(f'{name}-near-b', 190, -20, 1.6))
        if name.startswith('Chassis'):
            shots.append(view(f'{name}-above', 35, -75, d))
        if name.startswith('Core'):
            shots.append({'name': f'{name}-night-place', 'picture': False, 'calls': place(f'pg-show-{name}', 23.5)})
            shots.append(view(f'{name}-night-ahead', 35, -25, d))
    # The same parts on the test craft: a part alone renders its bare metal far darker than on a craft (see
    # docs/game-tests.md, "Shot lists", parts-close), so metal is judged here, from 2.5 to 4 m off the craft's centre.
    for craft, metres in (('chassis-s', 1.8), ('chassis-m', 3.0), ('chassis-l', 3.5), ('chassis-dune', 4.0),
                          ('tank', 2.8), ('strut', 3.0)):
        shots.append({'name': f'on-{craft}-place', 'picture': False, 'calls': place(f'pg-on-{craft}', 11)})
        for label, az, el in (('ahead', 35, -25), ('side', 125, -25), ('behind', 215, -25), ('other-side', 305, -25),
                              ('low', 80, 5)):
            shots.append(view(f'on-{craft}-{label}', az, el, metres))
    shots.append({'name': 'end', 'picture': False, 'calls': [{'call': 'vehicle.release', 'optional': True}]})
    doc = {
        'name': 'parts-close',
        'description': 'Every rover part alone (pg-show-*), 250 km over Earth by day, from 1.6 to 5 m: ahead, side and '
                       'behind; bodies also from above; cores also on the night side, lit only by their nose lamp. '
                       'Written by tests/game/make-close-shots.py.',
        'defaults': {'warmFrames': 30},
        'stopOnError': False,
        'shots': shots,
    }
    out = MOD / 'tests/game/shots/parts-close.json'
    out.write_text(json.dumps(doc, indent=2) + '\n', newline='\n')
    print(f'{out.name}: {sum(1 for s in shots if s.get("picture", True))} pictures')


if __name__ == '__main__':
    main()
