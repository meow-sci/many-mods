---
type: Procedure
description: Run the two-probe round trip and inspect KSA output.
---
# Native persistence check

Run from the repository root in a disposable harness instance. This creates or replaces SST-Design and SST-Flight there.

```sh
harness/ksa-agent --mod save-state-test run channels --check
harness/ksa-agent --mod save-state-test launch --build
harness/ksa-agent --mod save-state-test run channels
python mods/save-state-test/tests/check.py artifacts/stage/save-state-test .harness/instances/default
harness/ksa-agent --mod save-state-test restart
harness/ksa-agent --mod save-state-test call game.load name=SST-Flight
harness/ksa-agent --mod save-state-test call sst.state
harness/ksa-agent --mod save-state-test stop
```

The **channels** scenario places two probes from the catalogue and checks defaults, undo/redo, design reload, launch and full game reload. The Python check reads the staged asset and optionally both saved XML files. The restart verifies that the process has no memory of the original craft.

| Command | Purpose |
| --- | --- |
| `sst.state` | Read the active editor or controlled vehicle's channels in part order. |
| `sst.select channel=7 index=0` | Call the dropdown's edit method. Index defaults to 0. |
| `sst.open` | Show the first probe's editor details or request its flight popup. |

## Last run

Windows, KSA 2026.12.16.6121, StarMap 0.5.4. All 15 expectations passed. The pair started at 0 and 0. Undo restored 3 and 0, redo restored 3 and 9. The vehicle file and launch retained 3 and 9. Saving in flight at 7 and 0, changing to 2 and 8, and reloading returned 7 and 0. A separate restart also recovered 7 and 0. The game save directory held only meta.toml and universe.xml.

For visual acceptance open the dropdown in each menu and verify the range 0–9. Select a value and compare sst.state. The editor cannot use the game's screenshot command. Editor and flight choices were exercised during development. After moving the editor row to the end, the scenario was rerun and both flight placements were inspected. Editor placement at the bottom was checked in the call order only.
