---
type: Design
title: "Settings windows"
description: "The console-style settings and kitten saber windows: sections, layout and spacing rules, what text they may carry, and their harness coverage."
tags: [ui, imgui, console-style, settings]
---

# Settings windows

Purr2D2 has two ImGui windows, both drawn in the game's own console style (`KSA.ConsoleStyle` and
`KSA.ConsoleWidgets`, the look of the game's Settings window and of the other meow sci mods' windows). The HUD panels
(saber controls, Furce controls, kitten list) are custom-drawn overlays and are not part of this.

## Settings window (Mods > purr2d2 > Settings)

`src/Runtime/SaberRuntime.Ui.cs`. Title strip `MSC-P2D PURR2D2`, a section rail on the left (the game's
`ConsoleWidgets.NavRail`, laid out as `GameSettings` does), the section's rows on the right in a scrolling body, and a
footer.

| Section | Contents |
| --- | --- |
| BLADE | default length, slice reach, the reach now and when lit, volume, more ground lights |
| FURCE | capture limit, aim tolerance, bubble dashes; maximum spread, groan and break distances, debris limit |
| KITTEN | grip offsets, blade direction, finger curl; combo window, Space somersaults; simulated capes |
| HUD | Arrange HUD, Reset HUD layout; the three panels' offsets, Reset offsets |
| SLICING | cut while moving, the contact methods and cut plane (`SaberRuntime.SliceMethodsUi.cs`); processing mode and queue sizes; clutter coverage; tree cut fire |
| MEMORY | graphics memory and fragment readouts, the resource limits, cleanup (`SaberRuntime.SliceResourceUi.cs`) |
| DEBUG | timing stats, copy report, reset counters, Slice Replay capture, the diagnostics report |

The footer shows the first problem there is (initialization fault, renderer, audio, saving preferences) as a warning,
and **RESET ALL** on the right, which asks **CONFIRM RESET** / **CANCEL** before it resets.

## Kitten saber window

`src/Runtime/SaberRuntime.SaberOverlay.cs` (`DrawKittenColorPicker`, `DrawKittenSaberBody`), opened by clicking a
kitten's swatch in the kitten list. Title strip `MSC-P2D <KITTEN>`. Saber (LIGHT/DARK, cape, length, Use default
length), Color (the hue wheel picker), then that type's shared effects and their reset. The footer shows the cape's
status. When the kitten list is detached it opens unpinned from the main viewport, beside the detached panel. It closes
whenever the game loses focus, as it always has.

## Layout rules

The building blocks are in `src/Runtime/SaberRuntime.ConsoleUi.cs`:

* `Section(title)`: two padding-high gap lines, the region header, one gap line. The first section of a body passes
  `first: true` and has no leading gap. This is the same spacing as Spacecat Spiff's window.
* Rows (`DragFloatRow`, `DragIntRow`, `CheckboxRow`, `Readout`, and `SliceMethod` for combos) are
  `ConsoleWidgets.BeginRow`/`EndRow` rows: label left, control or muted value right.
* Drags draw the console well themselves (`BeginWell`/`EndWell`) because `ConsoleWidgets.DragFloat` moves 1% of the
  range per pixel, far too coarse for a 0.25-50 m blade; each row passes its own speed and shows `value unit` right
  aligned. Ctrl+click types a value.
* Buttons are `ConsoleWidgets` buttons at full width (`ButtonColumn(1)`) or in equal columns, with a gap line above
  them when they follow rows.
* Tooltips show when the row is hovered (`RowTip`) and nothing is being dragged.

## Text

Labels are a few words. A tooltip or muted hint is one short sentence, and only where the behaviour is not obvious
from the label (what slice reach measures, when a limit applies, what the offsets are relative to). No paragraphs, no
restating the default, no "saves automatically" (everything does). Status lines read as values (`Readout`) rather than
sentences wherever they can.

## Host check and harness coverage

* `tests/resources/SliceResourceUiChecks.cs` compiles the MEMORY section against stand-ins for the row helpers
  (`tests/resources/SliceResourceUiHostStubs.cs`); a change to those helpers' signatures updates the stand-ins.
* The `windows` scenario ([game tests](game-tests.md)) opens every section and the kitten saber window through
  `purr2d2.window` and takes a picture of each.
