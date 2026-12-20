---
type: Feature Set
title: Quick Vessel Switch
description: How to build a shortlist of vessels for the game's bracket shortcuts and how it integrates with KSA.
tags: [ooo-launch-complex, vessels, input]
status: maintained
---

# Quick Vessel Switch

Expand the **Launch Complex** HUD to find Quick Vessel Switch in the right-hand column. Click the side-panel icon in the HUD's top-right corner to hide or restore the column while retaining the map's position, space permitting, and the sizes of the map and its action buttons. The icon has a filled right panel when the list is shown. Its visibility is remembered across game restarts. **Mods > Quick Vessel Switch** also opens the same list in a separate window.
Use **Add vessel…** and type part of a rocket, rover, cart or EVA kitten's name. Select a match to add it with its checkbox checked.
Use **Add current** to include the controlled vessel, or right-click a marker on the complex map and choose **Add to Quick Switch**.
A seated kitten's marker adds its live host vessel. A vessel already in the list keeps its place and checkbox state.

The list scrolls within either surface. The controlled vessel is highlighted in gold. Uncheck vessels you want to skip.
Click a vessel's name to follow it immediately, even when its checkbox or the shortcut toggle is off.
Click **X** to the right of a checkbox to remove the vessel. It becomes available in **Add vessel…** again.

Turn on the toggle to switch through the checked entries using KSA's **Next vessel** (`]`) and **Previous vessel** (`[`)
bindings. Both surfaces display the current bindings and the number of checked entries. The keys wrap in the order vessels were added.
From a vessel outside the list, Next starts at the first checked entry and Previous starts at the last. When enabled with zero checked entries,
the panel reports **Cycling paused** and the shortcuts stay on the current vessel. Turn off the toggle to use KSA's normal vessel cycling.
Closing either surface keeps the same list and toggle for the current loaded system. The map context menu and bracket shortcuts continue to work while the HUD column is hidden. A new system starts empty and disabled.

`src/QuickVesselSwitch.cs` replaces the two `Universe.SeekNextVehicle` calls in `Program.DispatchKeyEvent` with a
wrapper for those same actions. The wrapper delegates to stock when disabled and uses `Universe.FollowInHoveredViewport`
when enabled. The game continues to own key bindings, camera and control changes, hotkey capture and the fallback
when the controlled vehicle is destroyed. Entries refer to live vehicle objects. Before the list is drawn or used,
disposed or missing vessels are removed, and a new object with the same name needs to be added again. Every addition passes through
the same live membership check. The entry point supplies drawing and addition callbacks to the launch-complex system, while each surface has its own
filter and control identifiers. Picker candidates refresh only when the popup is open.

The `quick-vessel-switch` scenario exercises both surfaces using their real controls and sends brackets through
KSA's `Program.OnKey` entry point. It covers shared state, adding the current vessel, active highlighting, zero checked entries, and clicking **X**
and adding the same vessel back through the picker with its checkbox checked. `complex-hud-quick-switch` covers adding EVA and seated kittens,
carts, rovers and spacecraft from map marker context menus while the column is hidden, preventing duplicate pins, removing destroyed vessels, and toggling the column at standard and enlarged map sizes. The standalone-window scenario also exercises hiding the column while its filter is open and cycling while hidden. On KSA build 2026.12.7.6067, both scenarios passed all 275 and 173 steps respectively. The 110-step placement and 60-step restart checks verified the saved column visibility and layout reset. The final 367-step complex HUD regression verified that the panel stays anchored while restoring the column, and that the launcher remains accessible.
