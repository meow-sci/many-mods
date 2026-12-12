# The Dish

The 64 m CSIRO Parkes radio telescope, full size, as a vehicle part. It is bigger than your rocket. It is bigger than
any rocket. There is a 2 m one too, for rockets. Mod id `the-dish`; releases are tagged `the-dish-1.N.0`. Requires StarMap 0.5 or later.

## Use

1. In the vehicle editor open the **The Dish** category, pick **Parkes** (64 m, 20 t) or **Parkes (2m)** (120 kg)
   and stack it on something. It snaps on by its tower's foot, or
   start a craft with it: the tower has a control room, so a dish flies alone. The big one is in **Capsules** too.
2. It is a real antenna: the big one reaches a ground station from 6.68 AU, the 2 m one from 1.67 AU, and both relay for
   your other craft.
3. It turns. Left alone it follows its signal: the next hop home, or a craft it relays for when home is below its
   horizon. Like the real one it cannot look lower than 30 degrees above its horizon.

Right-click the dish (or open its details) for **Track**, **Stow** (straight up) and **Manual** with its two sliders.
**Mods > The Dish** opens the same controls with the link, the battery and **Real Parkes speed** (24 degrees a minute round, 10 tilting) for the patient.

## Fly the telescope

The tower of the big one is a fuel tank from floor to ceiling, and its foot feeds engines. Add engines and solar panels
and it is a spacecraft. The button **Make a Orbital Parkes in Editor** in the Mods menu's **The Dish** window opens the
vehicle editor with one built, ready to launch; a craft you have in the editor already stays, and the new one is put
beside it. To build it yourself:

1. Start a craft with **Parkes**. Take the engine plate `EnginePlate1WDouble3WA`, turn it over while you
   hold it (A or D, twice) so that its engine nodes look down, and snap it on the tower's foot.
2. Put four **LR91 Sea** on the plate's outer nodes and two **LR91 Vac** on the middle ones, the Vac in the second
   sequence. The tank fills itself for them. Spread them under the tower with the translate tool; they keep their fuel.
3. Stick solar panels on the tower's wall. The battery is built in, a generator is not.

To fly it, either way:

1. Go straight up, at about 70 m/s in the thick air: faster only burns fuel on drag. Lean over from 25 km, and start the
   second sequence at 45 km.
2. Untick **Active** on the four Sea engines when the craft is down to 125 t. Nearly empty, even their lowest throttle
   breaks the dish. The two Vac do the rest.
3. In orbit, deploy the solar panels.

## Good to know

- The 2 m one is the same telescope, shrunk: same model, relay, battery, control room, lights and controls, a quarter of
  the range and no fuel tank. The next three points are about the big one.
- True size, not true weight: 20 t empty, because the real thing is over a thousand. The game's default rocket lifts it off, not far:
  at 45 m/s the drag eats the spare thrust, and the boosters burn out 2 km up.
- 64 metres of drag at the wrong end of a rocket will flip it. Keep the attitude hold on, and bring more rocket.
- A craft this wide breaks at 5 g, as any craft that size does.
- Under power in the air a dish stows itself, whatever its mode.
- The pointing is for show: the game's antennas reach the same in every direction.
- Relaying takes 20 kW. The battery holds 120 kWh, six hours of it; no stock solar panel comes close, so bring power for
  more.
- Modes and angles are kept in game saves. Saved craft need the mod to load.

A fan-made model, built from scratch from public figures and photos. Not affiliated with CSIRO.

Developer docs: [docs/index.md](docs/index.md).
