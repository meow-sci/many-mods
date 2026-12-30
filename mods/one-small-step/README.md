# One Small Step

Look back after an EVA. Every moving kitten leaves a trail of ribbed overshoe impressions in the terrain. The newest tread softens older ones where they cross. Ten walking textures vary in depth and wear. A feet-first jump landing stamps a matched pair of larger, deeper prints. The pair stays together when the trail fills up or the save limit changes.

A faceplant leaves a visor dent with two pawprints. Other tumbles leave separate helmet, torso and limb impressions. Harder falls dig deeper, and a sliding impact leaves a scrape along the direction of travel. Each of the six layouts has [three randomly chosen wear patterns](docs/media/impact-wear.webp). All the marks from a single impact share one slot. A limit of one still allows walking prints and tumble marks.

![Walking prints on Luna](docs/media/screen2.webp)

Extract the `one-small-step` folder from the release zip into your KSA instance's mods folder and enable it in StarMap. No rover mod is required.

## Mods > One Small Step

[View the settings window](docs/media/settings.webp)

- **In memory** controls how many prints stay in the current world across all kittens and bodies. The default is 2,048. Choose up to 8,196 or set zero to clear the trail and disable new prints.
- **Per save** keeps the newest prints up to this limit, also 2,048 by default. You can raise it directly to 8,196. Raising it above **In memory** raises both limits. Reducing **In memory** also caps **Per save**. Set zero for session-only prints. Saving with zero replaces any previously saved trail in that slot.
- **Full tread** sets how often new walking prints use the four fullest soles. The default mix is 70% full, 20% lightly worn, 5% three-quarter and 5% two-thirds. Walking avoids consecutive repeats.
- Choose **Apply** to save the settings. Lowering the memory limit drops older marks immediately. **Defaults** resets the sliders. Choose **Apply** to confirm.

The mod writes `one-small-step.bin.gz` beside the game save. Copy it along with that save. The marks are a visual surface effect. They do not change terrain height or traction. Prints are drawn within 96 metres and reappear when you return.

![Two prints after a feet-first jump landing](docs/media/landing.webp)

![Soft, back-first, sliding and face-first impacts on Luna](docs/media/tumble.webp)

![Ten walking impressions in texture ID order](docs/media/soles.png)

[Implementation and verification](docs/index.md)
