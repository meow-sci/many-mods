#!/usr/bin/env python3
"""Writes tests/game/shots/parts-close.json: every rover part alone (the pg-show-* craft of make-part-vehicles.py), held
250 km over Earth by day and seen from 1.6 to 5 m, to judge the finished models in the game's light against the
renders in art/out/previews and art/out/day.

    python3 mods/pre-game/tests/game/make-close-shots.py
    harness/ksa-agent --mod pre-game --instance pre-game --profile high shots mods/pre-game/tests/game/shots/parts-close.json --sheet

Views (the Surface frame; elevation counts down from the horizon, so -25 looks down with Earth behind):
every part from ahead (azimuth 35), from the side (125) and from behind (215); bodies also from above (-75); cores
also on the night side, where only their nose lamp lights them; both hands of each rocker-bogie, also from 1.6 m on
either side, to see whether the mirrored left's bumps look inside out.
"""
import json
import xml.etree.ElementTree as ET
from pathlib import Path

MOD = Path(__file__).resolve().parents[2]
R = 'PreGame_Rover_'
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


def main():
    names = [p.get('Id')[len(R):] for p in ET.parse(MOD / 'assets/PreGameRovers.xml').getroot().iter('Part')]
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
