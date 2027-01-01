# Changelog

Stable releases of `stargato`, generated from Conventional Commits (see AGENTS.md).

## 1.8.0 (2027-01-01)

Changes since [`stargato-1.4.0`](https://github.com/meow-sci/many-mods/compare/stargato-1.4.0...stargato-1.8.0).

### Features

- add projector sounds and speed-sensitive portal whooshes (ba86eb5)

### Fixes

- smooth projector aim and limit wrist travel (1eb65db)

## 1.4.0 (2026-12-27)

First release of this mod from the many-mods repository.

### Breaking changes

- introduce Stargato with a fresh portal save format (0711b86)

### Features

- equip EVA kittens with a weathered raygun that lights up in the channel color (7b931a6)

### Performance

- skip offscreen portal views and optionally alternate updates at rest (c758419)
- skip unseen portal views and reduce allocations while aiming and editing (c64348d)
