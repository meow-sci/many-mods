# Magic Legs: agent notes

Read the root [AGENTS.md](../../AGENTS.md) first. Mod knowledge: [docs/index.md](docs/index.md), starting with
[docs/overview.md](docs/overview.md).

- Commit scope: `magic-legs`.
- Asset-only: no C#, no `[StarMap]` table, no DLL in the payload ([distribution contract](../../docs/distribution-contract.md#asset-only-mods)).
  `MagicLegs.csproj` only stages and zips. Keep it that way; a feature that needs code belongs in another mod.
- The whole mod is one attribute in `assets/MagicLegs.xml`. Patch only what changes: never `Replace` the part, so other
  mods and KSA updates to the leg keep working.
- The owner wants legs that still break on a bad landing. Do not raise `CrashTolerance` without new drop tests
  ([docs/tuning.md](docs/tuning.md)), and update the numbers in `README.md` and the scenarios with it.
- On a new KSA build follow [docs/upgrade-ksa/mods/magic-legs.md](../../docs/upgrade-ksa/mods/magic-legs.md). If the game gives
  the leg its own `CrashTolerance`, or models suspension, this mod may no longer be needed: ask the owner.
