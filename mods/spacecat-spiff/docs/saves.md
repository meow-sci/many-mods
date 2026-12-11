---
type: Design
title: Saves
description: What is saved where (anchor records, the mode attribute) and what happens without the mod.
tags: [saves, persistence, spacecat-spiff]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T17:00:00Z }
status: stable
---

# What is saved

Everything rides in KSA's own world and blueprint saves; Spacecat Spiff writes no file of its own.

* **Nodes**: one `SpiffAnchorModule.SaveData` record in the kitten root's `PartInstance.Components` (XML element
  `SpacecatSpiffAnchors`, module key `spacecat-spiff.anchors`), attribute `Payload` = `spacecat-spiff:v1:` +
  base64 JSON of every owned node (id, position, direction, radius) and the stock connector count. Restored in the
  private `Part` constructor before KSA rebuilds connections by index; the 5866 stale-connector pass keeps the
  owned index range (`SpiffStaleConnectorGuard`). Malformed, duplicate or unknown-version records fail that part
  closed instead of reconnecting parts to the wrong node.
* **Parts on the nodes**: ordinary KSA parts and connections; tank contents are KSA's.
* **Mode**: attribute `Mode` on the same record, JSON `SpiffModeRecord` (version 1, the
  EVA flight-computer settings and EVA control mode to restore on Back to EVA, and the Spacecat Spiff
  flight-computer settings at save time), written only for kittens in Spacecat Spiff mode
  (`SpiffModeStore.Capture`). A failure to build it never fails the save; the kitten then loads in EVA mode.
* On load the constructor postfix remembers the record per root part; each frame the controller finds the kitten
  owning that root, marks it configured and re-enters Spacecat Spiff mode with the **engines disarmed**. The EVA
  control part is not saved: after a load, Back to EVA uses the kitten's default control frame.
* Not saved: the stability assist choice, a pending action, the window.

# One format

There is one save format, Spacecat Spiff's own: the identifiers above are read and written plainly, with no
migration code and no fallbacks for other mods' data. Never rename them. Nodes are saved by index, so a later
version only ever appends to `SpiffLayout.Anchors`. A payload with another marker or version fails closed
(tests pin `spacecat-spiff:v2:` and garbage `v1` payloads).

# Without the mod

A save holding Spacecat Spiff nodes needs the mod to load them; without it KSA does not know the record, the
nodes are not restored, and connections to them are dropped as stale. Unloading the mod while the game runs
converts supported attachments to ordinary surface links first (`SpiffConnectorUnload`) and keeps passive hooks
when it cannot do so safely, so later saves stay valid; it cannot repair a file already saved with nodes.

# Tests

`tests/SpacecatSpiff.Tests`: node isolation and order, XML and native-serializer round-trips, the mode attribute
round-trip and the failing-capture guard, malformed records, clone and unload paths. `tests/game/scenarios/saves.json` checks a save/load in game.
