# Out of Lifeline

Fit a safety rail before the next spacewalk. Clip on a kitten, catch a loose truss, or connect two independent craft.

![Tether Anchor sizes](docs/media/anchors.png)

## First flight

Install the `ooo-lifeline` folder in Mods, enable it in your StarMap instance and restart KSA. This build targets KSA 2026.12.16.6121 and StarMap 0.5.4.

1. In **Coupling**, surface-mount a **Tether Anchor**. Choose 0.25, 0.5, 1 or 2 m. Leave space above the middle of the rail.
2. Right-click an EVA within 10 m of a rail and press **Tether HUD**. You can also open **Mods → Out of Lifeline**. Choose **From** to change the kitten or start at a vessel. For two vessels, select the first vessel's numbered rail, then the destination vessel under **To**.
3. Click a target pin or its size label. The line starts at the distance between the two attachment points. Hold and drag right for up to 5 m more, or preset **Extra length**. Right-click during a drag to cancel.
4. Wait for the second click. The line now pulls when stretched. Watch the live distance and paid length. Amber means the line is under tension. **Compact** hides the picker and keeps **Unclip** available even outside the 10 m selection radius.

On a station, rotate the diagram and page through groups of six. Numbers stay tied to the vessel's part order, even when some rails are out of range. Green pins are in use.

Picking a new rail moves the kitten's line. Under **Tuning**, enable **Allow two lines per EVA** and tick **Add second line** before picking a different rail on that same vessel. Each line has its own limit. Vessel links can also form chains. Put a rail on a truss before decoupling, then link it after separation.

Stiffness controls how quickly a stretched line pulls back. Lower damping gives a livelier rebound. A firm secondary stop limits stretch under thrust. The stock collision and impact rules still apply.

[View the EVA picker](docs/media/hud.png) · [See a capsule tethered to a free-floating truss](docs/media/truss.png)

## Prototype limits

Lines and tuning last for this session. Reattach after loading a save, docking, or rebuilding the connected parts. The sleeve can pass through geometry. It does not wrap around the hull. Only the two endpoints constrain motion. See [engineering notes](docs/index.md).
