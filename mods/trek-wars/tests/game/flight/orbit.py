"""Fly the stock Enterprise save through the local KSA test bridge. Run from repo root."""
import argparse
import json
import socket
import time
from pathlib import Path

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--instance', default='twglow')
parser.add_argument('--out', type=Path, default=Path('.harness/out/enterprise'))
parser.add_argument('--landing', action='store_true', help='Fly a short hop and land instead of going to orbit')
parser.add_argument('--crew', action='store_true', help='Fill all four saucer seats using KSA crew assignment')
args = parser.parse_args()
out = args.out.resolve()
out.mkdir(parents=True, exist_ok=True)
endpoint = Path('.harness/instances') / args.instance / 'agent-bridge/endpoint.json'
ep = json.loads(endpoint.read_text(encoding='utf-8-sig'))
sock = socket.create_connection(('127.0.0.1', ep['port']), 40)
reader = sock.makefile('rb')
samples = []
craft = 'TWtest'


def call(method, **params):
    request = dict(id=1, token=ep['token'], method=method, params=params, timeoutMs=35000)
    sock.sendall((json.dumps(request)+'\n').encode())
    reply = json.loads(reader.readline())
    if not reply['ok']:
        raise RuntimeError(reply['error'])
    return reply['result']


def speed(value):
    call('time.set', speed=value)


def advance(seconds):
    call('time.advance', seconds=seconds)


def engine(on, throttle=1):
    call('vehicle.engine', id=craft, on=on, throttle=throttle)


def helm(**params):
    return call('test.helm', id=craft, **params)


def shot(name, az, el, dist, fov):
    call('camera.orbit', target=craft, frame='Surface', azimuth=az, elevation=el,
         distance=dist, fieldOfView=fov)
    call('capture.screenshot', path=str(out/(name+'.png')), warmFrames=24)


def sample(event):
    d = helm()
    d['event'] = event
    samples.append(d)
    print(json.dumps(d), file=log, flush=True)
    assert d['authority']=='Full' and d['parts']==12 and d['parent']=='Earth', d
    if event!='surface':
        assert d['helm']==[0, 1, 0] and d['roll']=='Up'
    assert d['seats']==4 and d['crew']==(4 if args.crew else 0)
    if args.crew:
        assert d['commandPod']=='Able' and d['localAuthority']=='Full' and d['shortages']==0, d
    return d


def report(d):
    orbit = d['orbit']
    print(d['event'], d['simTime'], d['altitude'], d['speed']['inertial'],
          orbit['periapsisAltitude'], orbit['apoapsisAltitude'], d['pro'],
          d['attitude']['noseEnu'][2], flush=True)


def until(label, done, warp=6, timeout=200):
    d = sample(label)
    start = last = d['simTime']
    deadline = time.monotonic()+240
    speed(warp)
    try:
        while not done(d):
            if d['simTime']-start > timeout or time.monotonic() > deadline:
                raise TimeoutError(label)
            time.sleep(.06)
            d = sample(label)
            if d['simTime']-last >= 30:
                report(d)
                last = d['simTime']
    finally:
        speed(0)
    d = sample(label)
    report(d)
    return d


def prepare(wait):
    speed(0)
    call('vehicle.spawn', save='USS_Enterprise_NCC_1701', source='saved', id=craft, replace=True, body='Earth', site='GSC ELA-4')
    empty = helm()
    assert empty['seats']==4 and empty['crew']==0
    if args.crew:
        assert helm(fillCrew=True)['crew']==4
    call('time.advance', seconds=wait, speed=4)
    pad = sample('surface')
    assert pad['surfaceSpeed'] < .5 and pad['up'] < 2
    assert pad['sequence']==0 and pad['radarAltitude'] < 60
    assert not pad['VTOL'] and not pad['Nacelles']
    # Keep the bow as the FC reference for lift, forward burns and coasting.
    controls = helm(helm='Nacelles', track='Ahead')
    assert controls['sensor'].endswith('VTOL lift bank') and controls['bridge'].endswith('Nacelle drive')
    call('vehicle.stage', id=craft)
    return pad


def landing():
    pad = prepare(28)
    engine(True, .48)
    advance(2.1)
    report(sample('hop'))
    engine(False)
    advance(2.3)
    d = sample('descent')
    assert d['radarAltitude'] > pad['radarAltitude'] + 20
    start = d['simTime']
    last = None
    speed(1)
    try:
        while d['simTime']-start < 45:
            height = d['radarAltitude']-pad['radarAltitude']
            vertical = d['speed']['vertical']
            if height < .17 and vertical > -1.6:
                break
            # Approach the pad slowly using throttle alone.
            aim = -min(7, max(.55, height*.65))
            throttle = round(min(.8, max(.035, (9.78+2*(aim-vertical))/38.42)), 3)
            if throttle != last:
                engine(True, throttle)
                last = throttle
            time.sleep(.04)
            d = sample('descent')
        else:
            raise TimeoutError('descent')
        engine(False)
    finally:
        speed(0)
    call('time.advance', seconds=8, speed=3)
    d = sample('touchdown')
    report(d)
    assert abs(d['radarAltitude']-pad['radarAltitude']) < 1
    assert d['parts']==12 and d['attitude']['noseEnu'][2] > .999 and d['surfaceSpeed'] < .3
    shot('Touchdown', 138, -6, 390, 33)
    print('PASS', len(samples), 'landing samples')


def orbit():
    prepare(10)
    engine(True)
    early = until('lift', lambda d: d['radarAltitude'] > 500, 2)
    assert early['VTOL'] and not early['Nacelles'] and early['sequence']==1
    shot('Liftoff', 125, -7, 390, 31)
    shot('Jets', 137, 28, 382, 34)
    until('lift', lambda d: d['orbit']['apoapsisAltitude'] > 355000, 6, 120)
    engine(False)
    helm(VTOL=False)
    advance(.25)
    call('vehicle.stage', id=craft)
    advance(.25)
    stage = sample('handoff')
    assert stage['sequence']==2 and not stage['VTOL'] and stage['Nacelles']
    assert stage['target']=='Ahead'
    coast = until('coast', lambda d: d['speed']['vertical'] < 948, 8)
    assert coast['ahead'] < .5 and not coast['air']['inAtmosphere']
    engine(True)
    until('insertion', lambda d: d['speed']['inertial'] >= 7400)
    shot('Insertion', 47, -20, 414, 32)
    until('insertion', lambda d: d['speed']['inertial'] >= 7690, 1, 20)
    engine(False)
    advance(1)
    cutoff = sample('cutoff')
    report(cutoff)
    assert cutoff['orbit']['periapsisAltitude'] > cutoff['air']['atmosphereHeight']
    assert cutoff['orbit']['eccentricity'] < .05
    assert min(d['attitude']['noseEnu'][2] for d in samples) > .999
    assert max(d['ahead'] for d in samples if d['event']=='insertion') < .5
    shot('Orbit', 145, -22, 408, 30)
    for name in ('Retrograde', 'Prograde'):
        helm(track=name)
        target = 180 if name=='Retrograde' else 0
        until(name, lambda d: abs(target-d['pro']) < .5, 1, 35)
        advance(2)
        lock = sample(name+' hold')
        report(lock)
        assert abs(target-lock['pro']) < 1 and lock['mode']=='Auto'
        if name=='Retrograde':
            engine(True, .05)
            advance(3)
            engine(False)
            advance(.5)
            trim = sample('trim')
            report(trim)
            assert trim['speed']['inertial'] < lock['speed']['inertial']-4
            assert trim['pro'] > 179
    assert lock['orbit']['periapsisAltitude'] > lock['air']['atmosphereHeight']
    assert lock['attitude']['noseEnu'][2] > .999
    print('PASS', len(samples), 'samples', flush=True)


with (out/('landing.jsonl' if args.landing else 'flight.jsonl')).open('w', encoding='utf8') as log:
    try:
        if args.landing:
            landing()
        else:
            orbit()
    finally:
        speed(0)
        reader.close()
        sock.close()
