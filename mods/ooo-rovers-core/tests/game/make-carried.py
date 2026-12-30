#!/usr/bin/env python3
"""Writes pg-dual-control (lander can on a Hauler) and tests/game/vehicles/pg-carried: a small rocket (engine, one 1 m tank) carrying a complete Scout on its top,
for the review scenario `carried` (a craft that carries a rover keeps its own keys; the rover drives once it stands on
the ground by itself). Part axes +X up, as in make-part-vehicles.py.

    python3 mods/ooo-rovers-core/tests/game/make-carried.py
"""
import importlib.util
from pathlib import Path

MOD = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('rm', MOD.parent / 'ooo-rovers/tools/make-ready-made.py')
rm = importlib.util.module_from_spec(spec)
spec.loader.exec_module(rm)
pv = rm.pv
ENGINE = 'CorePropulsionA_Prefab_EngineA2'
pv.PARTS[ENGINE] = {'subparts': pv.stock_subparts(ENGINE), 'connectors': ['_connector2']}


class Shifted(pv.Craft):
    """Parts made while `shift` is set sit that far from where they are asked for."""
    shift = None

    def part(self, pid, at, turn, parent):
        return super().part(pid, pv.add(at, self.shift) if self.shift else at, turn, parent)


def carried():
    c = Shifted('pg-carried', rm.TANK)
    c.stack(c.root, '_connector18', ENGINE, '_connector2', [-0.5 - 1.17, 0, 0])
    # The Scout's chassis on the tank's top: its Bottom connector (0.1 below its origin) on the tank's +X end.
    c.shift = [0.6, 0, 0]
    chassis = c.stack(c.root, '_connector17', rm.R + 'ChassisS', 'Bottom', [0, 0, 0])
    tank = c.root
    c.root = chassis
    rm.scout(c)
    c.root = tank
    c.shift = None
    return c


def dual_control():
    lander = 'CoreCommandB_Prefab_SmallLanderA'
    pv.PARTS[lander] = pv.stock_part(lander)
    c = rm.frame_l('pg-dual-control', (1.2, 0, -1.2), False)
    c.stack(c.root, 'Top', lander, '_connector1', [0.08 + 0.8341, 0, -0.0042])
    return c


if __name__ == '__main__':
    dual_control().write(MOD / 'tests/game/vehicles')
    craft = carried().write(MOD / 'tests/game/vehicles')
    print(f'{craft.name}: {craft.next - 1} ids')
