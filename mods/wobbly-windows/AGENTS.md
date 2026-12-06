# Wobbly Windows: agent notes

Read the root [AGENTS.md](../../AGENTS.md) first. Mod knowledge: [docs/index.md](docs/index.md), starting with
[docs/overview.md](docs/overview.md).

- Commit scope: `wobbly-windows`.
- The mod rewrites live ImGui draw data every frame: keep the warm path allocation-free (a check enforces it)
  and keep restoration transactional so a failure never corrupts the game's draw lists.
- Each KSA upgrade gets a new compatibility review section in `docs/implementation-research.md` and an updated
  target in `docs/releases.md`.
