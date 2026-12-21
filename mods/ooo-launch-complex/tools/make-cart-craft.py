#!/usr/bin/env python3
"""Writes the ready golf cart crafts from the One Way Works Spaceport bodies and shared OutOfOptions running gear
(docs/complex/integration.md, "Carts"): the body as the root, and on each side two hidden corners (the front pair steers),
a hidden hub motor on each and a cart wheel on each motor, the hubs where art/complex/cart_parts.md puts them.

    python3 mods/ooo-launch-complex/tools/make-cart-craft.py

Uses the craft writer in OutOfOptions (part axes +X up, +Y right, +Z forward)."""
import importlib.util
from pathlib import Path
import xml.etree.ElementTree as ET

MOD = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('vehicles', MOD.parent / 'ooo-rovers-core/tests/game/make-part-vehicles.py')
V = importlib.util.module_from_spec(spec)
spec.loader.exec_module(V)
V.PARTS.update(V.our_parts(MOD / 'assets/PreGameCarts.xml'))
V.PARTS.update(V.our_parts(MOD.parent / 'ooo-rovers/assets/OutOfOptionsCartGear.xml'))

C = 'PreGame_Cart_'
GEAR = 'OutOfOptions_Rover_Cart_'
CART_CRUISE_SPEED = 10.0
CRUISE_FRACTION = .85                                       # MotorModel.NoLoadFall is .15
gear = ET.parse(MOD.parent / 'ooo-rovers/assets/OutOfOptionsCartGear.xml')
cart = ET.parse(MOD / 'assets/PreGameCarts.xml')
wheel_radius = float(gear.find(f'Part[@Id="{GEAR}Wheel"]/Components/OutOfOptionsWheel').get('Radius'))
CORNER_HUB = float(gear.find(f'Part[@Id="{GEAR}CornerFront"]/Connectors/Connector[@Key="Hub"]/Transform/Position').get('Y'))
MOTOR = float(gear.find(f'Part[@Id="{GEAR}Motor"]/Connectors/Connector[@Key="Outer"]/Transform/Position').get('Y'))


class CartCraft(V.Craft):
    def xml(self):
        # Each template carries its own motor overdrive; the shared motor
        # asset retains its standard rating for vehicles built from scratch.
        root = ET.fromstring(super().xml())
        no_load_speed = CART_CRUISE_SPEED / (CRUISE_FRACTION * wheel_radius)
        for motor in root.iter('PartRef'):
            if motor.get('InstanceOf') == GEAR + 'Motor':
                ET.SubElement(motor, 'OutOfOptionsMotorSettings', {
                    'InstanceOf': 'OutOfOptionsMotorSettings', 'Schema': '2', 'NoLoadSpeed': f'{no_load_speed:.8f}',
                })
        ET.indent(root, space='  ')
        return '<?xml version="1.0" encoding="utf-8"?>\n' + ET.tostring(root, encoding='unicode') + '\n'


def build(name='GolfCart', body='Body'):
    c = CartCraft(name, C + body)
    for axle in ('Front', 'Rear'):
        for side, turn in (('Right', V.I), ('Left', V.FLIP)):
            socket = f'Suspension{axle}{side}'
            position = cart.find(f'Part[@Id="{C + body}"]/Connectors/Connector[@Key="{socket}"]/Transform/Position')
            mount = [float(position.get(axis)) for axis in 'XYZ']
            k = c.stack(c.root, socket, GEAR + 'Corner' + axle, 'ChassisMount', mount, turn)
            hub = V.add(mount, V.apply(turn, [0, CORNER_HUB, 0]))
            m = c.stack(k, 'Hub', GEAR + 'Motor', 'Inner', hub, turn)
            c.stack(m, 'Outer', GEAR + 'Wheel', 'Hub', V.add(hub, V.apply(turn, [0, MOTOR, 0])), turn)
    return c


if __name__ == '__main__':
    for name, body in (('GolfCart', 'Body'), ('GolfCartBlue', 'BodyBlue'), ('GolfCartPink', 'BodyPink')):
        out = build(name, body).write(MOD / 'assets/Vehicles')
        print('wrote', MOD / 'assets/Vehicles' / out.name)
