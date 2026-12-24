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
- Placed logos live in each game save (`influenced.json` in the save folder, `SaveHooks`) and a design's beside it,
  never in a mod-wide file. Influenced has no released players yet (Alex, 2026-12-09): change file layouts and
  settings to the end state wanted, with no shims for older data. Part addresses are `TreeChildren` then
  `SubParts` indices from the root.
- Game touchpoints (Harmony targets, reflection, the decal pass) are mapped in
  [docs/upgrade-ksa/mods/influenced.md](../../docs/upgrade-ksa/mods/influenced.md); keep its rows current with
  every change (root article 10). A KSA upgrade starts there; its upgrade history holds
  the reviews from KSA 6121 on (the one before: [docs/ksa-6067-compatibility.md](docs/ksa-6067-compatibility.md)).
- In-game checks: `ksa-agent --mod influenced launch --build`, then `run branding` (docs/game-tests.md). Game-free
  checks: `dotnet run -c Release --project mods/influenced/tests/Influenced.Tests`.
