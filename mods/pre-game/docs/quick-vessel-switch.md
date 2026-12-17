---
type: Feature Set
title: Quick Vessel Switch
description: How to build a shortlist of vessels for the game's bracket shortcuts and how it integrates with KSA.
tags: [pre-game, vessels, input]
status: maintained
---

# Quick Vessel Switch

Open **Mods > Quick Vessel Switch**. Use **Add vessel…** and type part of a rocket, rover, cart or EVA kitten's name.
Select a match to add it with its checkbox checked. The list scrolls inside the window. Uncheck vessels you want to skip.
Click a vessel's name to follow it immediately, even when its checkbox or the shortcut toggle is off.
Click **X** to the right of a checkbox to remove the vessel from the list. It becomes available in **Add vessel…** again.

Turn on the toggle to switch through the checked entries using KSA's **Next vessel** (`]`) and **Previous vessel** (`[`)
bindings. The keys wrap in the order vessels were added. From a vessel outside the list, Next starts at
the first checked entry and Previous starts at the last. With no checked entries the shortcuts stay on the current
vessel. Turn off the toggle to use KSA's normal vessel cycling. Closing the window keeps the list and toggle for the
current loaded system. A new system starts empty and disabled.

`src/QuickVesselSwitch.cs` replaces the two `Universe.SeekNextVehicle` calls in `Program.DispatchKeyEvent` with a
wrapper for those same actions. The wrapper delegates to stock when disabled and uses `Universe.FollowInHoveredViewport`
when enabled. The game continues to own key bindings, camera and control changes, hotkey capture and the fallback
when the controlled vehicle is destroyed. Entries refer to live vehicle objects. Before the list is drawn or used,
disposed or missing vessels are removed, and a new object with the same name needs to be added again.

The `quick-vessel-switch` scenario exercises the list using the window's real controls and sends brackets through
KSA's `Program.OnKey` entry point. All 149 steps passed, including clicking **X** and adding the same vessel back
through the picker with its checkbox checked.
