---
type: Plan
title: Launch complex implementation plan
description: Tasks, interfaces, tests and acceptance for the launch complex of pre-game.
tags: [plan, launch-complex, pre-game]
generated: { by: claude-code, at: 2026-12-15T23:55:00Z }
status: draft
---

# Launch Complex Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:subagent-driven-development. Steps use checkbox (`- [ ]`) syntax.

**Goal:** a space center of glass domes on Earth that kittens walk and drive through, where a craft is built in the VAB, stands there on a
railway platform, rolls out to a pad with a flame trench and launches from that platform.

**Architecture:** all sizes in one `layout.json`, read by the Blender scripts and the code. Models are the game's own static objects, drawn and
collided by a thin layer that adds what the game lacks: culling, glass, glow, shadows, shared colliders. A game-free core
decides where the platform, the dish and the carts are. Two landmarks make the game's own launch menus work with the VAB and the pad.

**Tech Stack:** .NET 10, Harmony and StarMap (compile-only), BepuPhysics types of the game (adapter only), Blender 5.3 Python, ksa-agent harness.

**Spec:** [complex/design.md](../complex/design.md), [complex/integration.md](../complex/integration.md), [complex/art.md](../complex/art.md),
[contracts.md](../contracts.md), [systems/launch-complex.md](../systems/launch-complex.md), [AGENTS.md](../../AGENTS.md). Where this plan and a spec page
disagree, the page wins.

## Global Constraints

- Work only in this worktree (`repos/many-mods-launch-complex`), branch `feat/pre-game-launch-complex`. Commit locally, never push, never open a pull request.
- Several agents share the worktree. Commit only your own paths: `git add <paths>` then `git commit <paths>`. Never `git stash`, `git add -A`, `git reset`, `git checkout`
  of files that are not yours. Files with one owner at a time: the list under "Tracks".
- Leave alone: `rovers/`, `docs/rovers/`, the rover files in `art/` and `assets/` (another thread's work on another branch).
- Commit messages: `type(pre-game): summary`, written for players; the attribution line given in your dispatch; no model names in code, docs or commits.
- Compile against `../ksa-game-assemblies/current/dll` only. No new NuGet packages. No game, StarMap, Harmony or Bepu DLL, and no stock game art, in the payload.
- `complex/core` has no game or Bepu types. Worker-thread code never throws, blocks, allocates per step, logs per step, uses ImGui or the renderer.
- The frame path allocates nothing.
- Every size from `layout.json`. A changed size is changed there, `plan.py` run, and the design page checked.
- Docs move with the code in the same commit (table in AGENTS.md); a game touchpoint gets its row in `docs/upgrade-ksa/mods/pre-game.md`.
- Adapted MIT code keeps its author's notice in the file and in `docs/complex/credits.md`. Andoya's art is CC BY: look, do not copy.
- Game runs: own harness in this worktree, instance `launch-complex`, whole scenarios or shot lists. **One game on this PC at a time**: check for a running KSA
  first and wait if there is one; stop only a game you started. Only the code track runs it, the art track asks through shot lists.
- Subagents do not start subagents.

## Review Focus

- The craft on the platform is destroyed, recovered, or stages while the platform rolls: the platform stops or goes on empty, nothing throws. (Task 7)
- 1 000x time compression chosen during a rollout: the platform arrives exactly, the craft on it, upright. (Task 7)
- A kitten stands across the gap between platform and gallery when it starts. (Task 7)
- Launch menu used twice for the VAB; launch at LC-1 while the platform rolls. (Task 8)
- The editor is left by every way out (launch, menu, escape, load a save): camera and control end on something that exists. (Task 8)
- Save with the platform half way and a craft on it, load: no jump, no fall. (Task 10)
- unscience (Sphinx statics) and pre-game loaded together, in both orders. (Task 5)
- Ground clutter on and off; another mod that adds pads (Andoya) loaded too. (Task 3)
- A solar system without Earth: the system idles without a line per frame. (Task 2)
- The stock pad at LC-39A looks and collides as before. (Tasks 4, 5)

## Tracks

| Track | Tasks | Owns |
|---|---|---|
| Code | 1 to 12 in order | `complex/`, `contracts/`, `src/`, `tests/`, `docs/complex/integration.md`, csproj, slnx, `mod.toml` |
| Art foundation | A1, then A2 | `art/complex/*.py` except modules, `surfaces/`, `assets/PreGameComplex_*.xml`, `assets/Textures/Complex_*` |
| Art modules | B1 to B8, in parallel after A1 | each its `m_<module>.py`, its glb, its xml, its `.blend` |

The code track starts with a **block-out** scene (A1's boxes and simple shells through the real pipeline), so neither track waits for the other.

## File map

```
complex/core/       SiteLayout.cs RailPath.cs PlatformRun.cs DishMotion.cs ParkingBays.cs SceneFile.cs ZoneCuller.cs SiteRay.cs
complex/game/       LaunchComplexSystem.cs SiteFrame.cs ClutterZones.cs
  Drawing/          SiteRenderer.cs StaticShader.cs SiteShadows.cs SiteLights.cs EditorBackdrop.cs
  Physics/          SiteColliders.cs SitePhysicsPatches.cs KittensOnVehicles.cs
  Platform/         PlatformCarrier.cs PlatformLoad.cs
  Launch/           LaunchLocations.cs EditorVisit.cs KittenVisits.cs
  Ui/               ComplexWindow.cs SiteMenus.cs SiteHints.cs
  Carts/            CartYard.cs
  AgentCommands.cs  ComplexSaves.cs
  Content/          layout.json scene.json
tests/PreGame.Complex.Core.Tests/   tests/game/scenarios/complex-*.json   tests/game/shots/complex*.json
```

## Interfaces fixed now

```csharp
namespace MeowSci.PreGame.Complex.Core;

public sealed class SiteLayout { public static SiteLayout Load(string json); /* typed copy of layout.json, throws with the path of a bad value */ }

public readonly record struct SitePose(Vector3 Position, float Heading);        // metres, radians; double where the sum needs it

public sealed class RailPath(SiteLayout layout)
{
    public double Length { get; }                          // from VAB centre to pad centre
    public SitePose At(double distance);                   // distance 0 = VAB, Length = pad; runs straight on beyond both
    public SitePose Platform(double distance);             // chord between the bogie groups
}

public enum RunState { AtVab, Rolling, Stopped, AtPad }

public sealed class PlatformRun(double length, double speed, double acceleration)
{
    public double Distance { get; } public double Speed { get; } public RunState State { get; } public double Target { get; }
    public void Go(double target); public void Stop(); public void Place(double distance);
    public void Advance(double seconds);                   // any length of step, closed form, exact arrival
}

public sealed class DishMotion { public double Azimuth, Zenith; public void Aim(double azimuth, double zenith); public void Advance(double seconds); }
```

`scene.json`: `{"schema":1,"pieces":[{"object","zone","pos","yaw","sphere","distance","shadow"}],"props":[{"object","zone","distance","places":[x,y,z,yaw,scale,...]}],
"lights":[{"kind","pos","dir","range","outer","inner","color","intensity","when"}],"interactables":[{"id","shape","pos","size","yaw"}],"places":[{"id","title","pos","yaw"}],"colliders":[{"object","zone","pos","yaw","sphere"}]}`.
Site frame throughout. Moving pieces (`platform`, `dish-turret`, `dish-bowl`, `centrifuge`) have `"moves": "<id>"` and a pivot.

---

## Code track

### Task 1: Core
**Files:** `complex/core/*`, `tests/PreGame.Complex.Core.Tests/*`, solutions, `ProjectRules` entries.
- [ ] Tests first: layout loads and every bad value names its path; path length, tangent continuity, both end poses, chord heading equals 8 and 0 degrees at the ends; `Advance` in one
  step of 400 s equals 24 000 steps of 1/60 s to 1 mm; reversal while rolling; stop and go; dish goes the short way and respects 0 to 60 degrees; nearest bay; ray against turned boxes and
  cylinders; culling keeps what a brute-force test keeps. Then the code. Commit.

### Task 2: System, site frame, survey
**Files:** `contracts/ILaunchComplexService.cs` and records, `LaunchComplexSystem.cs`, `SiteFrame.cs`, `AgentCommands.cs`, `src/Mod.cs`, csproj.
- [ ] System registered after rovers; starts with nothing to draw; `complex.state`. Architecture tests pass.
- [ ] `complex.survey` (latitude, longitude, radius, step): height grid statistics, slope, sea distance, ground colour, stock pads near. Run it around Cape Canaveral, choose the place by the
  rule on the integration page, write the numbers and the choice to that page. Commit.

### Task 3: Landmarks, flat ground, clutter
**Files:** `assets/PreGameComplexSite.xml`, `ClutterZones.cs`, `mod.toml`.
- [ ] Both landmarks in the game's lists, the ground flat within 0.1 m over the radius of the layout, no tree or rock on the site, clutter on and off, at two graphics levels. Scenario `complex-site`. Commit.

### Task 4: Drawing
**Files:** `Drawing/*` except the backdrop, `SceneFile` use.
- [ ] Block-out scene drawn in place; culling numbers in `complex.state`; no allocation (profiler scenario).
- [ ] Shader change for glow and glass with its fallback, proved by a shot pair of LC-39A before and after. Shadows. Lights at dusk and night. Each with its switch. Shot list `complex`. Commit each.

### Task 5: Standing on it
**Files:** `Physics/*`.
- [ ] Statics per simulation; a kitten walks from the plaza up the steps through the reception, up the stair to mission control and along the gallery (scenario `complex-walk`, positions checked);
  a jetpack kitten does not pass a dome; a stock craft dropped on the plaza rests. Sphinx together in both orders. LC-39A still stands a craft.
- [ ] Kittens on landed vehicles. Commit each.

### Task 6: Visiting
**Files:** `Launch/KittenVisits.cs`, `Ui/ComplexWindow.cs`.
- [ ] A roster kitten appears at each place of `scene.json`, upright, on the floor, controlled; used again it moves the kitten instead of making another; the roster stays consistent. Window with Visit. Scenario `complex-visit`. Commit.

### Task 7: Platform
**Files:** `Platform/*`.
- [ ] Drawn, collides, rolls empty; carries a craft (default rocket) to the pad and back, within 2 cm of its place on the deck and 0.1 degrees of upright; a kitten walks on it under way; time
  compression; engines; loss of the craft. Scenario `complex-rollout`, with pictures from mission control and the pad. Commit.

### Task 8: Launch from the VAB, editor
**Files:** `Launch/LaunchLocations.cs`, `Launch/EditorVisit.cs`, `Drawing/EditorBackdrop.cs`.
- [ ] Launch menu and editor, both locations; occupied platform question; kitten in, editor, launch, kitten back, craft behind the glass; backdrop. Then launch the default rocket from the rolled-out platform to 1 km.
  Scenarios `complex-launch`, `complex-editor`. Commit each.

### Task 8b: The editor inside the VAB, horizontal building
**Files:** `Editor/VabRoom.cs`, `Editor/BuildDirection.cs` (instead of `Drawing/EditorBackdrop.cs`).
- [ ] As the integration page says. Grab, snap, symmetry, undo, gizmos, thumbnails, orthographic view and free camera still work in the room; picking a part under the pointer is right; a craft launched from here stands on the platform as built.
- [ ] Horizontal toggle: a tank and a frame in both modes; connector snap; save and load of the craft. Scenario `complex-editor`. Commit each.

### Task 8c: Proving grounds terrain

The height map, its XML and the error table are ready in `art/complex/proving_terrain.md` (Earth decal slot 15 of 16); obstacles already stand at the heights of `proving_heights.json`. Rovers read the same float32 height function as the ground is drawn with, so measure before patching its 175 mm error.
- [ ] Second decal with our height map, biome, exclusion of trees, agreement of mesh, physics and height function. Scenario `complex-proving`. Commit.

### Task 9: Menus and the dish
**Files:** `Ui/*`.
- [ ] Right click menus and hints on every interactable, by pointer in the harness; dish turns by slider, stows, tracks; stays put under time compression jumps. Scenario `complex-dish`. Commit.

### Task 10: Saving, failure, switches

Also "Extending with data" of the [integration page](../complex/integration.md): interactables act by `action` from the scene file, `ComplexScenes/*.json` of other mods is merged, no ids of things in code. Prove it with a test mod made of XML, one mesh and one scene file only (a new building with a floor, a lamp and a sign), and with a broken scene file.
- [ ] Save section with schema 1, round trip in all platform states, newer schema untouched. Each failure row of the integration page forced once. Scenario `complex-save`. Commit.

### Task 11: Golf carts (after the rovers thread's Task 8)

Rover driving is there since 2026-12-16: `feat/pre-game-rovers` d23c14a (keys, HUD, parking, power, moving parts) and 1d520f4 (several rovers at once). The same branch is moving wheel and motor data from `rover-parts.json` into the part XML; write the carts' data in that form, so start once it is committed there.
**Files:** `Carts/*`, `assets/PreGameCarts.xml`, `RoverParts/launch-complex.json`.
- [ ] Rebase on `feat/pre-game-rovers`. Cart parts, spawn and return of carts, a drive from the plaza up the pad ramp and back to a bay. Without rovers: props and a hint. Scenario `complex-carts`. Commit.

### Task 12: Life and speed
- [ ] Centrifuge turns, beacons blink, the crane hook sways, kittens at the consoles (posed from the game's own character at run time, nothing shipped), drawn within 60 m. Budget of the integration page measured at
  six views, numbers written there. Commit.

## Art track

### Task A1: Pipeline and block-out
**Files:** `layout.py`, `kit.py`, `domes.py`, `materials.py`, `export.py`, `check.py`, `preview.py`, `make.ps1`.
- [ ] Every module exists as simple shapes with correct colliders, places, lights and interactables, exported; `scene.json` loads in Task 1's reader; checks pass; a sheet of previews. Commit.

### Task A2: Surfaces
- [ ] All tiling materials and atlases of the art page. Each shown on a 12 m wall and a sphere in daylight beside its photograph; no visible repeat within 4 tiles for floors. Commit in groups.

### Tasks B1 to B8: Modules
B1 `shells`. B2 `railway` and platform. B3 `pad`. B4 `vab`. B5 `admin`. B6 `science` and the `Builds` atlas. B7 `crew`. B8 `grounds`, `dish`, `cart`. Each also makes the props it needs first (owner table in `kit.py`).
B9 `proving` (terrain script, track, obstacles, workshop). B10 `engines` (test stands, bunkers).
- [ ] Reference sheet, model, colliders, dressing, lights, checks, previews at kitten height beside photographs, `.blend`, commit.

## Last pass

### Task F1: Fidelity (planner's model)

**On hold (2026-12-16) until every function works and the owner says go.** Open art points from the first versions:

- Surfaces: asphalt, carpet pattern, blotches on rail steel up close, cast concrete plain from afar, firebrick too regular, EpoxyFloor still a stand-in; `RailHead` belongs on the rails' top faces (railway, pad).
- Admin: living wall reads as a mosaic, path tone hard to see, back of Mission Control dark at night, chairs and sofas blocky (also used by the Astronaut Hall).
- Astronaut Hall: water pale, suit gloves and boots blocky, walls need trim, station numbers and umbilicals never looked at.
- Science Center: rocks pyramid-like, red sand looks like terrazzo, vacuum chamber faceted, Builds atlas to be baked again with `scuff` and `low`, no walk route through the airlock and labs in `check.py`.
- Engine site: small piping and cables, soft berms instead of hard hulls, blast doors, darker than needed at night, no walk route to the deck of stand 1 or into the bunker.
- Pad and bubbles: tower lacks clutter, caps of cut cells, slots in the forks.
- Night: the Astronaut Hall mast lamps and one VAB work lamp burn out to white from outside, the VAB floods glare from above, the entrance steps lie in the dark between two lamps, the pad is dim from across the field.
- Everywhere: interiors and dusk too dark in the game; wear as in [art](../complex/art.md).
- [ ] The final list of the art page, room by room, from in-game pictures: day, dusk, night. Fix what fails in modules and surfaces, twice round.

### Task F2: Wrap up
- [ ] Docs, upgrade map, game tests page, listing, whole test run in one go, notes for the owner.
