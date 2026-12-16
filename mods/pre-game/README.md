# pre-game

What Kitten Space Agency still lacks to be played through as a game: missions, goals and unlocks, and until the game has
them, the things those need. The first of them is **rovers**: wheels, soil, suspension and motors to drive on other
worlds. Mod id `pre-game`; releases are tagged `pre-game-1.N.0`. Requires StarMap 0.5 or later.

The rover parts are in the editor's Rovers category (wheels, hub motors, suspensions, rover cores, batteries, bodies and
a camera mast) and go on any body, a fuel tank, a panel or a strut as well as our own.

## Driving

- **W / S** set the speed up and down; let go and the rover keeps it. **Shift** changes it three times as fast, **X** brakes
  to zero, **A / D** steer, **T** switches the rover on and off.
- The HUD beside the navball shows speed, set speed, turn and lamps for brake, slip, wheels in the air, power and the clock.
  Click or drag its bar to set a speed.
- Wheels sink and slip in soft soil and climb what they can. A rover that loses wheels drives on with the rest.
- **Mods > Pre-game: Rovers** opens the rover window: drive, motor settings, wheels and power while driving; in the editor
  what the craft has and lacks as a rover, and ready-made rovers to load.
- Each motor's top speed and how fast it speeds up can be set while driving and in the editor; they are kept in designs.
  Power, limit, set speed and ride height are kept in your saves.
- Boulders are only solid when the game's experimental Enable Collisions setting is on; the rover window shows it and can
  turn it on.

Other mods can add wheels and motors in part XML alone: see [docs/rovers/making-parts.md](docs/rovers/making-parts.md).

Not finished yet: dust and tracks, ground flattening under heavy rovers, and the final art of the parts.

## Time compression

Time compression always works at the speed you choose. Only while a rover really drives does the clock run slower,
and it speeds up again by itself as soon as the rover stands. A rover that is off, parked, or not on the ground costs
nothing, so orbits run as fast as ever.

## When the game catches up

Everything here is a stopgap. When KSA gets its own rovers, ours hand over to them and your craft keep working.

## For developers

Rules: [AGENTS.md](AGENTS.md). Design, contracts and tests: [docs/index.md](docs/index.md).

```sh
dotnet build mods/pre-game/PreGame.slnx -c Release
dotnet run -c Release --no-build --project mods/pre-game/tests/PreGame.Architecture.Tests
python3 mods/pre-game/tools/check-stage.py artifacts/stage/pre-game
```
