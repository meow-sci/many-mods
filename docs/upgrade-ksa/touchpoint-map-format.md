---
type: Specification
title: Touchpoint map format
description: The required shape of every per-mod and per-shared-module touchpoint map in this corpus, so an upgrade can scan any of them the same way.
tags: [ksa, upgrade, docs, format]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T13:30:00Z }
status: stable
---

# Purpose

A touchpoint map lists every place one mod (or one `shared/` module) depends on the game, the loader or
game content, and says where in the game's sources to look when that dependency could have changed. It
is written for the next upgrade, not as a design document: short rows, exact names, real paths.

One file per top-level mod, `mods/<mod-id>.md`, and one for all of `shared/`, `mods/shared.md`.

# Frontmatter

```yaml
---
type: Touchpoint Map
title: <mod-id> game touchpoints
description: <one sentence: what the mod couples to and its riskiest surface>
tags: [ksa, upgrade, <mod-id>, ...subsystem tags from game-subsystems.md]
resource: ../../../mods/<mod-id>/
verified_build: 2026.12.7.6067        # last KSA build this map was checked against
verified_how: [compile, host-checks, in-game]   # which of these actually ran for verified_build
generated: { by: <agent/model>, at: <ISO-8601> }
status: stable
---
```

# Sections, in this order

1. **Summary** - two or three sentences: what the mod does to the game, how it fails when the game moves
   (fails closed with a log line, goes inert silently, crashes, draws wrong) and its single riskiest seam.
2. **Fast path** - the commands that tell you most in the least time on a new build: the mod's build,
   its host-contract or upgrade checks, and the harness scenarios that exercise it in game.
3. **Touchpoints** - one table per subsystem (use the subsystem names in
   [game subsystems](game-subsystems.md)), columns:

   | Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
   |---|---|---|---|---|---|

   * *Mod code*: `path/File.cs` relative to the mod folder (add `:Symbol`, not line numbers, which rot).
   * *Game target*: the exact type and member, shader file or content id.
   * *Kind*: `harmony-prefix`, `harmony-postfix`, `transpiler`, `reflection-string`, `field-injector`,
     `typed-call`, `subclass`, `struct-layout`, `shader-include`, `shader-anchor`, `pipeline-format`,
     `descriptor-layout`, `content-id`, `xml-schema`, `lifecycle`, `imgui`, `native`.
   * *Look in*: path under `ksa-game-assemblies/current/decomp/` or `current/Content/`.
   * *Breaks how*: `compile`, `patch-install`, `silent-inert`, `wrong-draw`, `crash`, `validation-error`,
     `save-format`.
   * *Risk*: `high` for anything the compiler cannot see (strings, shaders, formats, offsets, transpilers),
     `medium` for semantic coupling to a typed member, `low` for stable public API.
4. **Watch signals** - which game changelog keywords and which decomp folders or shader files should make
   you open this map on a new build (this is what [game subsystems](game-subsystems.md) aggregates).
5. **In-game acceptance** - the short list of things a person or the harness must see working, with the
   scenario name when one exists.
6. **Upgrade history** - newest first, one bullet per KSA build: what broke, what was changed, what was
   verified and how. Link to the build record in `../builds/`. Keep only the last six builds here;
   older lines move into the mod's own bundle.

# Rules

* Name things exactly as the game does, so a `rg` of the new decomp finds them.
* Every Harmony patch, reflection lookup, shader include or anchor, pipeline or render-target format,
  struct layout, content id and lifecycle hook the mod uses has a row. A missing row is a bug in the map.
* When code changes a touchpoint, the same commit changes its row (see [maintenance](maintenance.md)).
