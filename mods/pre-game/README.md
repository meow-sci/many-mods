# pre-game

What Kitten Space Agency still lacks to be played through as a game: missions, goals and unlocks, and until the game has
them, the things those need. Two exist: **rovers** (wheels, soil, suspension and motors to drive on other worlds) and the
**launch complex** (a space center on Earth to walk and drive through). Mod id `pre-game`; releases are tagged `pre-game-1.N.0`. Requires StarMap 0.5 or later.

The rover parts are in the editor's Rovers category (wheels, hub motors, suspensions, rover cores, batteries, bodies and
a camera mast) and go on any body, a fuel tank, a panel or a strut as well as our own.

## Driving

- **W / S** set the speed up and down with a half-second pause at zero before reversing. Let go and the rover keeps its set speed. **Shift** changes it three times as fast, **X** brakes
  to zero, **A / D** steer, **Q / E** crab, **J / L** turn on the spot, **I / K** ride lower or higher, **Space** brakes,
  **T** switches the rover on and off. On a rocket the rover leaves the rocket its keys until it stands on its own wheels.
- The HUD beside the navball shows speed, set speed, turn and lamps for brake, slip, wheels in the air, power and the clock.
  Click or drag its bar to set a speed. Click **Brake** on the gauge to set it to zero.
- **Reset** in the rover HUD clears stuck wheel and drive state, lifts the rover about half a metre and lets it settle back onto its wheels.
- **Mods > Rover Physics Tuning** adjusts lateral terrain grip, grip response and steering at speed for the Earth, Moon or Mars profile. Changes apply live for the session.
- Wheels sink and slip in soft soil and climb what they can. A rover that loses wheels drives on with the rest.
- **Mods > Pre-game: Rovers** opens the rover window: drive, motor settings, wheels and power while driving; in the editor
  what the craft has and lacks as a rover, its forward arrow, and seven ready-made rovers to load (the Moon Buggy and the
  Dune Runner seat two kittens in their own rover seats). Steering mode, driving aids, range and tipping angles too.
- Each motor's top speed and how fast it speeds up can be set while driving and in the editor; they are kept in designs.
  Power, limit, set speed, ride height, steering mode and aids are kept in your saves.
- Two open rover seats in the Rovers category, a tube and webbing one and a bucket seat with a harness; kittens sit in
  them in helmets. Kittens in the seats add their weight. Out of power a rover rolls to a stop and drives again once charged.
- Boulders are only solid when the game's experimental Enable Collisions setting is on; the rover window shows it and can
  turn it on.

Other mods can add wheels and motors in part XML alone: see [docs/rovers/making-parts.md](docs/rovers/making-parts.md).

Open **Mods > Pre-game: Rovers** in the vehicle editor to load a bundled design. To install a design for the stock
**Vehicle Saves** and **Launch Existing Vehicle** menus, put its folder with `vehicle.xml` and `meta.toml` in the KSA
instance's `Vehicles` folder.

Not finished yet: dust, wheel tracks and the final art of the parts. Faults we know: [docs/known-issues.md](docs/known-issues.md).

## Launch complex

- The **Planetary Science & Space Propulsion Systems** (PSSPS) complex stands near Cape Canaveral.
  It has Mission Control, Astronaut Hall, Science Center, a VAB, launch pad LC-1,
  a ground station, rover proving grounds and an engine test site. Kittens can walk the grounds and drive the lifted golf carts
  parked at each facility in Hunter, Polaris and Banjo liveries.
- Build a craft floating inside the VAB. Launch it onto the crawler platform to roll it to the pad, at any time compression.
- To launch a rover near the test track, choose **Meow Space Center Rover Proving Grounds** under Earth in the editor's launch panel.
  The native menus still use the original Meow Space Center location names for compatibility with saves.
- **Mods > Launch Complex** opens its window: visit its places, roll the platform, turn the dish, or switch the whole complex off.

## Time compression

Time compression always works at the speed you choose. Only while a rover really drives does the clock run slower,
and it speeds up again by itself as soon as the rover stands. A rover that is off, parked, or not on the ground costs
nothing, so orbits run as fast as ever.

## Quick Vessel Switch

Open **Mods > Quick Vessel Switch** and add the vessels you want to cycle through. With the window's toggle enabled,
the bracket keys cycle through the checked vessels. Disable the toggle to use the game's normal vessel cycling.

## When the game catches up

Everything here is a stopgap. When KSA gets its own rovers, ours hand over to them and your craft keep working.

## For developers

Rules: [AGENTS.md](AGENTS.md). Design, contracts and tests: [docs/index.md](docs/index.md).

```sh
dotnet build mods/pre-game/PreGame.slnx -c Release
dotnet run -c Release --no-build --project mods/pre-game/tests/PreGame.Architecture.Tests
python3 mods/pre-game/tools/check-stage.py artifacts/stage/pre-game
```
