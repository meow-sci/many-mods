# Influenced: agent notes

Read the root [AGENTS.md](../../AGENTS.md) first. Mod knowledge: [docs/index.md](docs/index.md), starting with
[docs/overview.md](docs/overview.md).

- Commit scope: `influenced`.
- `src/Core/` is game-free (no KSA, StarMap or Harmony types): the planner, pose, settings and brand store live
  there so `tests/Influenced.Tests` can link them. Keep it that way; game code goes in `src/Game/` or `src/Ui/`.
- The decal pass, PNG cache, part raycasts and decal framing come from `shared/ProjectedDecals/` (also used by
  unscience's graffiti); the brand folders' file catalog and browser from `shared/MediaLibrary/`; `HotkeyGuard` and
  `SubmodUI` from `shared/KsaAbstractions/`. Fix them there, never in a copy.
- Per-frame work runs from `FrameHook` (a postfix on `Program.OnFrameViewports`), not StarMap's `BeforeGui`:
  the GUI hooks stop while the interface is hidden. Only the window is drawn in `AfterGui`.
- `placed-logos.json` and `settings.json` are player data: keep their fields backward compatible (new fields with
  defaults; never rename). Part addresses are `TreeChildren` then `SubParts` indices from the root.
- In-game checks: `ksa-agent --mod influenced launch --build`, then `run branding` (docs/game-tests.md). Game-free
  checks: `dotnet run -c Release --project mods/influenced/tests/Influenced.Tests`.
