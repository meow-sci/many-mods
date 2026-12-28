# Conductor

Read the repository AGENTS.md and [bundle](docs/index.md). Keep the command change in the library, the ImGui interactions in src and both edit paths behind the same stage and authority checks. Verify the [game scenarios](docs/game-tests.md) and update the [upgrade map](../../docs/upgrade-ksa/mods/conductor.md) when hooks change.

Keep the closed UI idle. Return before reading any game state, polling input, running timers, allocating or drawing when the wheel and all panels are closed. Keep hotkeys event-driven. Skip solver iteration unless KSA issued a firing command and the player has applied a limit. Keep steady-state draw paths allocation-free and run the layout scenario after UI changes.
