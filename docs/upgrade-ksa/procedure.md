---
type: Runbook
title: KSA upgrade procedure
description: The step-by-step playbook for moving every mod to a new KSA build - pin, diff, build-as-alarm, silent-break sweep, render and shader checks, fix, verify in game and record.
tags: [ksa, upgrade, runbook, harmony, reflection, shaders, rendering]
resource: ../../build/ksa-game-assemblies.env
generated: { by: claude-code/opus-5.5, at: 2026-12-11T13:30:00Z }
status: stable
---

# Inputs

| Name | What | Where |
|---|---|---|
| `NEW` | The build being upgraded to | `../ksa-game-assemblies/current/` (`dll/`, `decomp/`, `Content/`, `version.json`) |
| `OLD` | The build the repository was last verified on | `../ksa-game-assemblies_prev/current/` |
| Pin | What CI compiles against | `build/ksa-game-assemblies.env` (`KSA_GAME_VERSION`, `KSA_ASSEMBLIES_REF`) |
| Game | For in-game checks only, never for compiling | `C:\Program Files\Ahwoo\Games\Kitten Space Agency` on Windows (the harness finds it) |
| Last record | What the previous hop found | newest file in [builds/](index.md#build-records) |

Check `NEW/version.json` `build` matches the installed game before any in-game pass, and that `OLD` is the
build named in the last record. If they are not adjacent, the changelog gap is in no `version.json` on
disk: say so and rely on the source diff (step 3) for the gap.

# Steps

Each step catches a different class of break; none is enough alone. A green build clears only typed
bindings; strings, shaders, formats, offsets and ordering never fail to compile.

## 1. Pin and build (the alarm)

1. Edit the two lines in `build/ksa-game-assemblies.env` and `game.version` in `harness/ksa-agent.json`.
2. `dotnet build ManyMods.slnx -c Release`. Every error is a renamed, removed or re-signatured member;
   the error list is the first work list. Map each to its mod's [touchpoint map](index.md#touchpoint-maps).
   A wall of `CS0246` on `KSA`/`Brutal` means the DLL path resolved wrong, not a game rewrite.
3. Toolchain drift counts: `Brutal.*` and `Brutal.ImGui` ship with the game, so nullability or ImGui API
   changes break UI code with no KSA member involved.

## 2. Read the changelog against the subsystem map

Scan `NEW/version.json` `commits[]` and mark every line that hits a subsystem in
[game subsystems](game-subsystems.md). That page says which mods to open for each. Renderer, shader and
lifecycle lines are never "cosmetic".

## 3. Diff the sources

```sh
diff -rq ../ksa-game-assemblies_prev/current/decomp ../ksa-game-assemblies/current/decomp   # which files moved
diff -rq ../ksa-game-assemblies_prev/current/Content ../ksa-game-assemblies/current/Content # shaders, XML
git diff --no-index ../ksa-game-assemblies_prev/current/decomp/KSA/X.cs ../ksa-game-assemblies/current/decomp/KSA/X.cs
cmp ../ksa-game-assemblies_prev/current/dll/KSA.dll ../ksa-game-assemblies/current/dll/KSA.dll
```

A decomp diff inside a DLL that is byte-identical is decompiler noise. For each touchpoint whose
"Look in" file changed, read the diff, not just the member.

## 4. Sweep what the compiler cannot see

Do this on every hop, even with a green build. Each touchpoint map marks these rows `high`.

* **String reflection** (`AccessTools.Field/Method("name")`, `Traverse`, `GetField`, type names as
  strings): `rg` the exact name in `NEW`. Explicit overload arrays match the full parameter list, so a new
  optional trailing parameter makes the lookup return null.
* **Harmony argument names and `___field` injectors** bind by name; a rename makes the patch refuse to
  install, usually swallowed at startup. Transpilers match IL shapes; re-read the target method body.
* **Lifecycle order**: diff callers and order of every hooked lifecycle method (load, system swap, save,
  unload), not just the method itself.
* **Struct layouts and byte offsets** written into GPU buffers: diff `[StructLayout]` declarations.
* **Ownership moves**: members that moved to another class (5999/6000 moved terrain and atmosphere from
  `Astronomical` to `Celestial`/`CelestialTerrain`) break reflection field walks and typed calls alike.
* **Content ids and XML schema**: ids the mod looks up, attributes it reads or patches, new required
  attributes (6045 made `Name` required on destination rows and orbit rules).

## 5. Render, GPU and shader coupling

Render internals churn fastest and are rarely complete in the changelog. For every mod with rows of kind
`pipeline-format`, `descriptor-layout`, `shader-include` or `shader-anchor`:

* Diff `Content/Core/Shaders/Common/*.glsl` (`Global.glsl`, `Lighting.glsl`, `Shared.glsl`, `GBuffer.glsl`):
  a UBO member added before one a mod reads moves its offset silently.
* Diff render-target formats and sample counts (`MultiRenderTarget`, `RenderTarget`, `RenderImage`,
  `Program.OffscreenTarget`, pre-pass data). A pipeline built for the old depth or colour format fails
  Vulkan validation or draws nothing.
* Find which pass the mod records into (`PrePassRenderer`, `SuperMeshRenderSystem`, `GridPass`,
  `ResolveAttachments`, planet and clutter renderers) and check it still runs, in the same order, with the
  same attachments bound.
* Recompile any mod GLSL against the new includes (mods with shader validation scripts run them).

## 6. Fix, then verify in game

* Fix the code from the new decomp; never stub a feature out to get green. If a feature must be disabled
  for this build, make it fail closed with a log line and say so in the build record.
* Fail-closed version gates (code that refuses to run on an unaudited build) must be re-audited and moved
  to the new build, not just bumped.
* Build each mod in Release, run its checks (`tests/`, host-contract tools), then
  `python3 tools/release/validate-stage.py` on its stage: release ZIPs never contain game or StarMap DLLs.
* In game: `harness/ksa-agent --mod <id> launch --build`, then `run smoke` and every one of the mod's scenarios
  (`mods/<id>/docs/game-tests.md`; the touchpoint map's "In-game acceptance" names the scenario per item).
  A scenario that fails on the new build is either a mod break or a scenario that leaned on game behaviour
  that changed; fix whichever it is, and turn any check you had to do by hand into a scenario step. Read the game log for patch-install failures and Vulkan validation
  errors. One game per harness instance; run mods one after another.

## 7. Record

1. Write `builds/<build>.md` (a copy of the previous record's shape): game changes that mattered, what
   broke per mod, what changed, what was verified and how, what remains unverified.
2. Update every touched touchpoint map: rows, `verified_build`, `verified_how`, upgrade history.
3. Update [game subsystems](game-subsystems.md) when a new kind of game change bit a mod.
4. Add a line to [log.md](log.md) and the build to [index.md](index.md).
5. Commit per mod: `fix(<id>): support KSA <build>` (players read it), plus `build(repo): pin KSA <build>`.
6. After the upgraded mods' stable releases, run `node mod-listings/generate.ts`: it raises each listing's
   `game_min` and links the Borea update PRs ([Mod listings](../mod-listings.md#keeping-it-current)).

# Lessons from past hops

* **5939** - an exact overload array stopped matching after a new optional parameter; only the reflection
  sweep found it.
* **5916** - world load moved behind a queue and a new teardown path bypassed a hooked method; every hook
  still bound, the save transaction broke. Diff callers and order.
* **5903** - the game started building a resource only where stock content needs it; mod content outside
  that envelope failed at runtime. Check what a new gate keys on.
* **5919** - members moved to a new class that a reflection field walk never visited.
* **6067** - see [builds/2026.12.7.6067.md](builds/2026.12.7.6067.md): deferred shading, g-buffer,
  D32S8 main depth, pre-pass split and terrain/atmosphere moved to `Celestial`. Lessons that will recur:
  * **New viewport types reach every per-viewport hook.** The vessel reflection probe added six
    `ViewportType.ReflectionProbe` viewports (8 → 14). Four mods needed a change: purrtty drew ghost panels into
    them, wing-walker drew riders into their own vessel's cubemap, blasto's per-viewport slots were sized 8.
    On a new `ViewportType` or `MAX_VIEWPORTS`, grep every mod for hooks that run per viewport.
  * **A game method that starts storing more state breaks "call the game's builder privately" tricks.**
    `PlanetRenderer.CreateRenderPipelines` began writing two shadow pre-pass pipeline fields; blasto's
    snapshot/restore of the fields it knew about would have overwritten the game's own pipelines. Host checks
    should assert the full set of fields a reused game method writes, not just its signature.
  * **Depth+stencil formats change what a view means.** On D32S8 `RenderImage.ImageView` is depth-only and the
    sampled layout is `DepthStencilReadOnlyOptimal`; a mod that begins its own rendering must bind
    `GetRenderView()` (sky-fawkes), and a mod that samples depth must pick its layout from `HasStencil`
    (shared/ProjectedDecals).
  * **Exact overload arrays and removed overloads compile green and fail at patch install.** wing-walker's
    `UpdateSeatedRenderable` lookup and its `AddCrew(KeyHash, string, string)` patch would each have rolled back
    the whole patch set; blasto's three-parameter `CreateRenderPipelines` lookup would have failed init.
  * **Host checks that execute `KSA.dll` code can need the game's logging stack.** The snapshot has no
    `Microsoft.Extensions.*` DLLs; generated host projects add `FrameworkReference Microsoft.AspNetCore.App` so CI
    resolves them without an installed game.
* **6121** - see [builds/2026.12.16.6121.md](builds/2026.12.16.6121.md): the no-signal rule, screen space shadows, reworked
  sun shadows, clutter impostors, a padded aero grid. Lessons that will recur:
  * **A new term in the stock lighting must be mirrored by code that copies it.** Screen space shadows joined every stock
    lit shader; projected decals stayed sunlit inside them. Diff the lighting expression in `ModelPbr.frag`,
    `StaticObject.frag` and `PbrMaterialShadowPrePass.frag`, not only the text anchors.
  * **Drawing inside a game pass means matching its pipelines' dynamic state.** The cascade pipelines moved viewport and
    scissor to dynamic state; a mod pipeline that bakes them in disturbs the game's later draws in the same pass.
  * **A copied game object drops the fields the game adds.** Pebbles rebuilt clutter materials without the new `Impostor`
    and nothing threw. When a content class gains a field, grep for mods that construct or clone it.
  * **Units change and still compile.** The aero grid gained an empty margin, so `Cells * CellSize` no longer measures the
    craft. Read the constants and comments of every type a mod measures with.
  * **One failed project hides the errors of its dependents**, and removed enum members hide in tests, scenarios and
    bridge commands: sweep removed names over the whole repository, not only the build log.
  * **New game rules change what a scenario may do.** Held input and stock buttons on uncrewed craft without signal are
    wiped or refused while every mod is correct; seat a kitten or turn `RequireSignal` off for the scenario.
  * **A check that looks for a game folder must fail, not skip, when the folder is gone** (sky-fawkes
    `check_shaders.py`).
