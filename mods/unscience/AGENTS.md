# unscience: agent notes

Read the root [AGENTS.md](../../AGENTS.md) first. Mod knowledge: [docs/index.md](docs/index.md), starting with
[docs/overview.md](docs/overview.md); the full rules are in [docs/maintenance-rules.md](docs/maintenance-rules.md).

- Commit scope: `unscience` (a submod name may follow in the summary, e.g. `fix(unscience): doh ...`).
- Keep the submod structure: `<name>/` adapter (dev host, not shipped), `<name>.lib/` (shipped DLL, referenced by
  `Unscience.csproj`), `<name>.tests/` (game-free). New submods start from `fixme-mod-name` (`bun run mkmod.ts`) and
  must be added to `Unscience.csproj`, `Unscience.slnx` and `ManyMods.slnx`; register them in `unscience/Mod.cs` and
  their patches in `unscience/Patcher.cs`.
- Every feature's state must be accounted for in scene saves (`unscience.json` sidecar); keep save IDs/versions
  compatible. See `docs/scope/saves.md` and `docs/plans/saves-acceptance.md`.
- Any change to a game integration point updates the matching `docs/scope/` file in the same change.
- Every project folder keeps its `README.md`; keep `docs/REPOSITORY_INDEX.md` current.
- Every patcher applies `HotkeyGuard`; it lives in `shared/KsaAbstractions/` and is also compiled into Wing Walker,
  so changes there rebuild both mods.
- Payload changes must keep `tools/check-dist.py` passing; Wing Walker is a separate mod and must not come back here.
