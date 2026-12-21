#!/usr/bin/env python3
"""Writes the ready golf cart crafts from the One Way Works Spaceport bodies and shared OutOfOptions running gear
(docs/complex/integration.md, "Carts"): the body as the root, and on each side two hidden corners (the front pair steers),
a hidden hub motor on each and a cart wheel on each motor, the hubs where art/complex/cart_parts.md puts them.

    python3 mods/ooo-launch-complex/tools/make-cart-craft.py

Uses the craft writer in OutOfOptions (part axes +X up, +Y right, +Z forward)."""
import importlib.util
from pathlib import Path

MOD = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('vehicles', MOD.parent / 'ooo-rovers-core/tests/game/make-part-vehicles.py')
V = importlib.util.module_from_spec(spec)
spec.loader.exec_module(V)
V.PARTS.update(V.our_parts(MOD / 'assets/PreGameCarts.xml'))
V.PARTS.update(V.our_parts(MOD.parent / 'ooo-rovers/assets/OutOfOptionsCartGear.xml'))

C = 'PreGame_Cart_'
GEAR = 'OutOfOptions_Rover_Cart_'
HUB_X, HUB_Y, FRONT_Z, REAR_Z = 0.18, 0.43, 0.56, -0.58   # cart_parts.md: hubs 0.18 up, 0.43 out, 0.56 ahead, 0.58 behind
CORNER_HUB, MOTOR = 0.05, 0.02                              # Hub and motor reach (OutOfOptionsCartGear.xml)


def build(name='GolfCart', body='Body'):
    c = V.Craft(name, C + body)
    for z, corner in ((FRONT_Z, 'CornerFront'), (REAR_Z, 'CornerRear')):
        for right in (True, False):
            turn = V.I if right else V.FLIP
            s = 1 if right else -1
            mount = [HUB_X, s * (HUB_Y - CORNER_HUB - MOTOR), z]
            k = c.surface(c.root, GEAR + corner, 'Mount', mount, turn)
            hub = V.add(mount, V.apply(turn, [0, CORNER_HUB, 0]))
            m = c.stack(k, 'Hub', GEAR + 'Motor', 'Inner', hub, turn)
            c.stack(m, 'Outer', GEAR + 'Wheel', 'Hub', V.add(hub, V.apply(turn, [0, MOTOR, 0])), turn)
    return c


if __name__ == '__main__':
    for name, body in (('GolfCart', 'Body'), ('GolfCartBlue', 'BodyBlue'), ('GolfCartPink', 'BodyPink')):
        out = build(name, body).write(MOD / 'assets/Vehicles')
        print('wrote', MOD / 'assets/Vehicles' / out.name)
