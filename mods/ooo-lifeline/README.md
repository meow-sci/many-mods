# Out of Lifeline

Fit a rail before a spacewalk. Clip a kitten to a vessel, catch a loose truss or link two independent craft.

![Tether Anchor sizes](docs/media/anchors.png)

## First flight

Install the `ooo-lifeline` folder in Mods, enable it in StarMap and restart KSA. This build targets KSA 2026.12.16.6121 and StarMap 0.5.4.

1. In **Coupling**, mount a **Tether Anchor** on the outside of the craft. Choose 0.25, 0.5, 1 or 2 m. Keep the bar clear of the hull.
2. Right-click an EVA within reach of a rail (25 m by default) and press **Tether HUD**, or use the white icons near the upper right. The folded map opens the diagram. The pointer opens **Quick Connect**. Click the same icon again to close it.
3. Choose **From**. With a kitten selected, click a lime tag on the vessel to attach. Quick Connect checks line of sight from the kitten. Hover to see the vessel, number and rail size. For two craft, pick a starting rail first.
4. Hold and drag right for up to 5 m of extra slack. Right-click to cancel the drag. The second click sound marks the catch.
5. Click another rail to add another line. Each kitten has **four clips**. Each line has its own **Unclip** button and length slider. Adjust the target between **0.5 and 50 m**. Watch the current path distance and paid length as the reel moves. Amber indicates tension.

[Quick Connect](docs/media/quick.png) · [Tether map](docs/media/hud.png) · [Free-floating truss](docs/media/truss.png)

The map shows the vessel from above or from the side. The gold cat shows the selected kitten relative to the vessel. A small arrow indicates a position beyond the map edge. Page through groups of six rails and use the size labels to select overlapping pins. **Mini** keeps the line controls available outside pickup range.

Drag the six dots to move the HUD. Drag the lower right grip to resize, or right-click it to reset scale. Drag either white icon to move the pair. **Mods → Out of Lifeline → Quick Connect HUD Toggle Button** hides or shows both. Layout and shortcut visibility are saved locally.

## Tuning

**Mods → Out of Lifeline → Tuning → Initial reach** sets the maximum distance for new clips in whole metres from 1 to 50. The default is **25 m**. The same limit applies to EVA and vessel connections on the map and in Quick Connect. Changes are saved locally and leave attached lines alone. **Reset tuning** restores 25 m.

**Rigidity** resists folds in loose cable. **Stiffness** sets the spring response. Less **Damping** gives a stronger bounce. A loaded carabiner slides along the bar until the pull balances or it reaches the end fitting. The line can bend around colliders and pull from the last hull contact.

## Limits

Stock collision and damage rules apply. Abrupt acceleration can kill a tethered kitten. Cable contacts are bounded approximations. Very fast motion, embedded anchors and heavily obstructed paths can still clip. Reattach after reloading, docking or rebuilding connected parts. Rigidity, stiffness and damping last for the session. See the [engineering notes](docs/index.md).
