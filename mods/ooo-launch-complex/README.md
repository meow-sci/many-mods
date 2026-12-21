# One Way Works Spaceport

Explore One Way Works Spaceport (OWW) near Cape Canaveral on Earth. Walk its grounds, drive its carts, build and launch
craft from the VAB, and put your rovers through their paces. One Way Works Spaceport also lays the foundations for future
missions, goals and unlocks in Kitten Space Agency.

![One Way Works Spaceport from the VAB](docs/media/screen1.webp)

## Explore the spaceport

- Walk through Mission Control, Astronaut Hall, Science Center, Simon's Shed (the VAB), OWW LC-1, the ground station,
  Jazzy Rover Proving Grounds and the engine test site.
- Drive any of the three lifted golf carts parked at the plaza in Hunter, Polaris and Banjo liveries. Contextual kitten
  controls show nearby facilities, movement keys and exact-seat boarding and exit actions.
- Explore the site at night under its integrated lighting.

![The spaceport at sunset](docs/media/screen2.webp)

## Build and launch

Build a craft floating inside Simon's Shed, then launch it onto the crawler wherever it stands along the railway. Roll
the crawler to OWW LC-1 at any time compression, or lift off once clear of the VAB. The native launch menus retain the
location names Meow Space Center VAB and Meow Space Center LC-1.

![Rocket inside Simon's Shed](docs/media/screen3.webp)

![Kitten overlooking the launch pad from Mission Control](docs/media/screen4.webp)

![Rocket on the crawler beside the service tower](docs/media/screen5.webp)

## Spaceport controls

The floating Launch Complex button is visible by default. Click its rocket to open the resizable site map, visit places,
filter or switch vehicles, spawn a named kitten, teleport a kitten on EVA, roll the platform or turn the dish. Use the
map to choose a blank, saved or ready-made rover and its launch site, then take control of the launched vehicle.

Aim the Parkes dish, stow it, track the controlled vessel with live acquisition status or toggle its lights from the
map's Dish button. Watch the pad, Mission Control or the dish in independent movable camera windows with shared
arrangement and reset controls.

**Mods > One Way Works Spaceport** opens or closes the HUD. The Settings popup controls the floating button and kitten
information HUD and resets their layouts. Drag the kitten's name or resize its lower-right corner to adjust that HUD.

![Launch complex map and controls visible from orbit](docs/media/screen6.webp)

## Jazzy Rover Proving Grounds

Test your rover on banked trials, ten hill and crater strips with 140 added rocks, and two stunt ramps with wide fence
openings and clear landing corridors. Choose **Jazzy Rover Proving Grounds** under Earth in the editor's launch panel
to launch a rover near the test track.

![Jazzy Rover Proving Grounds entrance sign](docs/media/screen7.webp)

## Quick Vessel Switch

Open the Quick Vessel Switch column in the spaceport HUD and add the vessels you want to cycle through. With the window's
toggle enabled, the bracket keys cycle through the checked vessels. Disable the toggle to use the game's normal vessel
cycling.

## Media

![Kitten outside McDeans at night](docs/media/screen8.webp)

![Kitten exploring the spaceport grounds](docs/media/screen9.webp)

![Rocket lifting off from One Way Works Spaceport](docs/media/screen10.webp)

## Install

Install **One Way Works Spaceport** in Borea, which also requires [Out of Alignment Rovers](../ooo-rovers/README.md),
its [rover core](../ooo-rovers-core/README.md) and StarMap 0.5.4 or later. For manual installation, enable
`ooo-launch-complex`, `ooo-rovers` and `ooo-rovers-core` in KSA with StarMap. The rover packages supply the carts' driving
physics and shared running gear. [Out of Power Systems](../ooo-electrics/README.md) is an optional companion.

Mod id `ooo-launch-complex`; releases are tagged `ooo-launch-complex-1.N.0`.

## For developers

[Agent instructions](AGENTS.md), [design, contracts and tests](docs/index.md).

```sh
dotnet build mods/ooo-rovers-core/OutOfOptions.slnx -c Release
dotnet build mods/ooo-launch-complex/OutOfOptions.LaunchComplex.slnx -c Release
dotnet run -c Release --no-build --project mods/ooo-launch-complex/tests/OutOfOptions.LaunchComplex.Architecture.Tests
python3 mods/ooo-launch-complex/tools/check-stage.py artifacts/stage/ooo-launch-complex
```
