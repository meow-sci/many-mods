#!/usr/bin/env python3
"""A live flight of the camera round a glowing capsule, to look at in the game's window.

    python flythrough.py [--instance <name>] [--world titan|earth|triton] [--loops <n>] [--check]

Two minutes a loop: from close beside the craft out to 60 radii and back, round its front, into the trail behind it and
along the trail's inside for 30 seconds, then out to the side again. The pictures of a scenario are single moments; the
flight shows what they hide, a change that pops between two distances or two angles.

It needs a running game with a controlled `simple-capsule-1` (`harness/ksa-agent --mod sky-fawkes launch --build`, then
`call vehicle.spawn save=simple-capsule-1 id=Craft replace=true`). It holds the capsule in an entry over the world,
resets the mod's settings and moves the camera through the bridge's own socket, more often than the frames come, so
the motion is smooth. --check flies nothing: it prints how far the camera is from the trail's middle line on the leg
inside it and fails when that is more than the capsule's radius.
"""
import argparse
import json
import math
import os
import socket
import sys
import threading
import time

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', '..'))
WORLDS = {'titan': ('Titan', 275000, 6000), 'earth': ('Earth', 60000, 7000), 'triton': ('Triton', 1500, 6000)}
RADIUS, BODY = 3.31, 1.15     # metres: the camera's unit of distance (the capsule's bounding radius), and its body radius


def wake(distance, side, up):
    """A place in the trail: radii behind the craft, metres to the side of the trail's middle line and above it."""
    r = distance * RADIUS
    return -180 + math.degrees(math.asin(side / r)), math.degrees(math.asin(up / r)), distance


# Seconds, azimuth, elevation, distance in radii. Azimuth 0 looks at the craft from ahead, 180 from behind.
KEYS = [(0, 70, 12, 3.4), (3, 70, 12, 3.4), (23, 70, 12, 60), (26, 70, 12, 60), (34, 70, 12, 12), (40, 35, 12, 9),
        (46, 2, 8, 6), (50, 0, 6, 6), (57, -45, 12, 7), (64, -110, 12, 9), (71, -170, 5, 12), (75, *wake(11, 0, 0)),
        (87, *wake(2.4, 0, 0)), (90, *wake(2.4, 0, 0)), (95, *wake(3.6, .5, .2)), (100, *wake(5.5, -.3, .5)),
        (105, *wake(8, .2, -.4)), (112, -215, 10, 7), (120, -290, 12, 3.4), (123, -290, 12, 3.4)]
INSIDE = (75, 105)            # seconds between which the camera is inside the trail


def at(t):
    """The camera at a time: a smooth curve through the keys that does not overshoot them."""
    times = [k[0] for k in KEYS]
    i = max(0, min(len(KEYS) - 2, next((j for j in range(len(times) - 1) if t < times[j + 1]), len(times) - 2)))
    places = [(k[1], k[2], math.log(k[3])) for k in KEYS]
    h = times[i + 1] - times[i]
    s = min(max((t - times[i]) / h, 0), 1)

    def slope(j, axis):
        if j in (0, len(times) - 1):
            return 0.0
        left = (places[j][axis] - places[j - 1][axis]) / (times[j] - times[j - 1])
        right = (places[j + 1][axis] - places[j][axis]) / (times[j + 1] - times[j])
        return 0.0 if left * right <= 0 else 2 * left * right / (left + right)

    out = []
    for axis in range(3):
        m0, m1 = slope(i, axis) * h, slope(i + 1, axis) * h
        p0, p1 = places[i][axis], places[i + 1][axis]
        out.append((2 * s**3 - 3 * s * s + 1) * p0 + (s**3 - 2 * s * s + s) * m0 + (3 * s * s - 2 * s**3) * p1 + (s**3 - s * s) * m1)
    return out[0], out[1], math.exp(out[2])


def off(t):
    """Metres from the middle line of the trail, and metres behind the craft."""
    azimuth, elevation, distance = at(t)
    a, e, r = math.radians(azimuth + 180), math.radians(elevation), distance * RADIUS
    back = r * math.cos(e) * math.cos(a)
    return math.sqrt(max(r * r - back * back, 0)), back


def check():
    """The leg inside the trail stays within the capsule's radius of its middle line, behind the craft."""
    worst, nearest, farthest = 0.0, 1e9, 0.0
    t = float(INSIDE[0])
    while t <= INSIDE[1]:
        beside, back = off(t)
        worst, nearest, farthest = max(worst, beside), min(nearest, back), max(farthest, back)
        t += 0.05
    ok = worst <= BODY and nearest > 0
    print(f'inside the trail from {INSIDE[0]} to {INSIDE[1]} s: at most {worst:.2f} m from its middle line '
          f'(the capsule\'s radius is {BODY} m), {nearest:.1f} to {farthest:.1f} m behind the craft: {"PASS" if ok else "FAIL"}')
    return ok


class Line:
    """One connection to the bridge."""

    def __init__(self, endpoint):
        self.endpoint = endpoint
        self.socket = socket.create_connection((endpoint['host'], endpoint['port']))
        self.socket.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
        self.file = self.socket.makefile('r', encoding='utf-8')
        self.count = 0

    def call(self, method, **params):
        self.count += 1
        request = {'id': self.count, 'token': self.endpoint['token'], 'method': method, 'params': params, 'timeoutMs': 30000}
        self.socket.sendall((json.dumps(request) + '\n').encode())
        answer = json.loads(self.file.readline())
        if not answer.get('ok'):
            raise SystemExit(f'{method}: {json.dumps(answer)[:600]}')
        return answer.get('result')


def fly(endpoint, loops, lines=6):
    start, total, count, failed = time.perf_counter(), KEYS[-1][0], [0], []

    def run():
        try:
            line = Line(endpoint)
            while not failed:
                t = time.perf_counter() - start
                if t >= total * loops:
                    break
                azimuth, elevation, distance = at(t % total)
                line.call('camera.orbit', frame='Chase', azimuth=azimuth, elevation=elevation, distanceRadii=distance)
                count[0] += 1
        except (SystemExit, OSError) as error:
            failed.append(str(error))

    threads = [threading.Thread(target=run) for _ in range(lines)]
    for thread in threads:
        thread.start()
        time.sleep(0.011)
    for thread in threads:
        thread.join()
    print(f'{count[0] / (time.perf_counter() - start):.0f} camera moves a second', failed[:1] or '')
    return not failed


def main():
    parser = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    parser.add_argument('--instance', default=os.environ.get('KSA_AGENT_INSTANCE', 'default'))
    parser.add_argument('--world', default='titan', choices=sorted(WORLDS))
    parser.add_argument('--loops', type=int, default=1)
    parser.add_argument('--check', action='store_true', help='only check the leg inside the trail; no game needed')
    args = parser.parse_args()
    if not check():
        return 1
    if args.check:
        return 0
    path = os.path.join(ROOT, '.harness', 'instances', args.instance, 'agent-bridge', 'endpoint.json')
    if not os.path.exists(path):
        raise SystemExit(f'no running game for instance "{args.instance}" ({path})')
    with open(path, encoding='utf-8') as file:
        endpoint = json.load(file)
    line = Line(endpoint)
    body, altitude, speed = WORLDS[args.world]
    line.call('skyfawkes.settings', reset=True)
    line.call('bridge.pacing', fps=60, idleFps=60)
    line.call('vehicle.place', body=body, latitude=0, localSolarTime=0, altitude=altitude, speed=speed, flightPathAngle=-2,
              attitude='retrograde', pitch=0, hold='state')
    line.call('camera.orbit', frame='Chase', azimuth=KEYS[0][1], elevation=KEYS[0][2], distanceRadii=KEYS[0][3])
    line.call('bridge.wait', seconds=7)
    state = line.call('skyfawkes.state')
    gas = (state.get('controlled') or {}).get('gas') or {}
    print(f'start {time.strftime("%H:%M:%S", time.gmtime())}Z: box {gas.get("cells")} cells, {state["renderer"]["streamers"]} streamers', flush=True)
    return 0 if fly(endpoint, args.loops) else 1


if __name__ == '__main__':
    sys.exit(main())
