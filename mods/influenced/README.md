# Influenced

Brand your vessels like an influencer who never met a surface they couldn't monetise. Create brands, give each
brand its logos (PNG files), and stick them on any vessel: one at a time with the mouse, or all over the vessel
at launch.

## Using it

Open **Mods > Influenced**.

**Brands tab.** Create a brand, then **Import PNG** to add its logos (or drop PNG files into the brand's folder
and press **Rescan**). Each logo has a shape, worked out from the image (wide, tall or square) and changeable in
the combo under its thumbnail. Click a thumbnail to place it:

* The window hides and the logo follows the mouse over any vessel as a live preview.
* **A / D** turn it 15 degrees, **W** flips it top to bottom, **S** flips it left to right, **Q / E** make it
  smaller or bigger.
* **Click** sticks it on. **Shift+click** sticks it on and keeps placing; **Esc** stops.

While placing, those keys go to Influenced, not the vessel. Logos stay where you put them on a part, move with it,
and follow it onto a new vessel when you stage.

**Vessel tab.** Brand the vessel you are flying now with any brand and amount, remove the automatic logos or all
of them, and remove single logos from the list.

**Settings tab.**

* **Current brand**: what every other screen starts with. Each screen also has a brand dropdown for a one-off change.
* **Auto apply brand**: when on, every vessel you launch is branded with the current brand at the chosen amount:
  * **Tasteful**: one logo on a small vessel, two (on opposite sides) on a large one.
  * **Not tasteful**: rings of logos round the hull, every logo of the brand in turn.
  * **Influencer**: plastered everywhere: dozens of logos, overlapping, oversized, at odd angles, sometimes
    mirrored.

The automatic placement knows the logo shapes. Wide logos run along the vessel's long axis, the way a name is
painted up a rocket. Tall logos stand along it, and square logos stand upright with the vessel's top as theirs.

Branding a vessel again shuffles it: a new layout each time, and logos it did not wear last time come first. A
tasteful re-brand swaps in a different logo whenever the brand has more than one.

## Files

Everything lives in `Documents/My Games/Kitten Space Agency/influenced/`:

* `brands/<brand>/*.png`: each brand's logos; `brand.json` there keeps shapes you chose.
* `settings.json`: the settings above.
* `placed-logos.json`: every logo on every vessel, by vessel id. Logos are not stored in a save game, so two saves
  with a vessel of the same id share its logos.

Removing a brand or a logo moves it to `brands/.trash` rather than deleting it.

## Install

Install through Borea (releases tagged `influenced-*`), or unzip a release into
`Documents/My Games/Kitten Space Agency/mods/` and enable it. Needs StarMap.

## Developers

See [AGENTS.md](AGENTS.md) and [docs/index.md](docs/index.md).
