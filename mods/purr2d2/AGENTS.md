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
- Managed checks are not in-game acceptance: record native acceptance evidence in
  [docs/ACCEPTANCE.md](docs/ACCEPTANCE.md) and KSA seam changes in [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md).
