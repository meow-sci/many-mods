# purr2d2

Mod-specific rules. Repository-wide rules are in the root [AGENTS.md](../../AGENTS.md); this mod's knowledge
bundle starts at [docs/index.md](docs/index.md) (read [docs/overview.md](docs/overview.md) first).

- Do not update README.md during feature or bugfix work; it is user-facing and maintained manually.
- The payload is declared only by `ModContent` in `Purr2D2.csproj`; keep `mod.toml` `assets` and
  `tools/validate.py` (stage allowlist, required manifests) in step with it.
- A new check goes into `tools/` or `tests/` and into the `checks:` block of `.github/workflows/purr2d2.yml`;
  a new input outside `mods/purr2d2/` or `shared/RuntimeBootstrap/` goes into that workflow's `paths`.
  Document it in [docs/releases.md](docs/releases.md).
- Run checks from the repository root after a Release build of `mods/purr2d2/Purr2D2.slnx`; the entry point
  is `python3 mods/purr2d2/tools/validate.py --run-tests --stage artifacts/stage/purr2d2`.
- In-game behaviour has scripted harness scenarios in `tests/game/scenarios/` driven by the `purr2d2.*` bridge
  commands (`src/Runtime/AgentCommands.cs`, `SaberRuntime.Agent.cs`); see [docs/game-tests.md](docs/game-tests.md).
  A change to slicing, fragments, growth, clutter rendering or saves updates and reruns them (RT off and
  `--profile purr2d2-rt`).
- A cut is never refused because of the part's mesh or mass; take a value that is close enough. Other mods change vessels
  between frames: test a cut of their parts with their code running, not only their models.
- Never support save data of earlier mod versions. Raise `SaveData.Version` with every breaking change to what the mod keeps
  with a save; other versions are ignored and an older save's piece files deleted
  ([docs/saved-pieces.md](docs/saved-pieces.md#one-version-for-everything-in-a-save)).
- Managed checks are not in-game acceptance: record native acceptance evidence in
  [docs/ACCEPTANCE.md](docs/ACCEPTANCE.md) and KSA seam changes in [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md).
