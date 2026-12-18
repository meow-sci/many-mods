# pre-game: agent notes and constitution

Read the root [AGENTS.md](../../AGENTS.md) first. Start with the [overview](docs/overview.md) for what's implemented
and the [known issues](docs/known-issues.md) for what's open. The [OKF index](docs/index.md) links to the feature
sets and design docs. Use the [test guide](docs/game-tests.md) to build, run the headless suites and verify both
systems in an isolated KSA instance.

pre-game turns KSA into a game to play through (missions, goals, science trees) and, until the game has them, fills the
gaps that needs. It has two systems: **rovers** and the **launch complex**.

## Articles

1. **Everything here is a stopgap.** KSA will get its own version of each system. When it does, ours is removed and the
   game's is used. No system is built so that this becomes hard. Never copy a game feature that already exists.
2. **Systems meet only through contracts.** A system is one or more assemblies of its own. Other systems, the entry
   project and future missions see only the interfaces and records in `contracts/` (`MeowSci.PreGame.Contracts`). No
   system references another system's assembly; the project references enforce it and `tests/PreGame.Architecture.Tests`
   checks it.
3. **Contracts speak the game's language, not ours.** They say what a player or a mission can ask ("is this vehicle a
   rover", "how far has it driven", "switch it on"), never how the stopgap works (no bristles, no substeps, no Harmony).
   A contract must be something an adapter over the game's own future feature could answer.
4. **Every system has an exit.** `docs/systems/<id>.md` states what the game lacks, the signs that the game has gained it,
   how to switch over (an adapter behind the same contract), what to delete, and what happens to craft and saves. A
   system without that page is not finished.
5. **Every system can be switched off** on its own, at startup and by a failed patch, without harming the others: it then
   reports itself unavailable through `ISystem.State` and the rest carries on.
6. **Physics lives outside the game.** Simulation code has no game types, is deterministic, allocates nothing per step
   and is tested headless. Only the adapter layer touches KSA.
7. **No skipped physics, no blocked clock.** A simulation never takes longer steps under time compression. While it is
   really needed it slows the game's clock through `IClockPace`; the player's chosen compression is never changed or
   refused. Anything switched off, parked, unused or away from the ground costs nothing and leaves the clock alone, so
   orbits run at any speed.
8. **Saved data is versioned** (`"schema"` number, one migration per step, unknown newer versions left untouched), and
   part ids, sub-part order and connector keys never change once released.
9. **Reference material stays with the model.** Every modelled part keeps its photographs with source and licence
   (`art/reference/`, `SOURCES.md`) and its `.blend` in `art/`.
10. **Parts are data, code is behaviour; part XML is the line between them.** Code brings a capability once (a wheel that
    rolls, a motor that drives). Every part that has it, ours included, is XML, meshes and textures, loaded the way the
    game loads any asset mod. Someone else's asset-only mod with a new part must work with no change here: no part ids in
    code, no list to join, no file of ours to edit, nothing our own parts can do that theirs cannot. A number that makes
    one part differ from another belongs in that part's XML. The rules and the proof are in
    [docs/contracts.md](docs/contracts.md), "The part data line".

## Working here

- What a system must do is its feature set page ([rovers](docs/features/rovers.md), [launch complex](docs/features/launch-complex.md)).
  Every wish of the owner, also one made in passing, gets its row there; no change may quietly drop one.
- What you leave open goes into the system's known issues ([rovers](docs/rovers/known-issues.md), [launch complex](docs/complex/known-issues.md))
  in the same commit, with enough for the next agent to start at once; what you fix is deleted there.
- A red check stays red until it is fixed or the owner rules on it in writing. Never raise its limit to make it pass.
- Commit scope: `pre-game`.
- `rovers/physics/` and `complex/core/` are the game-free cores, `rovers/game/` and `complex/game/` the KSA adapters, `src/` the entry point.
- Code that runs inside the physics step (`rovers/game/Physics/`) runs on worker threads: never throw, block, allocate,
  log per step, or touch ImGui or the renderer. A throw there freezes every vehicle in the bubble.
- Part axes, pivots, names and numbers are a contract between the art, the XML and the physics:
  [docs/rovers/parts.md](docs/rovers/parts.md). Change it there first.
- The launch complex's models and textures are built by `art/complex/make.ps1`; edit the PNG masters in `art/textures`, never the shipped
  `.ktx2` files ([docs/complex/art.md](docs/complex/art.md)).
- Tune and debug headless first (`rovers-lab`, [docs/rovers/testing.md](docs/rovers/testing.md)); a game run is for what
  only the game can show. In the game, script whole scenarios and shot lists, never one command at a time.

## Which docs to update for which change

| Change | Update in the same commit |
|---|---|
| A feature, any wish of the owner about one, or one that starts or stops working | its row in the system's feature set, before or with the work; its scenario in `tests/game/scenarios/` and [docs/game-tests.md](docs/game-tests.md) |
| A fault found or fixed, work put off, something not proven | its entry in the system's known issues |
| A patch, typed game call, content id or lifecycle hook | its row in [docs/upgrade-ksa/mods/pre-game.md](../../docs/upgrade-ksa/mods/pre-game.md) |
| A contract | [docs/contracts.md](docs/contracts.md) and every system page that provides or uses it |
| Wheel, soil or solver behaviour | [docs/rovers/physics.md](docs/rovers/physics.md) and its tests |
| A part's size, mass, pivot or name | [docs/rovers/parts.md](docs/rovers/parts.md), the XML, then `tools/check-parts.py --write-json` |
| An element or attribute of the part XML, or a sub-part or connector key code looks for | [docs/contracts.md](docs/contracts.md) "The part data line", the guide for part makers, the sample part mod |
| The launch complex's site, buildings, platform, carts or editor | [docs/complex/design.md](docs/complex/design.md) (what and where), [docs/complex/integration.md](docs/complex/integration.md) (how), [docs/complex/art.md](docs/complex/art.md) (models and textures) |
| A new system | `docs/systems/<id>.md`, its feature set and known issues, [docs/overview.md](docs/overview.md), this file if the rules change |

Every structural docs change gets a line in [docs/log.md](docs/log.md).
