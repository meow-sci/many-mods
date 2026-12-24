# Changelog

Stable releases of `purr2d2`, generated from Conventional Commits (see AGENTS.md).

## 2.54.0 (2026-12-24)

Changes since [`purr2d2-2.51.0`](https://github.com/meow-sci/many-mods/compare/purr2d2-2.51.0...purr2d2-2.54.0).

### Fixes

- support KSA 2026.12.16.6121 (a66d147)

## 2.51.0 (2026-12-21)

Changes since [`purr2d2-2.50.0`](https://github.com/meow-sci/many-mods/compare/purr2d2-2.50.0...purr2d2-2.51.0).

No user-facing changes; rebuilt from the current sources.

## 2.50.0 (2026-12-19)

Changes since [`purr2d2-2.47.0`](https://github.com/meow-sci/many-mods/compare/purr2d2-2.47.0...purr2d2-2.50.0).

No user-facing changes; rebuilt from the current sources.

## 2.47.0 (2026-12-18)

Changes since [`purr2d2-2.44.0`](https://github.com/meow-sci/many-mods/compare/purr2d2-2.44.0...purr2d2-2.47.0).

No user-facing changes; rebuilt from the current sources.

## 2.44.0 (2026-12-13)

Changes since [`purr2d2-2.43.0`](https://github.com/meow-sci/many-mods/compare/purr2d2-2.43.0...purr2d2-2.44.0).

No user-facing changes; rebuilt from the current sources.

## 2.43.0 (2026-12-13)

Changes since [`purr2d2-2.40.0`](https://github.com/meow-sci/many-mods/compare/purr2d2-2.40.0...purr2d2-2.43.0).

### Fixes

- cars and other parts whose mass changes during a cut can be sliced (62dda4f)

## 2.40.0 (2026-12-13)

Changes since [`purr2d2-2.37.0`](https://github.com/meow-sci/many-mods/compare/purr2d2-2.37.0...purr2d2-2.40.0).

### Features

- set how soon the blade may cut again, 100 ms unless you change it (f8fd0ba)

## 2.37.0 (2026-12-13)

Changes since [`purr2d2-2.34.0`](https://github.com/meow-sci/many-mods/compare/purr2d2-2.34.0...purr2d2-2.37.0).

### Features

- ignore save data of other mod versions (9e62f40)
- sliced pieces no longer pile up on disk; saving them is your choice (6c0c7f9)
- every swing cuts what the blade goes through, along the way it went (fefae57)
- slice parts with open parachutes and on vessels of any size or wiring (d724561)
- slice almost anything, many times faster, right where the blade goes through (37ea704)
- show lightsaber, slicing and Furce time in the game's Profiler (be99a3d)

### Fixes

- no more game crash with over 128 vehicles or pieces in one place (118e47c)
- dented parts keep their dents when they are sliced (ad424c5)

### Performance

- far less stutter after a cut, above all with many pieces (738955a)
- cuts and swings leave less garbage in memory (1ebfe76)
- find the part under the pointer at once, even next to very detailed models (6bd330b)
- cuts appear sooner after the blade lands, also the first one (16269ec)
- work out sliced meshes about ten times faster (f871d40)

## 2.34.0 (2026-12-12)

Changes since [`purr2d2-2.19.0`](https://github.com/meow-sci/many-mods/compare/purr2d2-2.19.0...purr2d2-2.34.0).

### Features

- give the settings and kitten saber windows the game's console style (e7a73a9)
- move the purr2d2 menu into StarMap's Mods menu (90a7585)

### Fixes

- keep the slice click ray with the kitten so part slices are no longer refused as terrain (67d8cb4)
- allow slice mesh growth on KSA 2026.12.7.6067 (1302362)
- upload sliced debris colliders so aero effects and mesh growth stay safe (27ea9cd)
- restore sliced ground-object colors and leaves under KSA's new deferred lighting (7549a40)
- keep sliced ground objects gone on KSA 2026.12.7.6067 (5834f9b)

## 2.19.0 (2026-12-08)

Changes since [`purr2d2-2.13.0`](https://github.com/meow-sci/many-mods/compare/purr2d2-2.13.0...purr2d2-2.19.0).

No user-facing changes; rebuilt from the current sources.

## 2.13.0 (2026-12-06)

Changes since [`purr2d2-2.10.0`](https://github.com/meow-sci/many-mods/compare/purr2d2-2.10.0...purr2d2-2.13.0).

No user-facing changes; rebuilt from the current sources.

## 2.10.0 (2026-12-06)

Changes since [`purr2d2-2.7.0`](https://github.com/meow-sci/many-mods/compare/purr2d2-2.7.0...purr2d2-2.10.0).

No user-facing changes; rebuilt from the current sources.

## 2.7.0 (2026-12-06)

Changes since [`purr2d2-2.5.0`](https://github.com/meow-sci/many-mods/compare/purr2d2-2.5.0...purr2d2-2.7.0).

No user-facing changes; rebuilt from the current sources.

## 2.5.0 (2026-12-06)

First release of this mod from the many-mods repository.

### Features

- move purr2d2 into mods/purr2d2 (7185a8e)

### Fixes

- make managed checks independent of host CPU count and thread timing (88c70fe)
