"""Suspension corners and hub motors of the Baja trucks: the frame both trucks share (details: baja_truck_earth.py,
baja_truck_mars.py).

A corner has the sub-parts of the existing ones (Base, UpperArm, LowerArm, Upright, SpringUpper, SpringLower, Coil,
TieRod), a motor Stator and Rotor. build() returns {name: Shape} in the corner's frame, motor() in the motor's own frame
(Y 0 = the face on the upright, Y length = the wheel's hub face)."""
from baja_truck_detail import Solid
from baja_truck_earth import EarthDetail, motor_earth
from baja_truck_kit import Z
from baja_truck_mars import MarsDetail, motor_mars
from geo import V


class Corner:
    def __init__(self, truck, kin):
        self.t, self.k, self.q = truck, kin, kin.q
        q = self.q
        piv = {'Base': V(0, 0, 0), 'UpperArm': q['upperHinge'], 'LowerArm': q['lowerHinge'],
               'Upright': V(kin.hub.x, q['upperBall'].y, 0), 'SpringUpper': q['springTop'], 'SpringLower': q['springBottom'],
               'Coil': q['springTop'], 'TieRod': q['tieInner']}
        self.s = {k: Solid(v) for k, v in piv.items()}
        for s in self.s.values():
            s.painted = True
        self.H = truck['padHeight']
        self.ds = (q['springBottom'] - q['springTop']).normalized()
        self.lmin, self.L0, self.lmax = kin.lengths

    def E(self, h, y, z=0.):
        return V(h - self.H, y, z)

    def on_arm(self, hinge, u, n=0., z=0.):
        """Point at fraction u of an arm, n above its line, z across."""
        return self.q[hinge] + self.k.arm * u + self.k.n * n + Z * z

    def build(self):
        for f in (self.base, self.lower, self.upper, self.upright, self.spring, self.tierod):
            f()
        return self.s


class Earth(EarthDetail, Corner):
    pass


class Mars(MarsDetail, Corner):
    pass


def motor(truck):
    return (motor_earth if truck['name'].startswith('Earth') else motor_mars)(truck)


def build(truck, kin):
    return (Earth if truck['name'].startswith('Earth') else Mars)(truck, kin).build()
