# Changelog

Stable releases of `zoomies`, generated from Conventional Commits (see AGENTS.md).

## 1.25.0 (2026-12-19)

Changes since [`zoomies-1.22.0`](https://github.com/meow-sci/many-mods/compare/zoomies-1.22.0...zoomies-1.25.0).

### Fixes

- refine rover picker and show tire track distance (fa030e4)

## 1.22.0 (2026-12-19)

Changes since [`zoomies-1.19.0`](https://github.com/meow-sci/many-mods/compare/zoomies-1.19.0...zoomies-1.22.0).

### Features

- improve standalone rover controls and editor workflow (52430d3)

## 1.19.0 (2026-12-19)

Changes since [`zoomies-1.16.0`](https://github.com/meow-sci/many-mods/compare/zoomies-1.16.0...zoomies-1.19.0).

### Fixes

- honor editor scaling of rover running gear (debcdcd)

## 1.16.0 (2026-12-19)

Changes since [`zoomies-1.13.0`](https://github.com/meow-sci/many-mods/compare/zoomies-1.13.0...zoomies-1.16.0).

### Features

- consolidate rover settings and ready-made designs (05e1c79)
- share cart running gear with standalone vehicles (0d1ec1a)

### Fixes

- support surface attachment on shared cart meshes (816658f)
- enable surface attachments on rover parts (42c76a3)

## 1.13.0 (2026-12-19)

Changes since [`zoomies-1.10.0`](https://github.com/meow-sci/many-mods/compare/zoomies-1.10.0...zoomies-1.13.0).

No user-facing changes; rebuilt from the current sources.

## 1.10.0 (2026-12-19)

Changes since [`zoomies-1.5.0`](https://github.com/meow-sci/many-mods/compare/zoomies-1.5.0...zoomies-1.10.0).

### Fixes

- **zoomies,pre-game:** namespace rover XML and asset identifiers under Zoomies (918b382)
- stabilize inconsistent and overloaded rover masses (bf9ffcf)
- reduce rover sliding in turns on Luna, Mars and Earth (787ec21)
- isolate free camera controls and layer editor arrow (4c3e4b1)

### Performance

- bound expensive rock contact reference searches (bf56c75)

## 1.5.0 (2026-12-18)

First release of this mod from the many-mods repository.

### Breaking changes

- **pre-game,zoomies,moar-lights:** split rover simulation and light parts into independent mods (4422c20)

### Features

- default tire marks to 2048 (b5a6bb6)
- persist compressed tire track histories (ca53014)
- render bounded instanced tire tracks (d18b444)
- refine aid panel and add J/L spin shortcuts (9d744cd)
- add interactive driver-aid indicators to the rover HUD (1e13b75)
- allow higher motor torque and RPM with rated defaults (ffb1187)

### Fixes

- stabilize overloaded rovers during long physics steps (94aef9d)
- preserve actual suspension spring adjustments across saves (4140445)
- keep telemetry help inside the game viewport (89b6254)
- explain both undo steps after replacing a design (fd335a7)
- correct motor UI text and clear stale editor status (aa52fcf)
- release tire track renderer before Vulkan shutdown (974a569)
- **packaging:** display Zoomies and Moar Lights with friendly names (aed05bc)
- stabilize low-gravity driving and survey stock terrain bodies (b63d720)
