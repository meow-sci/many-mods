---
type: Plan
title: Rovers implementation plan
description: Tasks, interfaces, tests and acceptance for the first version of ooo-launch-complex and its rovers.
tags: [plan, rovers, ooo-launch-complex]
generated: { by: claude-code, at: 2026-12-15T23:30:00Z }
status: historical
---

# Rovers Implementation Plan

> **History.** The first version was finished on 2026-12-16. Most boxes were never ticked, so an open box says nothing: what is done is in the
> [feature set](../features/rovers.md). File and scenario names are the planned ones. What is left (Task 12, Task 25, listing pictures, faults) is in the [known issues](../rovers/known-issues.md).

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:subagent-driven-development. Steps use checkbox (`- [ ]`) syntax.

**Goal:** A new mod, ooo-launch-complex, whose first system lets players build and drive rovers on real wheel, soil, suspension and
boulder physics, from a 90 kg robot to a 600 kg dune racer.

**Architecture:** A game-free C# core solves each rover as a small hinged mechanism in short implicit substeps, with
Bekker-Wong and Janosi soil under every wheel and true convex contact with boulders. A KSA adapter runs it just before each
Bepu step and hands back the body's velocity. Systems meet only through `MeowSci.OutOfOptions.LaunchComplex.Contracts`.

**Tech Stack:** .NET 10, System.Numerics, Harmony and StarMap (compile-only), BepuPhysics types of the game (adapter only),
Blender 5.3 Python for art, ksa-agent harness.

**Spec:** [rovers/physics.md](../rovers/physics.md), [rovers/integration.md](../rovers/integration.md),
[rovers/parts.md](../../../ooo-rovers/docs/rovers/parts.md), [rovers/art.md](../../../ooo-rovers/docs/rovers/art.md), [rovers/testing.md](../rovers/testing.md),
[contracts.md](../contracts.md), [systems/rovers.md](../systems/rovers.md), [AGENTS.md](../../AGENTS.md). Where this plan and
a spec page disagree, the page wins.

## Global Constraints

- Work only in this worktree, branch `feat/ooo-launch-complex-rovers`. Commit locally, never push, never open a pull request.
- Commit only your own paths: `git add <paths>` then `git commit <paths>`; another track commits in the same worktree.
  Never `git stash`, `git add -A`, `git reset` or `git checkout` of files that are not yours.
- Commit messages: `type(ooo-launch-complex): summary`, written for players; the attribution line given in your dispatch; no model
  names anywhere in code, docs or commits.
- Compile against `../ksa-game-assemblies/current/dll` only. No package versions outside `Directory.Packages.props`. No new
  NuGet packages. No game, StarMap, Harmony or Bepu DLL in the payload.
- `rovers/physics` has no game or Bepu types, no allocation and no exceptions per step, is deterministic.
- Worker-thread code (`rovers/game/Physics/`) never throws, blocks, allocates per step, logs per step, uses ImGui or the renderer.
- Part ids, connector keys, sub-part order, mesh and material names exactly as in `rovers/parts.md`.
- Windows follow `shared/ConsoleUi`; texts for players are short and plain.
- Docs move with the code in the same commit (table in AGENTS.md). A changed design decision changes its spec page.
- Comments say why, in one or two lines. No change history in comments.
- Game runs: own harness in this worktree, `dotnet harness/artifacts/bin/ksa-agent.dll --mod ooo-launch-complex --instance ooo-launch-complex`,
  whole scenarios or shot lists, never one command per check. Only one task uses the game at a time (the code track owns it; the art
  track asks for pictures through a shot list in its last tasks). Stop only a game you started.
- `docs/features/rovers.md` is the defined feature set: each task updates the state of its rows, the final review checks every row.
- The part data line (contracts.md): no part ids in code, part numbers only in part XML, ours and other people's parts treated alike.
- Subagents do not start subagents.

## Review Focus

- A rover loses or gains a wheel part (staging, breaking, editor change) while driving: the rig is rebuilt, no exception, the
  rest drives on. (Task 7)
- A rover hits terrain or a boulder at 60 m/s: no tunnelling, no non-finite state, the game keeps running. (Tasks 4, 11)
- Two rovers in one physics bubble, touching each other's wheels: both stay solved, equal and opposite impulses. (Task 7)
- A rover carried to orbit on a rocket, switched on: full time compression, no solver cost. (Task 8)
- A save made while driving is loaded: the rover neither jumps nor sinks. (Task 10)
- A rover on a body of stock parts, lying at any angle, core turned against the stack axis: drives forward where the core points.
  (Tasks 5, 7)
- A craft with one wheel, three wheels, or wheels pointing the wrong way: behaves as physics says, no division by zero, the
  window says what is odd. (Tasks 4, 10)
- A wheel from somebody else's asset-only mod, with only the required attributes, on a craft with our motors: rolls like any other; with
  a nonsense number it is named in the log and everything else works. (Task 9b)

## Tracks

Code track: Tasks 1 to 13 in order. Art track: Tasks 20 to 25 in order, alongside, only in `art/`, `assets/Meshes/`,
`assets/Textures/`, `docs/rovers/art.md`. They meet at Task 6, which needs Task 20's block-out meshes.

## File map

```text
mods/ooo-launch-complex/
  OutOfOptions.LaunchComplex.csproj  OutOfOptions.LaunchComplex.slnx  mod.toml  release-major.txt  ksa-agent.json  README.md  AGENTS.md
  src/            Mod.cs  SystemHost.cs  ContractRegistry.cs  ClockPace.cs  ClockPacer.cs  ModsMenuEntry.cs
  contracts/      OutOfOptions.LaunchComplex.Contracts.csproj  (one file per type)
  rovers/physics/ PreGame.Rovers.Physics.csproj
    Soil/         SoilDef.cs  Soils.cs  PressureTable.cs
    Wheel/        WheelSpec.cs  TreadContact.cs  ShearState.cs  RutField.cs
    Ground/       GroundPatch.cs
    Obstacles/    ConvexShape.cs  ObstacleSet.cs  Gjk.cs  Epa.cs  WheelContact.cs
    Rig/          RoverRig.cs  JointSpec.cs  CoordSpec.cs  WheelMount.cs  RigBuilder.cs  Kinematics.cs
    Drive/        MotorSpec.cs  DriveCommand.cs  Steering.cs  DriverAids.cs
    Solve/        RoverSolver.cs  RoverState.cs  StepInput.cs  StepReport.cs  LinearSolve.cs
    Parts/        PartCatalogue.cs            (reads rover-parts.json; System.Text.Json source generated)
  rovers/lab/     RoversLab.csproj  Program.cs  Courses/*.json  Svg.cs
  rovers/game/    PreGame.Rovers.csproj  RoverSystem.cs  RoverService.cs
    Content/      rover-parts.json
    Physics/      SimulateHook.cs  HeightTiles.cs  ObstacleGatherer.cs  RoverInstance.cs  RoverSnapshot.cs
    Control/      DriveKeys.cs  Parking.cs  DrivePower.cs
    Build/        RoverRegistry.cs  PartScan.cs
    Looks/        Poser.cs  Dust.cs  Tracks.cs
    Ui/           RoverWindow.cs  WheelDiagram.cs  SetupPanel.cs
    Saving/       RoverSaveFile.cs  SaveHooks.cs
    AgentCommands.cs
  assets/         OutOfOptionsRovers.xml  Meshes/  Textures/  Vehicles/
  art/            *.py  make.ps1  *.blend  reference/
  tests/          OutOfOptions.LaunchComplex.Architecture.Tests/  PreGame.Rovers.Physics.Tests/  game/{scenarios,shots,vehicles}/
  tools/          check-stage.py  check-parts.py  make-rovers.py
```

---

### Task 1: The mod, its systems host and contracts

**Files:** Create `OutOfOptions.LaunchComplex.csproj`, `OutOfOptions.LaunchComplex.slnx`, `mod.toml`, `release-major.txt` (`1`), `ksa-agent.json`, `README.md`, `src/*`,
`contracts/*`, empty projects `rovers/physics`, `rovers/game` (with `RoverSystem` that starts and does nothing),
`tests/OutOfOptions.LaunchComplex.Architecture.Tests/*`, `tools/check-stage.py`, `.github/workflows/ooo-launch-complex.yml`,
`tests/game/scenarios/smoke.json`, `docs/game-tests.md`, `docs/upgrade-ksa/mods/ooo-launch-complex.md` (root docs). Modify `ManyMods.slnx`,
root `README.md`, root `docs/upgrade-ksa/index.md` and `game-subsystems.md`.

**Interfaces:**
- Consumes: `docs/adding-a-mod.md`; `mods/the-dish` as the pattern for every project file, the workflow and the harness layer;
  `mods/wing-walker/WingWalker.csproj` for project references inside a payload.
- Produces: everything in [contracts.md](../contracts.md), one file per type, plus

```csharp
namespace MeowSci.OutOfOptions.LaunchComplex;
public sealed class SystemHost(IReadOnlyList<ISystem> systems, Action<string> log)
{ public void StartAll(); public void StopAll(); public IReadOnlyList<ISystem> Systems { get; } }
public sealed class ContractRegistry : IContractRegistry { }
public sealed class ClockPace : IClockPace { public double LimitStep(double realSeconds); } // longest allowed step, infinity when free
namespace MeowSci.OutOfOptions.LaunchComplex.Rovers;
public sealed class RoverSystem(IContractRegistry contracts, IClockPace clock, Action<string> log) : ISystem { }
```

`SystemHost`, `ContractRegistry`, `ClockPace` have no game types (the test project compiles them as source).
`ClockPacer` (game side): a postfix on `Universe.ApplyVehicleSolvers` calls `Universe.LimitNextStep` with the end time from
`ClockPace.LimitStep`, as integration.md "Parking and time compression" describes. No time compression setter is patched.

- [ ] Write architecture tests: `Contracts_reference_no_project`; `Physics_references_nothing_of_ours_or_the_game` (project
  file and, when built, the assembly's reference list); `No_system_references_another_system`; `Every_system_has_an_exit_page`
  (each folder with an `ISystem` has `docs/systems/<id>.md` containing the headings "What the game lacks", "Signs that the game
  has its own", "Handing over"); `Host_rolls_back_a_system_that_throws_and_starts_the_rest`;
  `Lowest_pace_wins_and_disposing_restores_the_next`; `No_hold_means_no_limit`; `Infinite_pace_is_no_hold`;
  `Find_returns_null_after_withdraw`.
- [ ] Run: `dotnet run -c Release --project mods/ooo-launch-complex/tests/OutOfOptions.LaunchComplex.Architecture.Tests` , see them fail, implement, see them pass.
- [ ] `dotnet build ManyMods.slnx -c Release` passes; `artifacts/stage/ooo-launch-complex` holds the four `MeowSci.OutOfOptions.LaunchComplex*.dll` and no host DLL
  (`check-stage.py` verifies the list).
- [ ] Harness: set up this worktree's `.harness` (StarMap copied from the main checkout's `.harness/starmap/0.5.4`, the local
  config copied); `launch --build`, `run smoke` passes with the `ooo-launch-complex.state` command reporting `rovers: Running`.
- [ ] Commit `feat(ooo-launch-complex): start the ooo-launch-complex mod with its systems and contracts`.

### Task 2: Soil and tread contact

**Files:** Create `rovers/physics/{Soil,Wheel,Ground}/*`, `rovers/lab/{RoversLab.csproj,Program.cs,Svg.cs}`,
`tests/PreGame.Rovers.Physics.Tests/{Program.cs,Check.cs,SoilTests.cs,TreadTests.cs}`.

**Interfaces:**
- Consumes: physics.md sections "Soil", "Ground", "Soils".
- Produces:

```csharp
namespace MeowSci.OutOfOptions.LaunchComplex.Rovers.Physics;
public sealed record SoilDef(string Id, float N, float Kc, float Kphi, float Cohesion, float Phi /*rad*/, float ShearLength,
    float Density, float Rebound, float DigRate);
public static class Soils { public static readonly SoilDef Luna, Mars, Earth; public static SoilDef ForBody(string id, bool hasAir); }
public sealed record WheelSpec(string Id, float Radius, float Width, float CrownDrop, float Mass, float SpinInertia,
    float RadialStiffness, float StopTravel, float StopStiffness, int Grousers, float GrouserHeight, float RockGrip,
    float RollingResistance);
public sealed class PressureTable                     // one per wheel and soil, immutable
{ public PressureTable(WheelSpec wheel, SoilDef soil); public float Pressure(float overlap, out float slope);
  public float SoilShare(float overlap); public float Unload(float overlap, float deepest, out float slope); }
public sealed class GroundPatch                       // reused buffer
{ public void Reset(Vector3 origin, Vector3 east, Vector3 north, Vector3 up, float spacing, int columns, int rows);
  public Span<float> Heights { get; }                 // column + row * columns, metres along up from origin
  public float Sample(Vector3 point, out Vector3 normal); // height of point above ground (negative inside), bilinear
  public bool Covers(Vector3 point, float margin); }
public struct ShearState { public Vector2 Shear; /* N */ public float Yield; public Vector2 Stiffness; public float UnloadBehind, UnloadAhead, Dig; public Vector2 PitCentre; }
public sealed class RutField { public float Deepest(Vector2 cell); public void Press(Vector2 cell, float overlap); public void Clear(); }
public struct TreadResult { public Vector3 Force, TorqueAtHub, Centre, Normal; public Vector2 ShearStiffness, ShearDamping; public float NormalForce, NormalStiffness,
    ContactLength, MeanPressure, Sinkage, Slip; public bool Touching; }
public static class TreadContact
{ public static void Evaluate(WheelSpec wheel, SoilDef soil, PressureTable table, GroundPatch ground, RutField? ruts,
    Vector3 hub, Vector3 axle /*unit, outboard*/, Vector3 hubVelocity, Vector3 wheelOmega, float gravity, float dt,
    ref ShearState state, out TreadResult result); }
```

- [ ] Tests first, one per row of physics.md "Checks" that names a single wheel on soil (standing sinkage for the LRV and
  Curiosity wheels, slip against slope, the mesh wheel on a hard floor, grip on firm ground, force against depth, drawbar pull, free rolling, grousers, second pass, digging), with that page's
  numbers as assertions, plus `No_force_without_overlap`, `Same_input_same_bits`, `Evaluate_allocates_nothing`.
- [ ] Implement; tune only `SoilDef` constants and the factors physics.md gives as numbers, and write any new value back there.
- [ ] `rovers-lab wheel <wheel> <soil>` prints the CSV and writes the SVG; look at the plots of all five wheels on all three soils.
- [ ] Benchmark line in the test run: `TreadContact.Evaluate` under 1.2 microseconds.
- [ ] Commit `feat(ooo-launch-complex): wheels that press, grip and dig in soil`.

### Task 3: Wheels against solid shapes

**Files:** Create `rovers/physics/Obstacles/*`, tests `ObstacleTests.cs`.

**Interfaces:**
- Produces:

```csharp
public enum ShapeKind : byte { Sphere, Capsule, Box, Cylinder, Hull, Triangle }
public struct ConvexShape { public ShapeKind Kind; public Vector3 HalfSize; /* or radius, half length */ public int FirstVertex, VertexCount;
    public Vector3 Position; public Quaternion Orientation; public Vector3 Velocity, AngularVelocity; public float InverseMass;
    public Matrix4x4 InverseInertia; public float Grip; public int Id; }
public sealed class ObstacleSet { public const int MaxObstacles = 24; public void Clear(); public bool TryAdd(in ConvexShape shape);
    public int AddVertices(ReadOnlySpan<Vector3> vertices); public int Count { get; } public ref ConvexShape this[int i] { get; }
    public ref Vector3 ImpulseOn(int i); public ref Vector3 AngularImpulseOn(int i); }
public struct WheelHit { public int Obstacle; public Vector3 Point, Normal; /* toward the wheel */ public float Depth; }
public static class WheelContact
{ public static int Find(WheelSpec wheel, Vector3 hub, Vector3 axle, ObstacleSet obstacles, ReadOnlySpan<int> candidates, Span<WheelHit> hits);
  public static float FirstTouch(WheelSpec wheel, Vector3 hub, Vector3 axle, Vector3 motion, ObstacleSet obstacles, ReadOnlySpan<int> candidates); } // 0..1, 1 = free
```

- [ ] Tests: brute force comparison over 10 000 random poses per shape kind (distance within 1 mm, normal within 1 degree
  where depth is above 5 mm), `Hull_vertices_are_rotated_with_the_shape`, `Deep_overlap_returns_a_finite_push_out`,
  `Degenerate_and_touching_shapes_finish_in_32_iterations`, `Flat_wheel_on_a_face_gets_two_even_contacts`, `Contacts_do_not_jump_while_rolling_on_a_floor`, `Wheel_half_over_an_edge_touches_only_on_the_shape`,
  `First_touch_never_passes_a_shape` (1 000 random sweeps at 5 to 60 m/s past
  a 0.3 m rock), `Find_allocates_nothing`, benchmark under 1.5 microseconds per hull of 32 vertices.
- [ ] Implement with GJK on the inner cylinder's support function; warm start from the last axis per wheel and obstacle.
- [ ] Commit `feat(ooo-launch-complex): wheels that feel boulders from every side`.

### Task 4: The rover mechanism and the implicit step

**Files:** Create `rovers/physics/{Rig,Solve}/*`, tests `RigTests.cs`, `SolverTests.cs`, `ObstacleDriveTests.cs`.

**Interfaces:**
- Consumes: Tasks 2 and 3.
- Produces:

```csharp
public readonly record struct JointSpec(int Parent, Vector3 Pivot, Vector3 Axis, int Coord, float Factor, float Mass, Vector3 MassCentre);
public readonly record struct CoordSpec(float Min, float Max, float Spring, float FreeAngle, float BumpDamping, float ReboundDamping,
    float Friction, bool Locked);
public readonly record struct WheelMount(int Joint, Vector3 Hub, Vector3 Axle, bool KeepsCamber, Vector3 SteerPivot, float SteerLimit, float SteerRate,
    WheelSpec Wheel, MotorSpec? Motor, float MotorMass);
public sealed class RoverRig                          // immutable
{ public static RoverRig Create(JointSpec[] joints, CoordSpec[] coords, WheelMount[] wheels, float totalMass, Matrix4x4 totalInertia,
    List<string> warnings); }                        // positions relative to the whole craft's centre of mass
public struct StepInput { public float Dt; public Vector3 Velocity, AngularVelocity; public Quaternion Orientation; // rover to world
    public Vector3 Acceleration, AngularAcceleration; /* what the host adds itself this step */ public Vector3 Up; public float Gravity; }
public sealed class RoverState { /* q, qd, spin, spin angle, steer, shear, ruts */ public void Reset(); }
public sealed class StepReport { public Vector3 Velocity, AngularVelocity; public int Substeps, WheelsTouching; public bool Failed;
    public WheelReport[] Wheels; }                   // load, slip, sinkage, torque, power, touching soil/rock, contact point and normal
public sealed class RoverSolver(RoverRig rig, SoilDef soil)
{ public RoverState State { get; } public void SetSoil(SoilDef soil); public void SetMass(float totalMass, Matrix4x4 totalInertia);
  public void Step(in StepInput input, GroundPatch ground, ObstacleSet obstacles, in DriveCommand command, StepReport report); }
```

Steering turns hub and axle about the up axis through `SteerPivot` (the kingpin of a corner, the wheel centre of a rocker-bogie).
`StepReport.Velocity` is already without the host's own additions. `MotorSpec` and `DriveCommand` get their final fields here
(Task 5 gives them behaviour): `DriveCommand(float Throttle, float Brake, float Steer, float Crab, float Spin, float RideHeight,
float SpeedLimit, float PowerShare, DriveAids Aids)`, all in [-1, 1] except limits.

- [ ] Tests: the "Checks" rows for flight, drop, spring frequency, rocker-bogie load sharing, steps, boulders, speed against rocks,
  substep agreement, parked on a slope; plus `One_three_and_eight_wheels_settle`, `Wheel_mounted_upside_down_stays_finite`,
  `Zero_gravity_stays_finite`, `Clamped_mass_warns`, `Step_allocates_nothing`, `Same_input_same_bits`.
- [ ] Implement per physics.md "The vehicle as a small mechanism" and "The implicit step". Analytic Jacobians; a debug-only test compares
  them with finite differences (`Jacobians_match_finite_differences`, 1e-3).
- [ ] Benchmark in the test run: six-wheel rover, 4 substeps, 2 boulders: at most 60 microseconds.
- [ ] Commit `feat(ooo-launch-complex): rovers with working suspension over rough ground`.

### Task 5: Motors, steering, driver aids, courses

**Files:** Create `rovers/physics/Drive/*`, `rovers/physics/Parts/PartCatalogue.cs`, `assets/Content/rover-parts.json`,
`rovers/lab/Courses/*.json`, tests `DriveTests.cs`, `CourseTests.cs`.

**Interfaces:**
- Produces:

```csharp
public sealed record MotorSpec(string Id, float StallTorque, float PeakPower, float NoLoadSpeed, float Efficiency, float BrakeTorque, float CopperLoss);
public sealed class PartCatalogue
{ public static PartCatalogue Load(IEnumerable<(string Name, Stream Json)> files, List<string> problems); public WheelSpec? Wheel(string partId); public MotorSpec? Motor(string partId);
  public SuspensionSpec? Suspension(string partId); public bool IsCore(string partId); }
public static class RigBuilder                        // used by the lab and by the game
{ public static RoverRig Build(IReadOnlyList<PlacedPart> parts, float totalMass, Matrix4x4 totalInertia, Vector3 centreOfMass,
    float gravity, List<string> warnings); }
public readonly record struct PlacedPart(int Index, int Parent, string ParentConnector, string PartId, Vector3 Position, Quaternion Orientation);
```

  `RigBuilder` finds chains of suspension, motor, wheel hanging on **any** part (a part not in the catalogue has an empty `PartId`), motors and
  wheels straight on a body included; takes the rover axes from the core, and from the suspensions' own axes when there is none (then nothing
  drives); pairs rocker-bogies as parts.md says; sets corner springs from the load each corner carries at `gravity`.
- [ ] Body independence tests: `Same_wheels_on_a_foreign_body_give_the_same_rig`; `Forward_follows_the_core_at_any_angle` (body turned by 90 degrees about
  each axis, core kept); `Suspension_tilted_on_a_round_tank_still_works`; `No_core_rolls_but_does_not_drive`; `Second_core_can_be_chosen`;
  `Rocker_bogies_on_different_parts_still_pair`.
- [ ] Tests: motor at stall, no load and power limit; steering angles for a four, six and rocker-bogie layout against the Ackermann formula;
  turn on the spot turns in place (centre moves under 0.3 m in one turn); traction limit holds slip under 0.4 on `luna`; steering limit
  keeps the Moon Buggy from tipping at full speed; braking from 5 m/s; holding a 15 degree slope; every ready-made rover of
  parts.md built with `RigBuilder` drives each course with the verdict written in its file.
- [ ] Courses: `level`, `slope15`, `slope25`, `rocks-small`, `rocks-big`, `ridge-jump`, `bumps-fast`, `crater-rim`.
- [ ] `rovers-lab drive|bench|sweep` work; tune with `sweep`; write the final numbers into parts.md and physics.md.
- [ ] Commit `feat(ooo-launch-complex): drive, steer and brake rovers over test courses`.

### Task 6: Parts in the game's catalogue

**Files:** Create `assets/OutOfOptionsRovers.xml`, `tools/check-parts.py`, `tests/game/scenarios/parts.json`, `tests/game/shots/parts.json`.
Modify `OutOfOptions.LaunchComplex.csproj`, `mod.toml`.

**Interfaces:** Consumes parts.md, `rover-parts.json`, meshes from Task 20 (block-out until each model lands under the same name).

- [ ] Part XML for all parts of parts.md, after `mods/the-dish/assets/TheDish.xml`: category `OutOfOptions`, connectors, masses, hulls, batteries,
  `PowerConsumer`, picking meshes, thumbnails.
- [ ] `check-parts.py`: ids, sub-part order, connectors, pivots, masses and mesh names agree between parts.md, the XML, the JSON and the GLBs;
  runs in CI. See it fail on a changed pivot, then pass.
- [ ] In the game: every part loads, shows an icon, attaches as intended to our chassis and to a stock tank, panel and strut; `parts.json` scenario passes.
- [ ] Commit `feat(ooo-launch-complex): rover wheels, motors, suspensions and bodies as parts`.

### Task 7: Rovers roll in the game

**Files:** Create `rovers/game/Build/*`, `rovers/game/Physics/*`, `rovers/game/AgentCommands.cs`, `tests/game/vehicles/*` through
`tools/make-rovers.py`, scenarios `stand.json`, `roll.json`, `boulder.json`. Modify `RoverSystem.cs`, the upgrade map.

**Interfaces:**
- Produces:

```csharp
internal sealed class RoverInstance { public RoverSnapshot Latest { get; } public void Submit(in DriveCommand command); }
internal sealed class RoverRegistry { public ReadOnlySpan<RoverInstance> Rovers { get; } public RoverInstance? Find(Vehicle vehicle); public void Refresh(); }
```

  Bridge commands: `rover.state` (readiness, faults, per rover: wheels, loads, slip, sinkage, speed, step time in microseconds),
  `rover.drive {throttle, steer, brake, spin, seconds}`, `rover.course {name}` returning a trace.
- [ ] Implement integration.md "Hooks" (first three rows), "Threads and data" and "One step". Boulder hits: in the postfix call
  `ClutterStatics.ReportHit(0, ...)` and then `ClutterStatics.ApplyPendingHits(sim)`, because the pass start clears earlier reports. Skip rovers that are not near ground before any other work.
- [ ] Scenarios with expectations: the Surveyor stands on the pad and on open Moon ground with six loads within 25 % of even, sinkage within
  the physics page's range, no drift over 20 s; rolls 50 m; climbs a boulder; the `Tank Crawler` and the `Plank` do the same on their stock bodies; two rovers side by side; a wheel removed while rolling.
- [ ] Compare the height grid with the visible ground in pictures (wheels neither float nor sink more than 3 cm beyond the
  reported sinkage); settle the spacing and write it into integration.md.
- [ ] `rover.state` step time at most 120 microseconds for the Surveyor in the game.
- [ ] Commit `feat(ooo-launch-complex): rovers stand, roll and climb boulders in the game`.

### Task 8: Driving, parking, time and power

**Files:** Create `rovers/game/Control/*`, scenarios `drive-keys.json`, `warp.json`, `power.json`, `crewed.json`.

- [ ] integration.md "Keys", "Parking and time compression" and "Power" exactly. `DriveKeys` reads the held vehicle inputs before
  `PrepareWorker` uses them and removes them while the rover drives on the ground.
- [ ] W and S ramp a **set speed** that stays when they are released (Alex, 2026-12-16); integration.md "Keys" has the rules.
  `DriveCommand.TargetSpeed` (Task 5 round 3) carries it. The window and `rover.state` show set and true speed.
- [ ] The HUD of integration.md "HUD" (Alex, 2026-12-16): vertical set speed bar that fills and can be clicked and dragged, true motor
  speed, turn radius, lamps. Its mapping from pixels to speed and back is pure and tested; a scenario clicks it.
- [ ] Tests for the set speed: ramps and stays; waits 250 ms at zero both ways, then changes direction; zero on X, Space, power off, losing control and leaving
  the rover; kept with the map open and while the clock is compressed.
- [ ] Tests (headless, pure logic): key table to `DriveCommand`; parking state machine (`Off`, `Idle`, `Moving`) with its thresholds and timing.
- [ ] Scenarios: W/A/S/D through `vehicle.input` drive the Scout and, with a seated kitten, the Moon Buggy, which keep their speed within 5 % for
  10 s after W is let go; Space does not stage; with 1 000x
  chosen while driving, the chosen speed stays 1 000x, the clock's measured pace is at most 10x and at least 2x, every contact step is 1/60 s or
  less, and the pace is above 900x within 3 s of the rover standing; an off, an idle, an orbiting and a rocket-borne rover each leave the pace
  at the chosen speed; after a day at 10 000x a parked rover stands within 1 mm of where it was; cruise at 100x for 2 km over boulders gives the
  same faults (none) and the same slip range as at 1x; a flat
  battery stops the motors; switching off restores all vehicle keys.
- [ ] Commit `feat(ooo-launch-complex): drive rovers with WASD and keep time compression free when parked`.

### Task 9: Wheels and arms that move

**Files:** Create `rovers/game/Looks/Poser.cs`; shot list `tests/game/shots/rovers.json`.

- [ ] integration.md "Looks": every moving sub-part of parts.md follows the snapshot, interpolated; springs and dampers aim at and stretch
  between their ends; nothing written at rest; works with the interface hidden.
- [ ] Unit test of the pose maths (hub position from the posed parts equals the solver's within 1 mm at both ends of travel).
- [ ] Pictures: each ready-made rover at rest, steering, twisted over a boulder, in the air.
- [ ] Commit `feat(ooo-launch-complex): see the suspension work`.

### Task 9b: Part data in the part's own XML

Asked for by Alex, 2026-12-16: the physics numbers are part-level XML, so that anyone can ship a wheel of their own (mesh, textures,
data, no code) and it just works with ooo-launch-complex installed. Runs first in batch B; replaces `rover-parts.json`.

**Files:** Create `rovers/game/Build/RoverPartXml.cs` (element types and the hook), `docs/rovers/making-parts.md`,
`tests/game/mods/ooo-rovers-sample-wheel/` (the proof, never shipped). Change `PartCatalogue`, `RoverPartList`, the lab's loading,
`tools/check-parts.py`, `assets/OutOfOptionsRovers.xml`. Delete `rover-parts.json` and the `RoverParts/` folder.

- [x] One element per family inside `<Part><Components>`: `OutOfOptionsWheel`, `OutOfOptionsMotor`, `OutOfOptionsCorner`, `OutOfOptionsRockerBogie`,
  `OutOfOptionsCore`, `OutOfOptionsBattery`, `OutOfOptionsChassis`. The prefix keeps them clear of what the game may add one day. Attributes carry the
  names and SI units of the JSON, in the game's capitals: `<OutOfOptionsWheel Radius="0.409" Width="0.23" RadialStiffness="6800" .../>`.
  Types extend `ModuleBase.TemplateDataBase`; a postfix on `XmlHelper.BuildAttributeOverrides` adds them to `PartTemplate.Components`
  (branch `feat/party-light`, `mods/party-light/src/Hooks.cs`, does this and is proven in the game). It must run before the game
  first reads content. They are data only: no module is created and nothing is written into saves.
- [x] Every property of the JSON is an attribute, for every family; only mass is not, it is the part's own. Our parts write all of them out,
  as complete examples to copy (Alex, 2026-12-16).
- [x] Only what defines the part is required: for a wheel `Radius`, `Width` and `RadialStiffness`. The rest has stated defaults, mass
  comes from the part itself, spin inertia from mass and radius. Ranges and the skip-with-a-log-line rule stay as they are.
- [ ] One source: the game reads the loaded part templates, of every mod; the lab and the checks read the same XML files without the
  game. No part ids in code: moving sub-parts are found by their `Key` (`Wheel` turns), named in making-parts.md as the contract.
- [x] Every number of every part is the same before and after (a test against the last JSON, then the JSON goes).
- [x] Proof in the game: the sample wheel, an asset-only mod in a folder of its own, shows in the editor, carries a rover and
  turns. Find out and write down what a player sees with such a mod but without ooo-launch-complex.
- [x] making-parts.md: a whole wheel from mesh to rolling, every attribute with unit, range, default and what it changes on the ground.
- [x] Everything in contracts.md "The part data line" holds, rule by rule; its "Not met yet" note goes. An architecture test fails on a part
  id in the code of `src/`, `rovers/game/` and `rovers/physics/`.
- [x] Contract note: when the game gets wheels of its own, these elements go, with a page on moving over (contracts.md). Touchpoint row.
- [x] Commit `feat(ooo-launch-complex): wheels, motors and suspensions are described in part XML, so anyone can add their own`.

Done 2026-12-16, but for one point: the lab and the physics tests (another agent's ground then) still read
`assets/Content/rover-parts.json`, now written from the XML by `tools/check-parts.py --write-json` and checked against it;
the game reads the XML only and the JSON no longer ships. Moving the lab and the tests to the XML closes it.

### Task 9c: Soft wheels flatten

Asked by Alex, 2026-12-16, on the condition that it is not expensive. After Task 9b.

- [ ] Use the game's own part dents: `MeshIndirect.vert` and the shadow shaders apply `DentField.glsl` per instance (centre, radius,
  direction, depth in sub-part space, at most `FxDeformation.MaxDents`, off with the game's deformation setting). Per soft wheel one dent
  at the deepest contact of the snapshot, toward the hub, depth the tread's give, centre turned back by the wheel's spin. Radius from the
  contact length, at least 1.6 x depth (the field folds over where its slope passes 1). Never saved, never added to the craft's real
  dents, which keep their places.
- [ ] Only wheels whose give is visible (over 5 mm), only on screen, nothing while parked and unchanged. `PartTreeRenderData` caches the
  gathered dents: find out what refreshing it every frame costs.
- [ ] Check first, each can end it: a wheel without impact dents is drawn by the pipeline that applies dents; our dents never count as
  damage; the game's deformation setting at off draws the wheel round, no error; the tread has enough vertices for a smooth dimple.
- [ ] Frame time with five rovers driving, with and without: over 0.1 ms, or changed shaders needed, and it is left out, with the
  numbers in integration.md.
- [ ] Commit `feat(ooo-launch-complex): soft wheels flatten where they meet the ground`.

Built 2026-12-16 with the game's part dents; Alex saw the picture with the flattened hub and chose this look over a shader of our own.
`rovers/game/Looks/SoftWheelLooks.cs` (switch `rover.softWheels`, on by default): a postfix on
the private `PartTreeRenderData.RefreshDentCache` appends one dent per spinning sub-part of a wheel whose give (load through
`WheelGive.Force`, inverted) passes 5 mm, after the craft's real dents in the same slot, and forces the cache to rebuild next frame.
Checked: the wheel without impact dents is drawn by the dent pipeline once `_dentCacheDentsEnabled` is set; real dents keep their
places; other craft untouched; with the game's deformation setting off nothing is added.
- Cost (`soft-wheels-perf`, `--profile perf`, five rovers driving on the Moon): 2.569 ms mean off, 2.568 on, 2.560 off again, so no
  measurable change; the hook itself 8 us a call, about 28 us a frame for the five.
- Looks (`shots/soft-wheels.json`, Moon Buggy): on the Moon the true give is 10 to 15 mm and the flat cannot be told from the round
  tyre; at Earth weight the give is several centimetres, the dent's sphere (radius 1.4 x the contact half length) reaches the hub,
  whose disc turns into a rounded square, and the bottom of the tread lifts in one round dimple rather than a level flat. The field is
  spherical along one direction: it cannot keep to the tread ring, flatten across the width, or leave the rigid hub round.
- What our own soft-wheel shader would take: a vertex shader variant of `MeshIndirect.vert` and of the shadow pass vertex shaders
  (`ShadowPassNoPush`, the depth pre-pass) for wheel meshes only, with the same per-instance layout and descriptor sets as the game's
  part pipelines; displacement in the wheel's own cylinder coordinates (radius from the axle, clamp to the chord the ground cuts, only
  vertices beyond a hub radius from part XML, bulge on the sidewalls), normals bent the same way; its own pipeline and draw list hooked
  into the part render passes. Upgrade risk high: every game change to the part shaders, their bindings or passes must be copied.
  Expected cost: a few microseconds on the CPU and one extra pipeline switch and draw per wheel mesh per pass, well under 0.1 ms.

### Task 9d: The player's motor settings

Asked by Alex, 2026-12-16. After Task 9b, before 9c.

- [x] integration.md "Motor settings". `SetSpeed.Step` and `Top` take the rover's maximum and rate from the rig instead of the 4 s rule;
  `SpeedChange` joins the motor's XML attributes and making-parts.md.
- [x] Find the way to keep a setting on a part through design files, copies, symmetry and saves that loads without ooo-launch-complex (Spacecat
  Spiff's `SpiffAnchorSerializers` adds an element to both serializers; check what the game does with it when the mod is missing).
- [ ] Defaults per motor from the `slip` runs: W on `luna` within the limits of feature D10 without leaning on the traction limit.
- [x] Tests: lowest maximum and slowest rate win; a lowered maximum brings the set speed down; round trip through design and save; out of
  range values. Scenario: change both in flight, drive, save, load, the same.
- [x] Commit `feat(ooo-launch-complex): set each motor's top speed and how fast it speeds up`.

Done 2026-12-16 except: defaults per motor are a first choice (S and M 0.5, L 2, XL 3 m/s per second), not yet from slip
sweeps; the windows for the settings come with Task 10; `SetSpeed` itself (rovers/physics) still has the 4 s rule, which the game
side scales.

### Task 10: Window, ready-made rovers, saves

**Files:** Create `rovers/game/Ui/*`, `rovers/game/Saving/*`, `assets/Vehicles/*`, scenarios `window.json`, `editor.json`, `save.json`.

- [x] integration.md "Window" and "Saving". `RoverService` implements `IRoverService` and is offered to the registry.
- [x] Boulders are solid only with the game's setting "[Experimental] Enable Collisions" (`GameSettings` `GroundClutterCollisions`, off by
  default). The window says so when it is off and offers a button that turns it on and saves it; the mod never changes it by itself. The
  listing says it too.
- [x] Tests: save file round trip; schema 1 read; unknown newer schema left untouched on disk; damaged file leaves defaults and one log line.
- [x] Scenarios: load each ready-made rover from the window in the editor; save while driving, load, position within 5 cm and no jump in the
  first second; the window names a craft with one wheel or a lone rocker-bogie.
- [x] Commit `feat(ooo-launch-complex): a rover window, ready-made rovers and saved settings`.

Done 2026-12-16, with gaps written in integration.md "Window" and "Saving": no wheel top view, forward arrow, track,
tipping angle, steering mode or aids in the window; the ready-made rovers are the part test craft (Scout, Surveyor, Hauler, Dune Runner);
position after a load is logged, not checked to 5 cm; joint coordinates are not saved. The listing line on collisions is Task 13's.

### Task 11: Prove it on the Moon and Mars

**Files:** Scenarios `moon-drive.json`, `boulder-field.json`, `dune-jump.json`, `mars-crawl.json`, `earth-drive.json`, `performance.json`; docs.

- [ ] Each scenario is one `rover.course` per rover with expectations on speed, slip, pitch, loads, airtime and faults, and one picture sheet.
- [ ] Dune Runner leaves a ridge at 20 m/s or more on the Moon, flies, lands on its wheels or tumbles by physics, no faults.
- [ ] Performance: frame time with and without five rovers (`bridge.frameTimes`), solver time per rover, zero allocations.
- [ ] Fix what is found (the headless lab first), adjust physics.md and parts.md.
- [ ] Commit `fix(ooo-launch-complex): tune rovers on the Moon, Mars and Earth`.

### Task 12: Dust and tracks

**Files:** `rovers/game/Looks/TireTracks/`; scenario `tire-tracks.json`. Dust is separate.

- [ ] Dust by the game's particle emitters (see Blasto's surface dust in `mods/blasto`), at most 8 alive, stronger with slip, none on `hard`.
- [x] Tire tracks from solved soil contact through an instanced projected-depth pass. The owner's global adjustable count
  supersedes the earlier 400 per-rover limit. Default 2048, maximum 8192, 0 disables the effect. Capacity and frame cost verified in the game.

### Task 13: Listing and finishing docs

- [ ] `mod-listings/mods.json` entry with pictures, `node mod-listings/generate.ts`; root README; upgrade map complete; README for players; every
  docs page `status: stable` with what was verified; `dotnet build ManyMods.slnx -c Release` and all tests and stage checks pass.
- [ ] Commit `docs(ooo-launch-complex): describe the rovers for players and maintainers`.

Partly done 2026-12-16: mods.json entry (no pictures yet: no showcase shots of rovers), generator run, root and player README,
upgrade map rows for every hook so far, ManyMods.slnx Release build, Architecture and Game tests and both stage checks pass.
Not done: pictures; docs pages stay `status: draft` because several features are only partly verified (features/rovers.md);
the physics tests are 122/124 with the physics agent's uncommitted work in the tree.

---

### Task 20: Art pipeline and block-out of every part

**Files:** Create `art/{make.ps1,geo.py,surfaces.py,bake.py,export.py,check.py,preview.py,dims.json,blockout.py}`, all block-out GLBs in `assets/Meshes/`.

- [ ] Read parts.md, art.md, `mods/the-dish/art/*` and its docs. `dims.json` holds parts.md's numbers; scripts read only it.
- [ ] Block-out: every mesh name of parts.md as a simple closed shape with true size, pivot and axes, plus picking meshes and hulls, and flat
  1 x 1 k textures per set. `check.py` verifies names, pivots, bounds against `dims.json`, one primitive, no open edges, triangle budgets.
- [ ] Pilot: `WheelChevron` complete (model, bake, export, preview beside the photograph), to prove the surface look.
- [ ] Commit after the block-out and after the pilot.

### Task 21: The other four wheels

- [ ] `WheelScout`, `WheelFineTread`, `WheelMesh` (real woven wires), `WheelSpring` (real coils), each with art.md's checklist. Commit per wheel.

### Task 22: Motors and corner suspensions

- [ ] `MotorS..XL`, `CornerL`, `CornerXL`; checked posed at both ends of travel and full steering for gaps and clashes. Commit per family.

### Task 23: Rocker-bogies and mast

- [ ] `RockerBogieS`, `RockerBogieM` left and right, `Mast`; posed at the limits. Commit per family.

### Task 24: Cores, batteries and chassis

- [ ] `CoreS`, `CoreM` first (forward arrow readable from 5 m), `BatteryS..L`, then `ChassisS`, `ChassisM`, `ChassisL`, `ChassisDune`; seats, cores, batteries and solar panels of the ready-made rovers fit. Commit per chassis.

### Task 25: Fidelity pass

Done by the planning model, not an implementer: judge every part beside its photographs and in the game, refine shapes and surfaces,
run art.md's checklist, commit per family.

## Acceptance of the whole

1. Small, medium and large robotic rovers and two crewed ones can be built, launched and driven with WASD, and so can one whose body is only
   stock parts.
2. Boulders are rolled over, pushed or stopped at according to size, speed and suspension, in the headless checks and in the game.
3. Every row of physics.md "Checks" passes. No faults in any scenario.
4. Time compression is free whenever no rover drives, and while one drives only the clock's pace drops, never the chosen speed.
5. Solver cost within budget, no allocations per step.
6. Architecture tests hold the rules of AGENTS.md.
