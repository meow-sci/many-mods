# Pre Game

A space center on Earth to walk, drive and launch from, and the foundations for missions, goals and unlocks in
Kitten Space Agency. Mod id `pre-game`; releases are tagged `pre-game-1.N.0`.

## Install

Install StarMap 0.5.4 or later and [Zoomies](../zoomies/README.md) alongside Pre Game. Enable `pre-game` and `zoomies` in KSA.
Zoomies supplies rover driving for the complex's golf carts and ready-made designs. Pre Game adds the three cart liveries
and the launch complex. [Moar Lights](../moar-lights/README.md) is an optional native asset package.

## Launch complex

- The **Planetary Science & Space Propulsion Systems** (PSSPS) complex stands near Cape Canaveral.
  It has Mission Control, Astronaut Hall, Science Center, a VAB, launch pad LC-1,
  a ground station, rover proving grounds and an engine test site. Kittens can walk the grounds and drive the three lifted golf carts
  parked at the plaza in Hunter, Polaris and Banjo liveries.
- Build a craft floating inside the VAB, then launch it onto the crawler wherever it stands along the railway.
  Roll the crawler to the pad at any time compression or lift off once clear of the VAB.
- To launch a rover near the test track, choose **Jazzy Rover Proving Grounds** under Earth in the editor's launch panel.
- The floating Launch Complex button is visible by default. Click its rocket to open the map, visit places, roll the platform or turn the dish. **Mods > Launch Complex** toggles the floating button.

## Quick Vessel Switch

Open **Mods > Quick Vessel Switch** and add the vessels you want to cycle through. With the window's toggle enabled,
the bracket keys cycle through the checked vessels. Disable the toggle to use the game's normal vessel cycling.

## For developers

Rules: [AGENTS.md](AGENTS.md). Design, contracts and tests: [docs/index.md](docs/index.md).

```sh
dotnet build mods/zoomies/Zoomies.slnx -c Release
dotnet build mods/pre-game/PreGame.slnx -c Release
dotnet run -c Release --no-build --project mods/pre-game/tests/PreGame.Architecture.Tests
python3 mods/pre-game/tools/check-stage.py artifacts/stage/pre-game
```
