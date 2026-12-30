# Changelog

Stable releases of `influenced`, generated from Conventional Commits (see AGENTS.md).

## 1.53.0 (2026-12-30)

Changes since [`influenced-1.49.0`](https://github.com/meow-sci/many-mods/compare/influenced-1.49.0...influenced-1.53.0).

No user-facing changes; rebuilt from the current sources.

## 1.49.0 (2026-12-27)

Changes since [`influenced-1.46.0`](https://github.com/meow-sci/many-mods/compare/influenced-1.46.0...influenced-1.49.0).

No user-facing changes; rebuilt from the current sources.

## 1.46.0 (2026-12-24)

Changes since [`influenced-1.43.0`](https://github.com/meow-sci/many-mods/compare/influenced-1.43.0...influenced-1.46.0).

### Fixes

- the game no longer ends with a fatal error after logos were drawn (1b7992b)
- **influenced,unscience:** logos and graffiti take KSA 2026.12.16.6121's screen space shadows like the hull under them (3677136)

## 1.43.0 (2026-12-21)

Changes since [`influenced-1.42.0`](https://github.com/meow-sci/many-mods/compare/influenced-1.42.0...influenced-1.43.0).

No user-facing changes; rebuilt from the current sources.

## 1.42.0 (2026-12-20)

Changes since [`influenced-1.41.0`](https://github.com/meow-sci/many-mods/compare/influenced-1.41.0...influenced-1.42.0).

No user-facing changes; rebuilt from the current sources.

## 1.41.0 (2026-12-19)

Changes since [`influenced-1.38.0`](https://github.com/meow-sci/many-mods/compare/influenced-1.38.0...influenced-1.41.0).

No user-facing changes; rebuilt from the current sources.

## 1.38.0 (2026-12-18)

Changes since [`influenced-1.35.0`](https://github.com/meow-sci/many-mods/compare/influenced-1.35.0...influenced-1.38.0).

No user-facing changes; rebuilt from the current sources.

## 1.35.0 (2026-12-13)

Changes since [`influenced-1.34.0`](https://github.com/meow-sci/many-mods/compare/influenced-1.34.0...influenced-1.35.0).

No user-facing changes; rebuilt from the current sources.

## 1.34.0 (2026-12-13)

Changes since [`influenced-1.31.0`](https://github.com/meow-sci/many-mods/compare/influenced-1.31.0...influenced-1.34.0).

No user-facing changes; rebuilt from the current sources.

## 1.31.0 (2026-12-12)

Changes since [`influenced-1.14.0`](https://github.com/meow-sci/many-mods/compare/influenced-1.14.0...influenced-1.31.0).

### Fixes

- **influenced,unscience:** show logos and graffiti again on KSA 2026.12.7.6067 (f4d7bf8)

## 1.14.0 (2026-12-11)

Changes since [`influenced-1.11.0`](https://github.com/meow-sci/many-mods/compare/influenced-1.11.0...influenced-1.14.0).

No user-facing changes; rebuilt from the current sources.

## 1.11.0 (2026-12-11)

Changes since [`influenced-1.7.0`](https://github.com/meow-sci/many-mods/compare/influenced-1.7.0...influenced-1.11.0).

### Features

- logos placed by hand wrap round curved hulls, so a big one reaches round the sides; R switches to flat (f198011)
- drag logos up and down the Vessel tab's numbered list to choose which draws on top (57c498f)

### Fixes

- placing a logo in the vehicle editor no longer picks up the part under it and loses the logo (e31bc28)

## 1.7.0 (2026-12-09)

First release of this mod from the many-mods repository.

### Breaking changes

- logos are saved with each game save (d13781d)

### Features

- placing a new image shows Loading. . . until it is ready (8943e1a)
- GIF logos, animated on the hull, with per-logo play and speed (817aa2e)
- **shared:** decal images can build to BC7 in the background, animated GIFs included (fca9fad)
- Influencer covers the whole craft, side boosters included (dad94da)
- place logos by hand in the vehicle editor (8247b77)
- Vessel tab rows highlight their logo and place it again on a click (0fb2b59)
- logos load at the size you made them (81ba8db)
- Brands tab says a click on a logo places it (87a374b)
- ship a built-in RocketWerkz brand (ab48c5c)
- brand craft in the vehicle editor, and saved designs keep their logos (21bb5e5)
- the middle branding amount is now called Tacky (4da16aa)
- the Influenced window matches the game's own windows (14fdfe8)
- see what branding costs in the game's profiler (627c3ce)
- a hint that right-clicking a logo opens its options (d1f1698)
- a short, readable key panel while placing logos (c2107cd)
- a Thumb Size slider for the logo gallery (23f49e9)
- a reworked, tidier window (1f48b46)
- re-branding a vessel shuffles in different logos (d48a8e6)
- brand your vessels with your own logos (df1278e)

### Fixes

- a built-in brand is not installed beside your own brand of the same name in another case (e2c0381)
- the logo pane fits the window at any preview size (4aea610)
- **influenced,unscience:** logos and graffiti shade smoothly on curved parts (c8dfd1d)
- rescaling a part or moving its pieces in the editor removes its logos (b838dc0)
- deleting or pulling a part off a craft in the editor removes its logos (bd709f2)
- **influenced,unscience:** logos and graffiti take the scene's light and shadows (effa056)
- Confirm in the Create and Rename dialogs works with a mouse click (30ce3fd)
- keep logos true to size and square on scaled parts (d12b73f)

### Performance

- logo images use a quarter of the video memory (883f600)
- smaller built-in RocketWerkz logos (e9fa31b)
- branding and its window allocate nothing frame after frame (d6dea83)
