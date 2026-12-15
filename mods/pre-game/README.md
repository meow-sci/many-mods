# pre-game

What Kitten Space Agency still lacks to be played through as a game: missions, goals and unlocks, and until the game has
them, the things those need. The first of them is **rovers**: wheels, soil, suspension and motors to drive on other
worlds. Mod id `pre-game`; releases are tagged `pre-game-1.N.0`. Requires StarMap 0.5 or later.

Not playable yet: the rover parts are in the editor's Rovers category (wheels, hub motors, suspensions, rover cores,
batteries, bodies and a camera mast) and go on any body, a fuel tank, a panel or a strut as well as our own. They carry
their mass, power and control; driving comes next.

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
