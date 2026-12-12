# Fixme-Mod-Name: the feature template

> Distribution: only the `unscience` mod is shipped. This project is retained as a development
> boundary; build artifacts stay in `bin/`. See [distribution](../README.md#distribution).

The starting point for a new unscience feature. `bun run mkmod.ts` copies it under a new name.

| File | What it is |
| --- | --- |
| `fixme-mod-name.lib/FixmeModNameSubmod.cs` | the feature: an `ISubmod` with its state, `Update` and page (`RenderContent`) |
| `Mod.cs` | development host: F11 toggles the feature's own window (`SubmodWindow.Render`) |
| `Patcher.cs` | the host's Harmony instance with `HotkeyGuard` (no game hotkeys while typing) |

## Make it a feature

1. Put logic and page into the `.lib`. `Name` is "Title - Topic" (the topic is optional) and `Tooltip` one short line;
   both are searched in the Toolbox.
2. Build the page from [`shared/ConsoleUi`](../../../shared/ConsoleUi/README.md) and `ksa-abstractions.lib/Ui`
   (vessel, part and colour pickers, preset dialogs). Long lists use `ConsoleFilterCombo`. Never open a window, set a
   window size or push a style in `RenderContent`: the Toolbox and the host draw the frame.
3. Windows and dialogs go into `RenderFloatingWindows()`, which runs outside the Toolbox window.
4. The controls are internal to `MeowSci.KsaAbstractions`: add the new library to the `InternalsVisibleTo` list in
   `ksa-abstractions.lib/ksa-abstractions.lib.csproj`.
5. Add the projects to `Unscience.csproj`, `Unscience.slnx` and `ManyMods.slnx`, register the submod in
   `unscience/Mod.cs` and its patches in `unscience/Patcher.cs`, and give it scene saves
   ([saves](../docs/scope/saves.md)).
6. Document it: this README, [REPOSITORY_INDEX](../docs/REPOSITORY_INDEX.md), its scope article, its touchpoints in
   `docs/upgrade-ksa/mods/unscience.md`, and its page in the `pages` scenario ([game tests](../docs/game-tests.md)).
