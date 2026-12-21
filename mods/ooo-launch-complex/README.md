# One Way Works Spaceport

Explore One Way Works Spaceport (OWW) on Earth, walk its grounds, drive its carts and launch craft. One Way Works Spaceport also lays
the foundations for missions, goals and unlocks in Kitten Space Agency. Mod id `ooo-launch-complex`; releases are tagged
`ooo-launch-complex-1.N.0`.

## Install

Install StarMap 0.5.4 or later, [Out of Options Rovers (Core)](../ooo-rovers-core/README.md) and [Out of Alignment Rovers](../ooo-rovers/README.md) alongside One Way Works Spaceport. Enable `ooo-launch-complex`, `ooo-rovers-core` and `ooo-rovers` in KSA.
The core supplies rover driving for the complex's golf carts and ready-made designs, while the official rover pack supplies their shared running gear. One Way Works Spaceport adds the three cart liveries
and the launch complex. [Out of Power Systems](../ooo-electrics/README.md) is an optional native asset package.

## Launch complex

- **One Way Works Spaceport** stands near Cape Canaveral.
  It has Mission Control, Astronaut Hall, Science Center, a VAB, launch pad LC-1,
  a ground station, rover proving grounds and an engine test site. Kittens can walk the grounds and drive the three lifted golf carts
  parked at the plaza in Hunter, Polaris and Banjo liveries.
- Build a craft floating inside Simon’s Shed (the VAB), then launch it onto the crawler wherever it stands along the railway.
  Roll the crawler to OWW LC-1 at any time compression or lift off once clear of the VAB. The native launch menus retain the location names Meow Space Center VAB and Meow Space Center LC-1.
- To launch a rover near the test track, choose **Jazzy Rover Proving Grounds** under Earth in the editor's launch panel.
- The floating Launch Complex button is visible by default. Click its rocket to open the map, visit places, roll the platform or turn the dish. **Mods > One Way Works Spaceport** opens or closes the HUD. The Settings popup controls the floating button and kitten information HUD and resets their layouts. Drag the kitten's name or resize its lower-right corner to adjust that HUD.

## Quick Vessel Switch

Open the Quick Vessel Switch column in the spaceport HUD and add the vessels you want to cycle through. With the window's toggle enabled,
the bracket keys cycle through the checked vessels. Disable the toggle to use the game's normal vessel cycling.

## For developers

Rules: [AGENTS.md](AGENTS.md). Design, contracts and tests: [docs/index.md](docs/index.md).

```sh
dotnet build mods/ooo-rovers-core/OutOfOptions.slnx -c Release
dotnet build mods/ooo-launch-complex/OutOfOptions.LaunchComplex.slnx -c Release
dotnet run -c Release --no-build --project mods/ooo-launch-complex/tests/OutOfOptions.LaunchComplex.Architecture.Tests
python3 mods/ooo-launch-complex/tools/check-stage.py artifacts/stage/ooo-launch-complex
```
