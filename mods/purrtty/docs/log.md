# purrTTY bundle log

## 2026-12-06

* [Build and test](build-and-test.md): the natives now come from the repository's `libghostty-vt` release, downloaded
  by the build (`natives/libghostty-vt/`), instead of a script and a CI native job.
* Added [Testing purrTTY in the game](game-tests.md): purrTTY's harness bridge commands and its first scenario.
* libghostty-vt 1.0.2 (GA): [Build and test](build-and-test.md) now documents building the natives from
  the official release with `vendor/Ghostty.Vt/build-native.sh` (no checked-in binaries, no patches).
  Gotchas 34 and 36 record the pre-GA fixes as upstream and the new kitty re-transmit rule. Removed the
  empty `plans/GHOSTTY_TODOs.md`.
* Bundle created during the move into many-mods: the former `docs/` and `plans/` became concepts with
  frontmatter (`plans/` now under `docs/plans/`). Added [purrTTY overview](overview.md); the architecture section of the mod's `AGENTS.md` moved into
  [purrTTY architecture](architecture.md). The repository-wide
  build and release material in [Build and test](build-and-test.md) was replaced by links to the root bundle.
  Done, retired and superseded plans are marked `status: deprecated`.
