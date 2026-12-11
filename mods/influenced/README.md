# Influenced

Brand your vessels like an influencer who never met a surface they couldn't monetise. Create brands, give each
brand its logos (PNG or GIF files; an animated GIF plays on the hull), and stick them on any vessel: one at a time with the mouse, or all over the vessel
at launch.

## Using it

Open **Mods > Influenced**.

Every tab shares one **Brand** selection, and the window remembers it.

Influenced comes with one brand, **RocketWerkz**, so there is something to put on a vessel straight away. It is
added to your brands the first time the mod starts and is yours from then on: rename it, change its logos or
delete it, and it does not come back.

**Brands tab.** **Create Brand**, **Rename** and **Delete** manage brands (a deleted brand's folder moves to
`brands/.trash`). **Import Image...** adds a logo; or drop PNG or GIF files into the brand's folder (**Open Folder**) and
press **Rescan**. Each logo's shape (horizontal, vertical or square) is worked out from the image and shown
under its preview; right-click a preview to change it or remove the logo. Drag **Thumb Size** to make the previews
smaller or bigger. Click a preview to place it:

* The window hides and the logo follows the mouse over any vessel as a live preview.
* **A / D** turn it 15 degrees, **W** flips it top to bottom, **S** flips it left to right, **Q / E** make it
  smaller or bigger.
* On a round hull (a tank, a fairing, a robot's head) the logo wraps round the curve, so a big one reaches round
  the sides instead of stopping where the hull turns away. **R** switches between wrapping and a flat logo; the
  choice is remembered for the next logo.
* A small panel beside the cursor lists these keys and **Esc to cancel**.
* **Click** sticks it on. **Shift+click** sticks it on and keeps placing; **Esc** stops.

While placing, those keys go to Influenced, not the vessel. Logos stay where you put them on a part, move with it,
and follow it onto a new vessel when you stage.

**Vessel tab.** Opens on the vessel you are flying (or pick another). **Apply** brands it at the chosen amount;
**Remove Auto** takes off the automatic logos and **Remove All** every one; **X** removes a single logo. Point at a
logo in the list to see it tinted red on the vessel. Click it to place it again: the window steps aside, the logo
follows the cursor at the same size, turn and flips, and one click puts it there (Esc leaves it where it was).
An animated GIF's row has **Edit**: switch its animation off (it shows the first frame) or drag **Speed** from
0.1x to 4x, and watch the logo on the vessel as you do. **Confirm** keeps the change and **Cancel** puts it back.
Each logo keeps its own setting, saved with the game.

A new image takes a moment to appear the first time it is used: Influenced prepares it in the background
(compressed to a quarter of the video memory, every frame of a GIF in one texture) and keeps the result, so it
loads at once from then on. While you place it, the key panel beside the cursor says **Loading. . .** until it is
ready; a click waits for it.

**In the vehicle editor** the Vessel tab brands the craft you are building instead: **Apply** puts logos on it,
drawn as you build. Saving the craft saves its logos with it, and loading it brings them back. Every launch of
it, from the editor or from **Launch Existing Vehicle**, wears those logos, and the vessel gets its own copy:
changing logos in flight leaves the design alone. A design saved without logos still gets **Auto Apply**.
Opening a flown vessel in the editor brings its logos along. Moving or turning a part keeps its logos on it.
Deleting a part, pulling it off the craft, rescaling it or moving one of its pieces removes the logos on it (undo
does not bring them back). Placing logos by hand works there too: click a logo on the Brands tab and click the
craft, or click a logo in the Vessel tab's list to move it.

**Settings tab.**

* **Auto Apply**: when on, every vessel you launch is branded with the selected brand at the chosen amount:
  * **Tasteful**: one logo on a small vessel, two (on opposite sides) on a large one.
  * **Tacky**: rings of logos round the hull, every logo of the brand in turn.
  * **Influencer**: plastered everywhere: up to 128 logos covering nearly the whole hull, side boosters and all,
    overlapping, at odd angles, sometimes mirrored, each sized to the part it is on.
* **Placing by Hand**: the size a logo starts at, how see-through the preview is, whether to keep placing after
  each click, and the keys place mode uses.

The window, its buttons and its dialogs are drawn in the game's own style, the one its Settings and Transfer
Planning windows use.

The automatic placement knows the logo shapes. Wide logos run along the vessel's long axis, the way a name is
painted up a rocket. Tall logos stand along it, and square logos stand upright with the vessel's top as theirs.

Branding a vessel again shuffles it: a new layout each time, and logos it did not wear last time come first. A
tasteful re-brand swaps in a different logo whenever the brand has more than one.

Logos take the same light as the hull: sun, shadows, lamps and the sky, and they go dark at night with it. To see
what they cost, open **View > Profiler**: Influenced's rows are `Influenced.Frame`, `Influenced.Logos`,
`Influenced.Window` and `Influenced.Draw` on the CPU tab and `Influenced Logos` on the GPU tab.

## Files

Everything lives in `Documents/My Games/Kitten Space Agency/influenced/`:

* `brands/<brand>/*.png` and `*.gif`: each brand's logos; `brand.json` there keeps shapes you chose. RocketWerkz is copied
  here from the mod's own `brands/` folder once.
* `settings.json`: the settings above.
* `cache/images/`: logo images prepared for the graphics card. Safe to delete; it is rebuilt as needed, and an
  entry unused for 30 days is removed.
Placed logos are stored with the game save they were placed in, as `influenced.json` in the save's own folder
(`saves/<save>/`): loading a save brings back its logos, a new game starts with none. A saved design's logos are
written beside the design, as `influenced.json` in its folder under `Vehicles/`, so a craft folder you share carries
them (the other player needs the same brand). Both store the brand and logo file name, not where the image is.

Removing a brand or a logo moves it to `brands/.trash` rather than deleting it.

## Install

Install through Borea (releases tagged `influenced-*`), or unzip a release into
`Documents/My Games/Kitten Space Agency/mods/` and enable it. Needs StarMap.

## Developers

See [AGENTS.md](AGENTS.md) and [docs/index.md](docs/index.md).
