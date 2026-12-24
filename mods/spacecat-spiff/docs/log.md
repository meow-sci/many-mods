# Update log

## 2026-12-24
* **Create**: [KSA 2026.12.16.6121 notes](ksa-6121.md), with the fatal error on exit after Thug Life that `shared/ThugLife` no longer causes; [game tests](game-tests.md) status and [overview](overview.md) follow the renamed `GaugeCanvas.IsVisibleIn`.

## 2026-12-12
* **Update**: RATE / Hold now keeps the tilt: [why it flies stably](parts-and-tuning.md#why-it-flies-stably) and [measured numbers](parts-and-tuning.md#measured-in-game-ksa-6067-spiff-pod-at-the-launch-site) (air no longer turns an enabled kitten), [stability assist](design-ux.md#stability-assist), [patch groups](overview.md#patch-groups), [game tests](game-tests.md) (`rate-hold`, `spiff.flight-computer`, `spiff.mark-nose`). The README named the wrong default assist; it is Upright.

## 2026-12-11
* **Update**: [Parts](parts-and-tuning.md#parts-assetsspacecatspiffxml-editor-tag-spacecat-spiff): the foot rockets leave a kitten-sized SRB-style smoke trail (`SpacecatSpiffTrail`).
* **Update**: Thug Life toggle from `shared/ThugLife`: [design](design-ux.md#thug-life), [overview](overview.md) source map, [game tests](game-tests.md) (`spiff.thugLife`, `thug-life` scenario).
* **Update**: First in-game run on 6067 ([game tests](game-tests.md) status, [measured numbers](parts-and-tuning.md#measured-in-game-ksa-6067-spiff-pod-at-the-launch-site)); the stability assist is documented as Auto targets with Upright the default ([design](design-ux.md#stability-assist)); [saves](saves.md) describe the mod's own save identifiers (`spacecat-spiff.anchors`, `SpacecatSpiffAnchors`, `spacecat-spiff:v1:`) and node order Neck, Torso, LeftFoot, RightFoot; buttons renamed Transmogrify Now! and Transmogrify in Editor.
* **Create**: Bundle created with the Spacecat Spiff mod: [overview](overview.md), [window and player flow](design-ux.md), [parts, nodes and tuning](parts-and-tuning.md), [saves](saves.md), [game tests](game-tests.md) and [KSA 6067 notes](ksa-6067.md). Touchpoint map: [docs/upgrade-ksa/mods/spacecat-spiff.md](../../../docs/upgrade-ksa/mods/spacecat-spiff.md).
