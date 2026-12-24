---
type: Concept
title: Stock terrain-body tests
description: The Solar System inventory, native rover launch eligibility and gravity-scaled acceptance for a crewed Moon Buggy.
tags: [rovers, gravity, terrain, testing, ooo-rovers-core]
status: stable
---

# Stock Solar System

`Content/Core/SolSystem.xml` declares (the same in KSA 2026.12.7.6067 and 2026.12.16.6121) 55 bodies. The `rover.bodies` harness command inventories
the loaded Sol system and `terrain-bodies.py` compares its IDs with that exact list. `HasTerrainHeightmap` describes
the resolved texture; `HeightmapCollection` is recorded independently. The XML has seven direct `<Height>` bodies
(Venus, Earth, Luna, Mars, Phobos, Io and Pan), 31 collection-only bodies, 16 other nonstellar bodies, and Sol.
Pan also declares a collection; the runtime has 37 resolved heightmaps and 17 spherical celestials. Under KSA's `CelestialTerrain.GetTerrainHeight`,
a celestial without a cubemap returns zero terrain height and its native `BubbleTerrainGrid` still samples a sphere.
Mercury, Deimos, Io, Ganymede, Triton, Pluto and the positive-mass comets therefore require acceptance too. Io has an
explicit `<Height>` in the pinned XML and its runtime `HasTerrainHeightmap` is false.

The four stock gas and ice giants (Jupiter, Saturn, Uranus and Neptune) and the star Sol are outside this rover test.
Rocky bodies with atmosphere use the same KSA `AtmosphericBody` class as the giants. Nine stock placeholders lack a
`<Mass>` and have zero gravitational parameter: Elara, Sinope, Lysithea, 2026_ED138, Sedna, Oumuamua, LovejoyComet,
Borisov and ScottManleyAsteroid. KSA's `Celestial.ComputeSphereOfInfluenceRadius` returns NaN for zero mass, and
`Orbit.CreateFromStateCci`, used by the native surface launch, divides by `Mu`. The inventory probes the native launch
initializer for each of these bodies without adding an invalid vehicle to the simulation. The remaining 41 bodies
have positive gravity and are candidates for live testing.

# Running the matrix

With the local game and harness available, from the repository root:

```sh
dotnet build mods/ooo-rovers-core/OutOfOptions.slnx -c Release
dotnet harness/artifacts/bin/ksa-agent.dll --mod ooo-rovers-core --instance ooo-rovers-core-terrain launch --deploy
python mods/ooo-rovers-core/tests/game/terrain-bodies.py
dotnet harness/artifacts/bin/ksa-agent.dll --mod ooo-rovers-core --instance ooo-rovers-core-terrain stop
```

Use `--out <folder>` for a fresh matrix for another build; the default is `.harness/out/ooo-rovers-core-terrain`. The script
records `inventory.json`, generates one ordinary harness scenario per body, and writes `matrix.json` as each result
arrives. Completed passing bodies are retained when the same output folder is resumed, and failed or interrupted tests
are retried into new numbered attempt directories. `--body Pan --body Earth` selects particular bodies for debugging.
`--check` reads the existing inventory file and validates the generated scenario files through `ksa-agent run --check`.
`--stress` selects the original fixed quarter-throttle drive and full brake. `--diagnostics-only` repeats placement tests
for previous native failures. The default Venus case uses the surveyed high terrain site in its less dense atmosphere.
`--design DuneRunner --body Venus` selects the other stock crewed design for that site; `--high-site` also selects the
high terrain in a quarter-throttle run.
If a native vehicle-update error halts the run, `acceptance.json` records the native log, pause result and game stop result.
Restart the dedicated instance and resume the same output directory for the remaining bodies.

The runtime survey samples a deterministic latitude/longitude grid and finds the gentlest dry site by height differences
at 2 and 12 m offsets. Native `vehicle.spawn` builds the actual ready-made, 18-part, four-wheel Moon Buggy through the
game's `GetInitialKinematicStateForLocation`; the test adds one roster kitten to the open seat immediately after launch.
Vehicle protection is disabled. The short brake, powered drive and brake sequence requires crew mass, control, normal
wheel contact, intact parts, parent body, finite motion and no solver faults or fallbacks. Timing and drive displacement
scale with gravity. The default speed target is `sqrt(0.25 g)` m/s, the kinetic energy per unit mass of a 12.5 cm fall on
that body. This leaves a practical braking margin even on the tiny moons. The distance check uses the displacement at
5% of surface gravity, a 5 mm measurement floor and a quarter-metre ceiling. On rails the brake check uses the native
parked vehicle's surface speed, and reports the last solved snapshot alongside it. A failed native sequence is recorded
before a fresh craft from Earth is placed with 1 cm wheel clearance and a tangential speed equivalent to a 0.5 mm fall
(at most 1 cm/s) as a distinct terrain
diagnostic. Its outcome is preserved independently of the native result. The script releases the crew and destroys the
test craft before proceeding.

# Pan regression

Pan's stock template has radius 13.7 km and mass 4.3 × 10¹⁵ kg. Its nominal surface gravity is approximately
0.001529 m/s². Its explicit sphere of influence is 50 km. Wheel reaction and unloading at this gravity take far longer
to settle than on Luna or Earth. The old motor commands demonstrated an excessive initial torque in the default traction
aid. On a flat headless Pan-gravity course, a 750 kg Moon Buggy stood on four wheels, with roughly 1.15 N of total weight.
At 25% throttle the first step applied 160 N·m across its motors. After four seconds the buggy was airborne with ~0.106 m/s
upward velocity and ~0.079 rad/s pitch; after 25 s of brake it retained 0.079 m/s and no wheel contact.

The native baseline on Pan's surveyed terrain (−20°, 120°, grade 1.50°) stood with three wheel contacts, then pitched to
179.53° during its 32.4 s drive. The brake course had no solved rover step, because the vehicle was airborne beyond wheel
reach. It kept all 18 parts, and at the end had no wheel contact. Earth and Luna passed their baseline native runs.

The [low-load traction aid](physics.md#drivetrain) limits the initial drive range at very low support load, with a continuous
return to the existing feedback at ordinary loads. The headless Pan regression retains all four wheel contacts during 25 s
of assisted throttle or set-speed driving. The throttle course travels 0.1679 m at 0.0134 m/s; the 0.025 m/s set-speed course
travels 0.4183 m. Downhill hold now releases for a nonzero speed target all the way down to tiny set speeds. The 0.005 m/s
case travels 0.1161 m. All three courses brake to below 1 mm/s with four wheels touching after 50 s. The first manual,
unaided torque step retains the original motor demand. The 77 existing headless ready-made rover courses pass their original outcomes.

## Live results, 2026-12-18

KSA `2026.12.7.6067`, StarMap `0.5.4`, Windows, standalone OutOfOptions with AgentBridge in the dedicated
`ooo-rovers-core-terrain` instance. All 55 stock IDs were inventoried. The quarter-throttle matrix attempted every one of the 41
positive-mass bodies. Twenty-two passed the complete native test. A further eight passed gravity-relative native
retests, giving **30 clean native passes, 15 exclusions and 10 native launch/parking failures**. Every accepted
native test kept all 18 parts, one crew kitten, control, at least three wheels in contact at rest, zero rover faults,
zero solver fallbacks and zero native recovery. The archived KSA log from the quarter-throttle tests had zero native
error lines, and all eight normal retests also had zero native update errors.

The corrected native quarter-throttle Pan run travelled 0.242 m in 32.4 s, reached 0.014 m/s, tilted at most 1.43°,
and braked to zero native surface speed with three wheels in contact. The earlier native 179.53° tumble is in the
baseline reports above. Io, Ganymede, Titan, Triton and Pluto were originally red under abrupt full braking from the
quarter-throttle drive (maximum tilt 35.15°, 86.06°, 52.57°, 177.88° and 178.40° respectively). At the physical
set-speed targets all passed their original contact, tilt and braking criteria. Amalthea and Phobos originally had
last-solved snapshot speeds of 0.031 and 0.013 m/s while the game was already Landed on rails, with native speed zero.
Their new native retests passed as well.

Venus's low survey site at 3,554 m has native density 54.10 kg/m³. KSA `VehicleProperties.RecomputeAerodynamicProperties`
computes volume as a bounding cylinder, including the empty spaces of an open rover. `PhysicsStates.ComputeBuoyancy`
uses this volume and atmosphere density. The Moon Buggy has native mass 269.3 kg and volume 5.106 m³; the low site thus
displaces about 276.2 kg of gas and the craft rises while braked. At the surveyed high site (−10°, 130°, terrain altitude
8,443 m, grade 0.94°) density is 41.165 kg/m³ and displaced mass is 210.2 kg. The same crewed craft stands and drives
5.184 m with four contacts, then brakes to zero. This is ordinary native buoyancy and terrain support.

Ten positive-mass stock bodies have an invalid native stationary surface orbit on this game build. Eris, Haumea,
MakemakeComet, Ceres, Pallas, Eros, HalleysComet and HaleBoppComet threw `Cannot construct a UniverseTime from NaN`
when the real craft was launched. Vesta and Hygiea's initial radial orbit instead read back at the wrong latitude and
17.3/744.6 m below their terrain, and the craft disappeared before the settle check. 3I_ATLAS's runtime SOI radius is
−504.9627 m and the native spawn changed parent from 3I_ATLAS to Sol. Its actual launch report establishes the exclusion.

Fresh placement of a crewed Moon Buggy from Earth with a small tangential speed let Eris, Haumea, MakemakeComet, Ceres,
Vesta, Pallas and Hygiea reach the drive and brake assertions. Their native worker nevertheless emitted errors during the
resting surface-motion update, so **all seven placement diagnostics are failed**. KSA's `PhysicsBubble.ApplySurfaceMotion`
converts the stationary CCF state to the body's inertial frame and calls `Orbit.CreateFromStateCci` on every landed-rail
step. On a nonrotating body this produces the radial conic singularity in `Orbit.GetTimeFromPeTo`. The native log contains
469 `Update task failed` errors for the seven tests, without a OutOfOptions solver call in the exception stacks. The diagnostic
runner was interrupted and its game was stopped normally as soon as the repeated errors were identified. The retained
error counts invalidate the seven otherwise successful assertion results. Eros, Halley and Hale-Bopp's actual native
launch failures are recorded; the same native orbit limitation makes repetition of parked placements unsafe. The harness
now stops the dedicated game immediately on a native vehicle-update error, preserving the log and partial test. It records
an invalid nonmutating native initializer as a failed native orbit test before constructing a vessel. The underlying
KSA surface orbit behavior is unchanged.

The table uses the actual accepted native path for each body. Distance and tilt are from `rover.trace`; `contacts` is the
standing and final wheel-contact count; stop is the native surface speed. The two tilt numbers are drive and brake maxima
in degrees. A placement distance on a failed row is diagnostic evidence only.

| Body | Runtime surface | g (m/s²) | Native result | Drive (m) | Contacts | Stop (m/s) | Tilt (°) drive/brake | Notes |
|---|---|---:|---|---:|---|---:|---|---|
| Sol | — | — | excluded | — | — | — | — | stellar body |
| Mercury | sphere | 3.7026 | pass (quarter throttle) | 7.142 | 4→4 | 0.00 | 1.2 / 3.8 | — |
| Venus | heightmap | 8.8722 | pass (set speed) | 5.184 | 4→4 | 0.00 | 3.1 / 2.1 | high site 8,443 m |
| Earth | heightmap | 9.8203 | pass (quarter throttle) | 7.402 | 4→4 | 0.00 | 0.8 / 6.3 | — |
| Luna | heightmap | 1.6255 | pass (quarter throttle) | 3.312 | 4→4 | 0.00 | 0.8 / 1.9 | — |
| Mars | heightmap | 3.728 | pass (quarter throttle) | 8.378 | 4→4 | 0.00 | 1.1 / 4.0 | — |
| Phobos | heightmap | 0.0056782 | pass (set speed) | 0.409 | 3→3 | 0.00 | 1.2 / 1.5 | gravity-relative speed |
| Deimos | sphere | 0.0031253 | pass (quarter throttle) | 0.216 | 4→4 | 0.00 | 0.0 / 0.0 | — |
| Ceres | heightmap | 0.28385 | native KSA failure | — | — | — | — | native NaN-time launch; placed drive 0.768 m, 9 native errors |
| Vesta | heightmap | 0.25051 | native KSA failure | — | — | — | — | spawn state lost; wrong native surface pose; placed drive 0.716 m, 28 native errors |
| Pallas | heightmap | 0.19408 | native KSA failure | — | — | — | — | native NaN-time launch; placed drive 0.609 m, 32 native errors |
| Hygiea | heightmap | 0.12619 | native KSA failure | — | — | — | — | spawn state lost; wrong native surface pose; placed drive 0.467 m, 318 native errors |
| Eros | heightmap | 0.0062952 | native KSA failure | — | — | — | — | native NaN-time launch; native initializer evidence retained |
| Jupiter | — | 25.921 | excluded | — | — | — | — | gas or ice giant |
| Io | sphere | 1.7966 | pass (set speed) | 2.455 | 4→4 | 0.00 | 1.5 / 2.6 | height texture unresolved; native sphere |
| Europa | heightmap | 1.315 | pass (quarter throttle) | 2.659 | 4→4 | 0.00 | 0.7 / 1.6 | — |
| Ganymede | sphere | 1.4255 | pass (set speed) | 2.191 | 4→4 | 0.00 | 1.4 / 2.6 | gravity-relative speed |
| Callisto | heightmap | 1.2361 | pass (quarter throttle) | 2.588 | 4→4 | 0.00 | 0.6 / 1.5 | — |
| Amalthea | heightmap | 0.019911 | pass (set speed) | 0.436 | 4→4 | 0.00 | 0.1 / 0.1 | gravity-relative speed |
| Himalia | heightmap | 0.038799 | pass (quarter throttle) | 0.207 | 4→4 | 0.00 | 0.1 / 0.2 | — |
| Elara | heightmap | 0 | excluded | — | — | — | — | zero mass, undefined SOI; native conic invalid |
| Pasiphae | heightmap | 0.012755 | pass (quarter throttle) | 0.202 | 4→4 | 0.00 | 0.2 / 0.1 | — |
| Sinope | heightmap | 0 | excluded | — | — | — | — | zero mass, undefined SOI; native conic invalid |
| Lysithea | heightmap | 0 | excluded | — | — | — | — | zero mass, undefined SOI; native conic invalid |
| Saturn | — | 11.186 | excluded | — | — | — | — | gas or ice giant |
| Pan | heightmap | 0.0015291 | pass (quarter throttle) | 0.242 | 3→3 | 0.00 | 1.4 / 1.4 | 32.4 s powered run |
| Mimas | heightmap | 0.063729 | pass (quarter throttle) | 0.206 | 4→4 | 0.00 | 0.1 / 0.2 | — |
| Enceladus | heightmap | 0.11347 | pass (quarter throttle) | 0.235 | 4→4 | 0.01 | 0.0 / 0.3 | — |
| Tethys | heightmap | 0.14614 | pass (quarter throttle) | 0.300 | 4→4 | 0.02 | 0.1 / 0.4 | — |
| Dione | heightmap | 0.23204 | pass (quarter throttle) | 0.805 | 4→4 | 0.03 | 0.1 / 0.6 | — |
| Rhea | heightmap | 0.26416 | pass (quarter throttle) | 0.930 | 4→4 | 0.03 | 0.2 / 0.7 | — |
| Titan | heightmap | 1.3539 | pass (set speed) | 2.136 | 4→4 | 0.00 | 1.4 / 2.6 | gravity-relative speed |
| Iapetus | heightmap | 0.22342 | pass (quarter throttle) | 0.807 | 4→4 | 0.03 | 0.1 / 0.6 | — |
| Uranus | — | 9.0079 | excluded | — | — | — | — | gas or ice giant |
| Miranda | heightmap | 0.07554 | pass (quarter throttle) | 0.206 | 4→4 | 0.00 | 0.1 / 0.3 | — |
| Ariel | heightmap | 0.24558 | pass (quarter throttle) | 0.806 | 4→4 | 0.03 | 0.2 / 0.6 | — |
| Umbriel | heightmap | 0.25155 | pass (quarter throttle) | 0.832 | 4→4 | 0.03 | 0.2 / 0.7 | — |
| Titania | heightmap | 0.37052 | pass (quarter throttle) | 1.411 | 4→4 | 0.01 | 0.4 / 0.8 | — |
| Oberon | heightmap | 0.35809 | pass (quarter throttle) | 1.339 | 4→4 | 0.01 | 0.4 / 0.8 | — |
| Neptune | — | 11.274 | excluded | — | — | — | — | gas or ice giant |
| Triton | sphere | 0.77937 | pass (set speed) | 1.646 | 4→4 | 0.00 | 1.2 / 2.1 | gravity-relative speed |
| Pluto | sphere | 0.61565 | pass (set speed) | 1.469 | 4→4 | 0.00 | 1.1 / 1.9 | gravity-relative speed |
| Charon | heightmap | 0.28892 | pass (quarter throttle) | 1.041 | 4→4 | 0.02 | 0.2 / 0.7 | — |
| Eris | heightmap | 0.81252 | native KSA failure | — | — | — | — | native NaN-time launch; placed drive 1.385 m, 25 native errors |
| Haumea | heightmap | 0.39618 | native KSA failure | — | — | — | — | native NaN-time launch; placed drive 0.929 m, 30 native errors |
| 2026_ED138 | heightmap | 0 | excluded | — | — | — | — | zero mass, undefined SOI; native conic invalid |
| Sedna | heightmap | 0 | excluded | — | — | — | — | zero mass, undefined SOI; native conic invalid |
| Oumuamua | sphere | 0 | excluded | — | — | — | — | zero mass, undefined SOI; native conic invalid |
| MakemakeComet | sphere | 0.32875 | native KSA failure | — | — | — | — | native NaN-time launch; placed drive 0.835 m, 27 native errors |
| HalleysComet | sphere | 0.00012135 | native KSA failure | — | — | — | — | native NaN-time launch; native initializer evidence retained |
| LovejoyComet | sphere | 0 | excluded | — | — | — | — | zero mass, undefined SOI; native conic invalid |
| HaleBoppComet | sphere | 1.409e-05 | native KSA failure | — | — | — | — | native NaN-time launch; native initializer evidence retained |
| Borisov | sphere | 0 | excluded | — | — | — | — | zero mass, undefined SOI; native conic invalid |
| 3I_ATLAS | sphere | 1.1747e-05 | excluded | — | — | — | — | negative native sphere of influence (-504.9627 m); vehicle parent changed to Sol |
| ScottManleyAsteroid | heightmap | 0 | excluded | — | — | — | — | zero mass, undefined SOI; native conic invalid |

The raw and corrected artefacts are saved in `.harness/out/terrain-baseline` and `.harness/out/terrain-corrected`.
`matrix-stress.json` retains the quarter-throttle results, `matrix.json` summarizes the accepted native reruns and
unsupported bodies, `inventory.json` retains the body templates and native conic probe, and each numbered body directory
holds the generated scenario and its complete trace/acceptance report. `stress-game.log` is the archived quarter-throttle
KSA log. `diagnostic-native-errors.log` and `diagnostic-audit.json` retain the exact native-worker errors and counts for
all seven placement diagnostics, alongside the original harness report. The error-monitor test exercised both an old,
irrelevant log entry and a new synthetic native-worker error, checking that the first new failure halts the runner,
requests pause and stops the isolated instance.
The final full physics suite completed 144/144 checks in `.harness/out/terrain-headless-final/full.log`.
