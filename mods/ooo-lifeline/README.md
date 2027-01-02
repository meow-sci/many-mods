# Out of Lifeline

Fit a rail before a spacewalk. Clip a kitten to a vessel, catch a loose truss or link two independent craft.

![Four Tether Anchor sizes and the Tether Spool](docs/media/anchors.png)

## First flight

Install the `ooo-lifeline` folder in Mods, enable it in StarMap and restart KSA. This build targets KSA 2026.12.16.6121 and StarMap 0.5.4.

1. In **Tethers**, mount a **Tether Anchor** on the outside of the craft. Choose 0.25, 0.5, 1 or 2 m. Keep the bar clear of the hull.
2. Right-click an EVA within reach of a rail (25 m by default) and press **Tether HUD**, or use the white icons near the upper right. The folded map opens the diagram. The pointer opens **Quick Connect**. Click the same icon again to close it.
3. Choose **From**. With a kitten selected, click a lime tag on the vessel to attach. Quick Connect checks line of sight from the kitten. Hover to see the vessel, number and rail size. For two craft, pick a starting rail first.
4. Hold and drag right for up to 5 m of extra slack. Right-click to cancel the drag. The second click sound marks the catch.
5. Click another rail to add another line. Each kitten has **four clips**. Each line has its own **Unclip** button and length slider. Adjust the target between **0.5 and 50 m**. Watch the current path distance and paid length as the reel moves. Amber indicates tension.

## Rescue from a vessel

Mount a **Tether Spool** with its drum facing open space. Select the vessel and its spool under **From**. Choose an EVA or a rail on another vessel in either view. Both views check the sightline from the spool and use the same initial reach. A spool can launch one line at a time. Pick a different target to retract the old line and fire again. If the new target drifts out of reach during retraction, the spool pays out enough cable to reach it, even beyond 50 m.

Incoming spool lines share the kitten’s four clips. The carabiner attaches to a steel ring on the EVA pack. KSA game saves remember the endpoints, sliding positions and reel settings. Loading recreates the cable between the saved endpoints. Standalone vehicle designs carry the hardware only.

![EVA backpack fitting in flight](docs/media/fitting.png)

[Spool in orbit](docs/media/spool.png) · [Quick Connect](docs/media/quick.png) · [Tether map](docs/media/hud.png) · [Free-floating truss](docs/media/truss.png)

The map shows the vessel from above or from the side. The gold cat shows the selected kitten relative to the vessel. A small arrow indicates a position beyond the map edge. Page through groups of six rails and use the size labels to select overlapping pins. **Mini** keeps the line controls available outside pickup range.

Drag the six dots to move the HUD. Drag the lower right grip to resize, or right-click it to reset scale. Drag either white icon to move the pair. **Mods → Out of Lifeline → Quick Connect HUD Toggle Button** hides or shows both. Layout and shortcut visibility are saved locally.

## Tuning

**Mods → Out of Lifeline → Tuning → Initial reach** sets the maximum distance for new clips in whole metres from 1 to 50. The default is **25 m**. The same limit applies to EVA and vessel connections on the map and in Quick Connect. Changes are saved locally and leave attached lines alone. **Reset tuning** restores 25 m.

**Rigidity** resists folds in loose cable. **Stiffness** sets the spring response. Less **Damping** gives a stronger bounce. A loaded carabiner slides along the bar until the pull balances or it reaches the end fitting. The line can bend around colliders and pull from the last hull contact.

## Limits

Stock collision and damage rules apply. Abrupt acceleration can kill a tethered kitten. Cable contacts are bounded approximations. Very fast motion, embedded anchors and heavily obstructed paths can still clip. Docking or rebuilding a connected part can require reattachment. Rigidity, stiffness and damping last for the session. See the [engineering notes](docs/index.md).
