# Update log

## 2026-12-30

* Mapped vehicle terrain sampling, wheel exclusion and the shared terrain rendering and save hooks.

## 2026-12-29
* Mapped Magic Legs deployment, suspension, console, HUD projection, contact pressure, Bepu pad queries and optional profiling.
* Mapped [One Small Step](mods/one-small-step.md) and its game subsystems.

## 2026-12-28
* Added the [Conductor](mods/conductor.md) input, projection and engine command map.
* Mapped [VehicleRegistrar](mods/shared.md#vehicle-saves-vehicleregistrar) and the [Trek Wars](mods/trek-wars.md) startup check.

## 2026-12-26
* Mapped [Stargato](mods/stargato.md) asset IDs, save data, projection, animation, cameras and physics dependencies.

## 2026-12-24
* **Create**: [KSA 2026.12.16.6121 record](builds/2026.12.16.6121.md); every touchpoint map re-checked on it, [game subsystems](game-subsystems.md) gains a sun shadows row and [procedure](procedure.md) its lessons.
* **Create**: [home2](mods/home2.md) touchpoint map; [game subsystems](game-subsystems.md) gains a physics bubble, contacts and rest row.

## 2026-12-20
* Mapped the opt-in [AgentBridge native asset preview](mods/agent-bridge-studio.md) rendering hooks and resource layout.

## 2026-12-19
* Adopted the Out of Options package identities, added native prebuilt XML registration to [the rover core](mods/ooo-rovers-core.md), and documented the [official asset pack](mods/ooo-rovers.md).

## 2026-12-18
* Split the ooo-launch-complex touchpoint map into [ooo-launch-complex](mods/ooo-launch-complex.md) and [OutOfOptions](mods/ooo-rovers-core.md), updated subsystem ownership and renamed [Out of Power Systems](mods/ooo-electrics.md).

## 2026-12-17
* Added the [Rover Lights map, now Out of Power Systems](mods/ooo-electrics.md) and listed its native parts, lights and controls
  in [game subsystems](game-subsystems.md).

## 2026-12-15
* **Create**: [ooo-launch-complex](mods/ooo-launch-complex.md) touchpoint map; [game subsystems](game-subsystems.md) adds ooo-launch-complex and the step limit to the vehicle solvers row.

## 2026-12-13
* **Update**: [Upgrade procedure](procedure.md) ends with regenerating the mod listings, whose `game_min` follows the new build.

## 2026-12-12
* **Update**: [purr2d2](mods/purr2d2.md) no longer patches the `Part` constructors and writes generated XML in the game's own layout; its save data has one version that an upgrade raises instead of converting old data.
* **Update**: [purr2d2](mods/purr2d2.md) gains rows for glTF loading from memory, taking missing sliced pieces out of a loading save, and the workaround for the game's 128-body buffer in `ConstraintSim.AddVehicle`; its durable data moved from `Generated/Slices` into the save folders.

## 2026-12-11
* **Create**: [magic-legs](mods/magic-legs.md) touchpoint map; [game subsystems](game-subsystems.md) gains a structural strength and crash loads row.
* **Create**: [the-dish](mods/the-dish.md) touchpoint map; [game subsystems](game-subsystems.md) gains the part menu and details window row.
* **Update**: [shared](mods/shared.md) gains the ConsoleUi module (UI section, consumers blasto, purrtty and sky-fawkes, acceptance); [blasto](mods/blasto.md), [purrtty](mods/purrtty.md) and [sky-fawkes](mods/sky-fawkes.md) point their window rows at the console style.
* **Update**: [shared](mods/shared.md) gains the ThugLife module (main-pass quad renderer, kitten preset; consumers, watch signals, acceptance); the Thug Life render, pipeline and shader rows moved there from [unscience](mods/unscience.md), which keeps pointer rows for its panel and patch group.
* **Update**: [shared](mods/shared.md) gains the ModsMenu module (Menus section, consumers, watch signals, acceptance); the purr2d2, purrtty, sky-fawkes and wobbly-windows maps point their menu rows at it (purrtty's ModMenu companion-mod row is gone).
* **Create**: Corpus created during the KSA 2026.12.7.6067 upgrade, the first in the monorepo. The per-mod `upgrade-ksa` skills of the former standalone repositories (blasto, purr2d2, purrtty, unscience, wobbly-windows) were lifted into [touchpoint maps](index.md#touchpoint-maps); maps for floaty-mcfloatface, influenced, sky-fawkes, wing-walker and shared/ were written from the code. Added [procedure](procedure.md), [game subsystems](game-subsystems.md), [maintenance](maintenance.md), [touchpoint map format](touchpoint-map-format.md) and the [6067 build record](builds/2026.12.7.6067.md).
