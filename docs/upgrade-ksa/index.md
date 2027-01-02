Everything needed to move every mod to a new Kitten Space Agency build quickly: the procedure, where each mod
and shared module touches the game, which game subsystems to watch, and what each past upgrade found. KSA
ships about every two weeks; this corpus is kept current by every change to the repository (root
`AGENTS.md` article 10), not only by upgrades. Part of the root bundle, [../index.md](../index.md).

# KSA upgrade corpus

## Start here

* [KSA upgrade procedure](procedure.md) - The step-by-step playbook for moving every mod to a new KSA build - pin, diff, build-as-alarm, silent-break sweep, render and shader checks, fix, verify in game and record.
* [Game subsystems](game-subsystems.md) - Cross-index from each game subsystem (renderer, shaders, celestials, clutter, parts, IVA, UI, input, lifecycle...) to the mods that touch it and what to watch in the game's sources.
* [Keeping the upgrade corpus current](maintenance.md) - Which changes must update which file in docs/upgrade-ksa, so every KSA upgrade starts from an accurate map of what each mod touches in the game.
* [Touchpoint map format](touchpoint-map-format.md) - The required shape of every per-mod and per-shared-module touchpoint map in this corpus, so an upgrade can scan any of them the same way.

## Touchpoint maps

* [shared modules](mods/shared.md) - Game touchpoints of every source-shared module under shared/ and which mods consume each.
* [AgentBridge native asset previews](mods/agent-bridge-studio.md) - Opt-in mesh upload, camera, lighting, shadow and render hooks in the test harness.
* [blasto](mods/blasto.md) - Game touchpoints of Blasto (terrain blast marks and landing dust).
* [carbon-nite-nite](mods/carbon-nite-nite.md) - Cryotubes, crew, life support and native saves.
* [clamps](mods/clamps.md) - Native clearances, brace layout, surface anchoring and sequenced launch.
* [conductor](mods/conductor.md) - Engine staging, throttle caps, light switches and templates, radial input and projection.
* [dance-party](mods/dance-party.md) - EVA input, radial menus, audio, console settings, pose processor and pack rendering.
* [floaty-mcfloatface](mods/floaty-mcfloatface.md) - Game touchpoints of Floaty McFloatface (custom capsule, cabin, colliders, pod swap).
* [stargato](mods/stargato.md) - EVA traversal, paw animation, paired camera views and native gate rendering.
* [home2](mods/home2.md) - Game touchpoints of HOME2 (a spinning drum with parking, walking and docking inside).
* [influenced](mods/influenced.md) - Game touchpoints of Influenced (branding decals in the vehicle editor and flight).
* [trek-wars](mods/trek-wars.md) - Enterprise part templates and native save registration.
* [magic-legs](mods/magic-legs.md) - Game touchpoints of Magic Legs (stock leg suspension, impact limits and terrain marks).
* [ooo-electrics](mods/ooo-electrics.md) - Native LED parts, power switches, beam direction and aiming clips.
* [ooo-lifeline](mods/ooo-lifeline.md) - EVA picker, anchor parts, spring constraints and procedural cable rendering.
* [ooo-launch-complex](mods/ooo-launch-complex.md) - Launch complex, site collision and rendering, cart fleet, editor and Quick Vessel Switch.
* [One Small Step](mods/one-small-step.md) - EVA foot plants, terrain projection, profiling and saves.
* [purr2d2](mods/purr2d2.md) - Game touchpoints of purr2d2 (sabers, slicing, force powers).
* [purrtty](mods/purrtty.md) - Game touchpoints of purrTTY (in-game terminal emulator).
* [save-state-test](mods/save-state-test.md) - Stateful channel module, XML registration and part menus.
* [sky-fawkes](mods/sky-fawkes.md) - Game touchpoints of Sky Fawkes (re-entry effects).
* [spacecat-spiff](mods/spacecat-spiff.md) - Game touchpoints of Spacecat Spiff (an EVA kitten flown as a tiny rocket).
* [the-dish](mods/the-dish.md) - Game touchpoints of The Dish (a steerable 64 m antenna part).
* [unscience](mods/unscience.md) - Game touchpoints of the unscience suite, per submod, with links to its scope/ catalog.
* [wing-walker](mods/wing-walker.md) - Game touchpoints of Wing Walker (kittens riding outside vehicles).
* [wobbly-windows](mods/wobbly-windows.md) - Game touchpoints of Wobbly Windows (deformed ImGui windows).
* [ooo-rovers](mods/ooo-rovers.md) - Official asset-only rover parts, cart gear and prebuilt craft.
* [ooo-rovers-core](mods/ooo-rovers-core.md) - Rover physics, input, parts, XML, camera layout, clock pacing and exported provider contract.

## Build records

* [KSA 2026.12.16.6121](builds/2026.12.16.6121.md) - Upgrade from 2026.12.7.6067: the new no-signal rule, screen space shadows, reworked sun shadows, clutter impostors, a padded aero grid; what broke per mod and how it was verified.
* [KSA 2026.12.7.6067](builds/2026.12.7.6067.md) - Upgrade from 2026.11.25.5949: deferred shading, g-buffer, D32S8 depth, celestial terrain/atmosphere moves, sparse clutter; what broke per mod and how it was verified.
