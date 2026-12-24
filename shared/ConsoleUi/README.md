# ConsoleUi (shared source)

Every meow sci mod window is drawn in the game's **console style**: the public `KSA.ConsoleStyle` shell
(`BeginWindow(id, "TITLE", "MSC-XXX", ref open, size, NoScrollbar | NoScrollWithMouse)`, `BeginBody`,
`PushWidgetStyle`, `BeginFooter`/`FooterStatus`/`FooterWarning`, `EndWindow`) with `KSA.ConsoleWidgets` inside, the
look of the game's own Settings window. This module holds the small helpers those windows kept copying:

* **Spacing**: `Gap()` (one padding line), `Section(title, first)` (two gaps, region header, one gap: the generous
  vertical rhythm every window uses), `Hint`/`Warning`/`Error`/`Success` (muted, amber, red, green wrapped text).
* **Rows** (label a third of the width, control on the right): `CheckboxRow` (ON/OFF), `Readout` (a long value takes
  the wide column, then an ellipsis and a tooltip), `PercentRow`
  (console slider over 0-100%), `DragFloatRow`/`DragIntRow` (a console well round a native drag with an explicit
  speed: `ConsoleWidgets.DragFloat` moves 1% of the range per pixel, too coarse for long ranges), `ComboRow`,
  `ColorRow`. `RowTip` shows a row's tooltip.
* **More rows** (`ConsoleUi.Rows.cs`): `DragRow` (decimals and a unit instead of formats; `float` and `double`),
  `SliderRow`, `Drag3Row`/`DragCell` (named wells side by side: X Y Z, pitch yaw roll), `ChoiceRow`/`Tabs` (a segmented
  control), `Color4Row`/`ColorCell` (swatch with alpha), `ActionRow` (a list entry: name, muted note, buttons at the
  right end). A drag with `min` below `max` clamps typed values too; pass `clamp: false` where a value beyond the drag
  range is allowed, and equal limits for none.
* **Fold** (`Fold(title, id, defaultOpen, note)`): a region header that folds its section, open state kept for the
  session. `Message(text, isError)` shows the outcome of the last action, `Progress(fraction, text)` a bar.
* **Filterable dropdown** (`ConsoleFilterCombo`, one per picker, kept by the panel): `Row(label, items, text, current,
  out picked)` with an optional "none" entry, preview and colour swatches. Opening puts the keyboard in the filter and
  shows the current item; typing narrows by words in any order, arrows and Page Up/Down move, Enter takes the
  highlighted row, Escape or a click outside keeps the choice. The list is clipped, so thousands of entries are fine.
  It is at least as wide as its box, and shorter low in the game window so that it ends inside it: the game has ImGui
  viewports on, and a popup past the edge would become an OS window of its own. For an unselected `Draw` picker,
  `refreshItems` can populate a reusable list only while the popup is open.
* **Dialogs** (`ConsoleModal`): a modal with a body, Cancel and one action; `NameField` takes the keyboard and Enter
  confirms. Call `Render()` after the mod's own `EndWindow`: a console modal cannot start inside a console window.
* **Wide rows** for text and long pickers: `BeginWideRow(label)` ... `EndWideRow()`; inside, `TextField`
  (`ImInputString` in a console well), `BeginCombo`/`EndCombo`, or any `ConsoleWidgets` control (with no
  ConsoleWidgets row open they fill the remaining width). `TextRow` is the one-liner.
* **Buttons**: `Button(label, width, kind, id)` with `ButtonColumn(n)` (n equal buttons on a line, joined with
  `SameLine()`) or `FullWidth`.
* `ConsoleTrace`: off by default; a harness command turns it on to get every control's rectangle by id and every
  dropdown's state (`unscience.ui` does, for `ui.pointer` and `ui.keys`). Ids go through a 128-character buffer in
  `ConsoleWidgets`: keep them short.
* `LastReleased` (the row's control was let go this frame: persist on it) and `LastControl` (its screen rectangle,
  for a harness's click points); `InitialSize(wEm, hEm)`, `PlaceFirstUse(fx, fy, pivot)` and `CloseButton()` (the
  shell's X) for the window itself.

```xml
<Import Project="$(RepoRoot)shared/ConsoleUi/ConsoleUi.props" />
```

```csharp
using MeowSci.Ui;

bool open = visible;
if (ConsoleStyle.BeginWindow("my-mod", "MY MOD", "MSC-XYZ", ref open, ConsoleUi.InitialSize(26, 24),
        ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
{
    try
    {
        ConsoleStyle.BeginBody("my-mod-body");
        ConsoleStyle.PushWidgetStyle();
        try
        {
            ConsoleUi.Section("Effect", first: true);
            ConsoleUi.CheckboxRow("Enabled", "my-mod-enabled", ref settings.Enabled);
            ConsoleUi.DragFloatRow("Intensity", "my-mod-intensity", ref settings.Intensity, 0, 10, 0.01f,
                "%.2f", settings.Intensity.ToString("F2"));
        }
        finally { ConsoleStyle.PopWidgetStyle(); ConsoleStyle.EndBody(); }
        ConsoleStyle.BeginFooter();
        ConsoleStyle.EndFooter();
    }
    finally { ConsoleStyle.EndWindow(); }
}
visible = open;
```

Conventions: titles in capitals, a signature `MSC-<three letters>` per window, sentence-case region headers (the
game upper-cases them), short hints only where something is not obvious, messages in the footer, modals only after
`EndWindow`. Pitfalls: the ImGui window name becomes `##<id>`; `BeginWindow` forces `NoSavedSettings` and clamps to
the screen; `ConsoleStyle.PushDisabled` only dims, use `ImGui.BeginDisabled`. `ConsoleWidgets.Segmented` and the
console sliders leave the cursor at their lower edge without item spacing: the rows here add it, so use `ChoiceRow`,
`SliderRow` and `PercentRow` rather than the bare widgets, and a `Gap()` after `Tabs`. The console fonts draw `°` but not
`…`, `—`, `→` or `·`.

A window with tabs of different lengths keeps a `ConsoleWindowFit`: `Next(initial)` gives `BeginWindow` its size
and condition, `MeasureWindow()` goes right after `BeginWindow`, `MeasureBody()` after the body's last control, and
`Request()` when the window opens or the tab changes. The window then takes the open tab's height on the next frame
(capped to the screen) and the player's own resize stands until the next request.

Spacecat Spiff, Influenced, Floaty McFloatface, Wing Walker, Wobbly Windows and purr2d2 draw the same look with
local copies of these helpers (written before the module); new and converted windows import the module
(blasto, home2, sky-fawkes, purrtty, the-dish, unscience).
