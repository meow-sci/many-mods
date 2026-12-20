"""Drive around the proving fence through all four side lanes, or around the two difficult obstacle classes.

Use an already running combined Release instance. The test launches a Dune Runner from Jazzy, then stages it inside
each fence opening. Every turn and forward movement after staging uses the native rover controls, with heading feedback
to accommodate the real steering response. Each path finishes on the concrete run-up, facing the ramp.
"""
import argparse
from datetime import datetime
import json
import math
from pathlib import Path
import subprocess
import time


def angle_delta(target, actual):
    return (target - actual + 180) % 360 - 180


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--instance', default='ooo-launch-complex-proving-redesign')
    p.add_argument('--out', type=Path)
    p.add_argument('--obstacles', action='store_true', help='Approach, recognise and drive around large and tall rocks.')
    args = p.parse_args()
    out = args.out or Path('.harness/out') / datetime.now().strftime('proving-bypass-%Y%m%d-%H%M%S')
    out.mkdir(parents=True, exist_ok=True)
    cli = ['dotnet', 'harness/artifacts/bin/ksa-agent.dll', '--mod', 'ooo-rovers-core,ooo-launch-complex', '--instance', args.instance]
    results = {'paths': [], 'ok': False}
    vehicle = None
    axis = -350.5

    def invoke(*argv):
        run = subprocess.run([*cli, *argv], capture_output=True, text=True, encoding='utf-8', errors='replace')
        reply = json.loads(run.stdout)
        if run.returncode or not reply.get('ok'):
            raise RuntimeError(f'{argv[0]} {argv[1]}: {reply.get("error", run.stderr)}')
        return reply

    def call(method, params=None, timeout=30000):
        reply = invoke('call', method, '--params', json.dumps(params or {}), '--timeout-ms', str(timeout))
        with (out / 'events.jsonl').open('a', encoding='utf-8') as log:
            log.write(json.dumps(dict(method=method, params=params, reply=reply)) + '\n')
        return reply['result']

    def pose():
        return call('complex.where', {'vehicle': vehicle})

    def heading():
        # Dune Runner has +Z forward, while the spacecraft top vector is -Z in the stock telemetry.
        top = call('vehicle.info', {'id': vehicle})['attitude']['topEnu']
        return math.degrees(math.atan2(-top[0], -top[1])) % 360

    def course(legs, limit=45):
        call('rover.course', {'id': vehicle, 'legs': legs, 'sample': .2, 'maxSeconds': limit}, timeout=90000)
        trace = call('rover.trace')
        assert trace['done'] and not trace['timedOut'], 'course timed out'
        for key in ('fallbacks', 'solverFailures', 'solverThrows', 'nativeRecoveries', 'chassisContacts'):
            assert trace[key] == 0, f'{key}: {trace[key]}'
        assert trace['partsAfter'] == parts, f'part count {trace["partsAfter"]} != {parts}'
        return {key: trace[key] for key in ('distance', 'maxTilt', 'wheelOnRockSteps', 'partsAfter', 'fallbacks')}

    def advance(distance, speed=2.5):
        return course([{'targetSpeed': speed, 'metres': distance}, {'brake': 1, 'seconds': 1.5}])

    def turn(target):
        # Closed-loop on the actual nose direction, using only ordinary spin and brake commands.
        turns = []
        rate = 65  # first estimate, degrees per second
        for _ in range(18):
            before = heading()
            error = angle_delta(target, before)
            if abs(error) < 4:
                return turns
            # Keep pulses short enough that a fast native spin cannot wrap the compass by half a revolution.
            # Aim the wheels without drive torque first, then spin under reduced power.
            seconds = min(.55, max(.1, abs(error) / rate * .75))
            spin = math.copysign(.3, error)
            spin_trace = course([{'spin': spin, 'power': 0, 'seconds': .5},
                                 {'spin': spin, 'power': .5, 'seconds': seconds}, {'brake': 1, 'seconds': .65}])
            if args.obstacles:
                assert spin_trace['wheelOnRockSteps'] == 0
            after = heading()
            moved = angle_delta(after, before)
            turns.append(dict(before=before, after=after, seconds=seconds))
            if abs(moved) > 2:
                rate = max(20, min(140, abs(moved) / seconds))
        raise AssertionError(f'could not line up at {target:.1f}°, current {heading():.1f}°')

    def stage(x, y, direction):
        call('rover.place', {'id': vehicle, 'body': 'Earth',
                             'latitude': 28.67171794 + (y + 286) / 111192,
                             'longitude': -80.72294448 + (x + 258) / 97557,
                             'heading': direction})
        call('bridge.wait', {'frames': 30})

    def picture(name, end, x, y):
        # See the rover beside the apron and the fence's terminal posts together.
        gap_x = -428 if end == 'west' else -172
        call('complex.camera', {'pos': [x, y - 20, 12], 'at': [(x + gap_x) / 2, axis, 0], 'fov': 70})
        invoke('shot', '--warm-frames', '15', '--out', str(out / f'{name}.png'))

    try:
        call('bridge.rescan')
        call('time.set', {'speed': 1})
        call('rover.debugViews', {'on': False})
        call('rover.clear', {'keep': []})
        call('complex.visit', {'place': 'vab-floor'})
        call('bridge.wait', {'frames': 60})
        call('complex.editor', {'open': True, 'location': 'Jazzy Rover Proving Grounds'})
        assert call('rover.window', {'load': 'DuneRunner'})['message'] == 'Loaded DuneRunner.'
        call('complex.editor', {'launch': True})
        call('bridge.wait', {'frames': 20})
        call('complex.editor', {'confirm': True})
        time.sleep(6)
        launched = call('complex.editor')
        assert not launched['open'] and launched['launched']
        vehicle = launched['launched']
        parts = call('vehicle.info', {'id': vehicle})['parts']
        call('complex.editor', {'switch': True})

        if args.obstacles:
            # The approach points at the additional large rock or tall outcrop. Stop in front of it,
            # verify the actual solid obstacle is present in the native gather, and then steer around it.
            obstacles = (
                ('large-obstacle', (-276.5, -412), 210, (-272.87, -405.71), (-274.17, -407.96),
                 (-270.56, -410.04), (-275.23, -418.12)),
                ('tall-obstacle', (-312.5, -309), 290, (-306.41, -311.22), (-308.86, -310.33),
                 (-307.70, -307.15), (-314.99, -304.50)),
            )
            for name, rock, direction, begin, stop_at, side, finish_at in obstacles:
                stage(*begin, direction)
                record = {'path': name, 'start': pose(), 'rock': rock}
                results['paths'].append(record)
                record['approach'] = advance(math.dist(begin, stop_at), .8)
                stopped = record['stopped'] = pose()
                assert math.dist(stopped['pos'][:2], stop_at) < .8
                assert stopped['speed'] < .3 and record['approach']['wheelOnRockSteps'] == 0
                sensed = call('rover.probe', {'id': vehicle, 'reach': 4})['obstacles']
                # A vertical ray at the known site coordinates identifies the solid compound child. Match
                # that child to the native rover gather rather than assuming the gather's local origin is
                # centred on the current vehicle pose after driving away from its initial patch anchor.
                hits = call('complex.ray', {'x': rock[0], 'y': rock[1], 'z': stopped['pos'][2] + 5,
                                            'length': 7, 'oursOnly': True})
                nearby = [o for o in sensed if o['vertices'] and
                          any(f"h{o['handle']} child {o['child']}" in hit for hit in hits)]
                assert nearby, f'{name}: the solid obstacle was not sensed'
                record['sensed'] = nearby

                def obstacle_picture(suffix):
                    x, y, z = pose()['pos']
                    call('complex.camera', {'pos': [x - 6, y - 11, z + 5],
                                            'at': [(x + rock[0]) / 2, (y + rock[1]) / 2, z], 'fov': 65})
                    invoke('shot', '--warm-frames', '12', '--out', str(out / f'{name}-{suffix}.png'))

                obstacle_picture('stopped')
                detour = []
                for waypoint in (side, finish_at):
                    x, y = pose()['pos'][:2]
                    align = math.degrees(math.atan2(waypoint[0] - x, waypoint[1] - y)) % 360
                    turns = turn(align)
                    x, y = pose()['pos'][:2]
                    driven = advance(math.dist((x, y), waypoint), 1.2)
                    after = pose()
                    assert math.dist(after['pos'][:2], waypoint) < .85
                    assert driven['wheelOnRockSteps'] == 0 and driven['maxTilt'] < 20
                    detour.append({'waypoint': waypoint, 'turns': turns, 'drive': driven, 'end': after})
                record['detour'] = detour
                record['finish'] = pose()
                assert not call('rover.state', {'id': vehicle})['faults'] and record['finish']['speed'] < .3
                record['ok'] = True
                obstacle_picture('passed')
                print(f'{name}: sensed and stopped, then drove clear around it', flush=True)

        lanes = () if args.obstacles else (('west', -418, 270, -460, -448), ('east', -182, 90, -140, -152))
        for end, x, outward, exterior, runway in lanes:
            for side, offset in (('north', 7.5), ('south', -7.5)):
                name = f'{end}-{side}'
                stage(x, axis + offset, outward)
                record = {'path': name, 'start': pose(), 'startHeading': heading()}
                results['paths'].append(record)
                assert abs(angle_delta(outward, record['startHeading'])) < 3
                record['bypass'] = advance(abs(exterior - x), 3)
                outside = record['outside'] = pose()
                ox, oy = outside['pos'][:2]
                assert abs(ox - exterior) < 1.5 and abs(oy - (axis + offset)) < 1.2
                assert record['bypass']['wheelOnRockSteps'] == 0, 'bypass collided with scenery'
                assert record['bypass']['maxTilt'] < 15
                picture(name + '-outside', end, ox, oy)
                record['firstTurn'] = turn(180 if offset > 0 else 0)
                record['across'] = advance(abs(pose()['pos'][1] - axis), 1.7)
                assert record['across']['wheelOnRockSteps'] == 0
                sx, sy = pose()['pos'][:2]
                assert abs(sy - axis) < 1
                assert abs(sx - exterior) < 2.5
                align = math.degrees(math.atan2(runway - sx, axis - sy)) % 360
                record['lineUp'] = turn(align)
                record['runup'] = advance(math.hypot(runway - sx, axis - sy), 2)
                record['finish'] = pose()
                record['finishHeading'] = heading()
                assert abs(record['finish']['pos'][0] - runway) < 1.5
                assert abs(record['finish']['pos'][1] - axis) < 1
                assert abs(angle_delta(90 if end == 'west' else 270, record['finishHeading'])) < 8
                assert record['runup']['wheelOnRockSteps'] > 0, 'rover did not contact the run-up'
                assert record['finish']['speed'] < .3
                assert not call('rover.state', {'id': vehicle})['faults']
                record['ok'] = True
                picture(name + '-on-runup', end, *record['finish']['pos'][:2])
                print(f'{name}: bypass {record["bypass"]["distance"]:.2f} m, lined up at {record["finishHeading"]:.1f}°', flush=True)
        results['ok'] = True
    except (AssertionError, RuntimeError, json.JSONDecodeError) as error:
        results['failure'] = str(error)
        print(error, flush=True)
    finally:
        try:
            if vehicle is not None:
                call('vehicle.destroy', {'id': vehicle})
            call('complex.camera', {'release': True})
        except (RuntimeError, json.JSONDecodeError) as error:
            results['cleanupFailure'] = str(error)
            results['ok'] = False
        (out / 'report.json').write_text(json.dumps(results, indent=2), encoding='utf-8')
    return 0 if results['ok'] else 1


if __name__ == '__main__':
    raise SystemExit(main())
