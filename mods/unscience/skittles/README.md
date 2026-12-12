# Skittles — Global ImGui Theme Manager

> Distribution: only the `unscience` mod is shipped. This project is retained as a development
> boundary; build artifacts stay in `bin/`. See [distribution](../README.md#distribution).

Global theming for the entire KSA game UI. Skittles modifies the shared `ImGuiStyle` via `ImGui.GetStyle()`, which updates every plain ImGui window in real time. Windows in KSA's console style (most of the game's own, and every meow sci mod including the Unscience Toolbox) push their own colours and are not themed.

## Features

- **Theme dropdown**: all built-in and saved themes, with a filter; picking one applies it
- **Theme editor** (EDIT...): all 60 colours (COLOURS) and every size and alignment (SIZES), with a filter and a sample
  window to see the theme on; edits apply at once
- **SAVE AS...** stores the current style as a `.toml` theme, **SAVE** updates your own theme, **DELETE...** removes it
- **Built-in Themes**: Game Default, Dark, Light, Classic, and the "Inanimate Carbon Rod" radioactive-green terminal aesthetic
- **Persistence**: Last-selected theme is saved and restored automatically on game start
- **Clean Restore**: When the mod is unloaded, the original game style is restored

## Usage

1. Open **Skittles** in the Unscience Toolbox (F11), or press F11 with the development host
2. Pick a theme in the dropdown
3. **EDIT...** opens the editor; **SAVE AS...** keeps the result under a name

## Custom Theme Files

Custom themes are saved as `.toml` files in:
```
%USERPROFILE%\Documents\My Games\Kitten Space Agency\skittles\themes\
```

The mod config (last active theme) is:
```
%USERPROFILE%\Documents\My Games\Kitten Space Agency\skittles\config.toml
```

## Built-in Themes

| Theme | Description |
|-------|-------------|
| Game Default | The original game style, captured at startup |
| Dark | ImGui's built-in dark theme |
| Light | ImGui's built-in light theme |
| Classic | ImGui's built-in classic theme |
| Inanimate Carbon Rod | Radioactive terminal — near-black backgrounds with #2CFA1F green accents |

## Technical Details

- Uses `ImGui.GetStyle()` to read/write the global `ImGuiStyle` struct — no Harmony patching required for theming
- All 60 `ImGuiCol` color values and all style variables (floats, float2s, bools) are captured and restored
- Theme files use [Tomlyn](https://github.com/xoofx/Tomlyn) for TOML serialization
- Core logic lives in `skittles.lib` so other mods can reuse `ThemeManager` directly

- `ThemeEditor` and the style reads and writes run in `RenderFloatingWindows()`, outside any console window, where
  `ImGui.GetStyle()` holds the bare theme

## Scene saves

Captures the full applied ImGui style, including edits not yet stored as a named theme. Save load validates the detached style and reapplies it; a native save without state restores the user's configured startup theme. Named themes and theme preference files remain global.

Scene persistence is registered by the Unscience host through `ISaveParticipantSource`; standalone development hosts retain their existing lifecycle. Use ordinary KSA Save/Load. See [save behavior](../unscience/README.md#scene-saves) and the [design plan](../docs/plans/SAVES.md).
